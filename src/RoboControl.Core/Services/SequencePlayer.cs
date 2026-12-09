using RoboControl.Core.Models;
using RoboControl.Core.Protocol;

namespace RoboControl.Core.Services;

public enum SequencePlaybackState
{
    Idle,
    Playing,
    Paused,
    Stopped,
    Completed,
    Aborted,
}

/// <summary>
/// Plays recorded sequences asynchronously over ArmController using ITimeProvider
/// so unit tests can verify play/pause/stop/loop/abort without real-time delays.
/// </summary>
public sealed class SequencePlayer : IDisposable
{
    private readonly ArmController _controller;
    private readonly ITimeProvider _time;
    private readonly object _lock = new();

    private CancellationTokenSource? _playCts;
    private Task? _playTask;
    private TaskCompletionSource? _pauseResumeTcs;
    private int _disposed;

    public SequencePlayer(ArmController controller, ITimeProvider? timeProvider = null)
    {
        _controller = controller;
        _time = timeProvider ?? SystemTimeProvider.Instance;
        _controller.ConnectionChanged += OnConnectionChanged;
        _controller.StoppedChanged += OnStoppedChanged;
    }

    public SequencePlaybackState State { get; private set; } = SequencePlaybackState.Idle;

    public int CurrentStepIndex { get; private set; } = -1;

    public int CompletedLoops { get; private set; }

    public event Action<SequencePlaybackState>? StateChanged;

    public event Action<int>? StepIndexChanged;

    public void Start(
        IReadOnlyList<SequenceStep> steps,
        IReadOnlyList<JointConfig> joints,
        bool loop = false)
    {
        if (steps.Count == 0)
            throw new InvalidOperationException("Add at least one sequence step before playing.");
        if (!_controller.IsConnected || _controller.IsStopped)
            throw new InvalidOperationException("Arm must be connected and cleared before playing.");

        if (State == SequencePlaybackState.Paused)
        {
            Resume();
            return;
        }

        Stop();

        var stepCopy = steps.ToArray();
        var jointCopy = joints.ToArray();
        CompletedLoops = 0;

        lock (_lock)
        {
            _playCts = new CancellationTokenSource();
            SetState(SequencePlaybackState.Playing);
            _playTask = Task.Run(() => RunLoopAsync(stepCopy, jointCopy, loop, _playCts.Token));
        }
    }

    public void Pause()
    {
        lock (_lock)
        {
            if (State != SequencePlaybackState.Playing)
                return;
            _pauseResumeTcs ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            SetState(SequencePlaybackState.Paused);
        }
    }

    public void Resume()
    {
        TaskCompletionSource? tcs;
        lock (_lock)
        {
            if (State != SequencePlaybackState.Paused)
                return;
            tcs = _pauseResumeTcs;
            _pauseResumeTcs = null;
            SetState(SequencePlaybackState.Playing);
        }
        tcs?.TrySetResult();
    }

    public void Stop()
    {
        CancellationTokenSource? cts;
        TaskCompletionSource? pauseTcs;
        lock (_lock)
        {
            cts = _playCts;
            _playCts = null;
            pauseTcs = _pauseResumeTcs;
            _pauseResumeTcs = null;
        }

        cts?.Cancel();
        pauseTcs?.TrySetCanceled();
        cts?.Dispose();

        if (State is SequencePlaybackState.Playing or SequencePlaybackState.Paused)
            SetState(SequencePlaybackState.Stopped);
        SetStepIndex(-1);
    }

    /// <summary>
    /// Awaits active playback completion (useful in tests and graceful shutdown).
    /// </summary>
    public async Task WaitForCompletionAsync()
    {
        Task? task;
        lock (_lock)
            task = _playTask;

        if (task is not null)
        {
            try
            {
                await task.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected on Stop/Abort.
            }
        }
    }

    private async Task RunLoopAsync(
        SequenceStep[] steps,
        JointConfig[] joints,
        bool loop,
        CancellationToken ct)
    {
        try
        {
            do
            {
                for (int i = 0; i < steps.Length; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    await WaitWhilePausedAsync(ct).ConfigureAwait(false);

                    if (!_controller.IsConnected || _controller.IsStopped)
                    {
                        AbortInternal();
                        return;
                    }

                    SetStepIndex(i);
                    SequenceStep step = steps[i];
                    var (clamped, _) = PoseValidator.ValidateAndClamp(
                        joints,
                        [step.Joint0Deg, step.Joint1Deg, step.Joint2Deg, step.Joint3Deg]);

                    string cmd = ProtocolCodec.BuildMoveAll(clamped[0], clamped[1], clamped[2], clamped[3]);
                    ArmResponse? reply = await _controller.SendCommandAsync(cmd, ct).ConfigureAwait(false);
                    if (reply is ErrorResponse err && err.Code == ProtocolErrorCodes.Stopped)
                    {
                        AbortInternal();
                        return;
                    }

                    if (step.DelayMs > 0)
                        await _time.DelayAsync(TimeSpan.FromMilliseconds(step.DelayMs), ct).ConfigureAwait(false);

                    if (!_controller.IsConnected || _controller.IsStopped)
                    {
                        AbortInternal();
                        return;
                    }
                }

                CompletedLoops++;
            } while (loop && !ct.IsCancellationRequested);

            ct.ThrowIfCancellationRequested();
            SetStepIndex(-1);
            SetState(SequencePlaybackState.Completed);
        }
        catch (OperationCanceledException)
        {
            if (State != SequencePlaybackState.Aborted)
                SetState(SequencePlaybackState.Stopped);
            SetStepIndex(-1);
        }
        catch
        {
            AbortInternal();
        }
    }

    private async Task WaitWhilePausedAsync(CancellationToken ct)
    {
        while (true)
        {
            Task? waitTask;
            lock (_lock)
                waitTask = _pauseResumeTcs?.Task;

            if (waitTask is null)
                return;

            using var reg = ct.Register(() =>
            {
                lock (_lock)
                    _pauseResumeTcs?.TrySetCanceled();
            });
            await waitTask.ConfigureAwait(false);
        }
    }

    private void OnConnectionChanged(bool connected, string _)
    {
        if (!connected && State is SequencePlaybackState.Playing or SequencePlaybackState.Paused)
            AbortFromExternalEvent();
    }

    private void OnStoppedChanged(bool stopped)
    {
        if (stopped && State is SequencePlaybackState.Playing or SequencePlaybackState.Paused)
            AbortFromExternalEvent();
    }

    private void AbortFromExternalEvent()
    {
        CancellationTokenSource? cts;
        TaskCompletionSource? pauseTcs;
        lock (_lock)
        {
            cts = _playCts;
            _playCts = null;
            pauseTcs = _pauseResumeTcs;
            _pauseResumeTcs = null;
        }
        SetState(SequencePlaybackState.Aborted);
        SetStepIndex(-1);
        cts?.Cancel();
        pauseTcs?.TrySetCanceled();
        cts?.Dispose();
    }

    private void AbortInternal()
    {
        SetState(SequencePlaybackState.Aborted);
        SetStepIndex(-1);
    }

    private void SetState(SequencePlaybackState next)
    {
        State = next;
        StateChanged?.Invoke(next);
    }

    private void SetStepIndex(int index)
    {
        CurrentStepIndex = index;
        StepIndexChanged?.Invoke(index);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        _controller.ConnectionChanged -= OnConnectionChanged;
        _controller.StoppedChanged -= OnStoppedChanged;
        Stop();
    }
}
