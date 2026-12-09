using System.IO.Ports;
using System.Text;
using RoboControl.Core.Protocol;

namespace RoboControl.Core.Transport;

/// <summary>
/// Real serial COM port transport backed by System.IO.Ports.SerialPort
/// with asynchronous background reading and line reassembly.
/// </summary>
public sealed class SerialPortService : ISerialService
{
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private SerialPort? _port;
    private CancellationTokenSource? _readCts;
    private Task? _readTask;
    private int _disposed;

    public bool IsConnected => _port is { IsOpen: true };

    public string? PortName => _port?.PortName;

    public event Action<string>? LineReceived;

    public event Action<string>? Disconnected;

    public IReadOnlyList<string> GetAvailablePorts() =>
        SerialPort.GetPortNames().OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();

    public Task ConnectAsync(string portName, int baudRate, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(portName))
            throw new ArgumentException("Please choose a valid COM port.", nameof(portName));
        if (baudRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(baudRate), "Baud rate must be positive.");

        if (IsConnected)
            throw new InvalidOperationException("Already connected to a serial port.");

        var port = new SerialPort(portName.Trim(), baudRate, Parity.None, 8, StopBits.One)
        {
            NewLine = "\n",
            DtrEnable = true,
            RtsEnable = true,
            ReadTimeout = 500,
            WriteTimeout = 500,
        };

        try
        {
            port.Open();
        }
        catch (Exception ex)
        {
            port.Dispose();
            throw new IOException($"Could not open serial port {portName}: {ex.Message}", ex);
        }

        _port = port;
        _readCts = new CancellationTokenSource();
        _readTask = Task.Run(() => ReadLoopAsync(port, _readCts.Token));
        return Task.CompletedTask;
    }

    public async Task DisconnectAsync()
    {
        await ClosePortInternalAsync(notifyReason: null).ConfigureAwait(false);
    }

    public async Task SendLineAsync(string line, CancellationToken cancellationToken = default)
    {
        var port = _port;
        if (port is null || !port.IsOpen)
            throw new InvalidOperationException("Not connected to a serial port.");

        byte[] payload = Encoding.ASCII.GetBytes(line.TrimEnd('\r', '\n') + "\n");
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_port is null || !_port.IsOpen)
                throw new InvalidOperationException("Serial port closed while sending.");
            await _port.BaseStream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
            await _port.BaseStream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ObjectDisposedException)
        {
            _ = ClosePortInternalAsync("Serial write failed (device disconnected).");
            throw new IOException("Serial connection lost while sending command.", ex);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task ReadLoopAsync(SerialPort port, CancellationToken ct)
    {
        var assembler = new LineAssembler();
        byte[] buffer = new byte[1024];

        try
        {
            while (!ct.IsCancellationRequested && port.IsOpen)
            {
                int bytesRead = await port.BaseStream.ReadAsync(buffer, ct).ConfigureAwait(false);
                if (bytesRead <= 0)
                {
                    await ClosePortInternalAsync("Serial device disconnected.").ConfigureAwait(false);
                    break;
                }

                foreach (string line in assembler.Append(buffer, bytesRead))
                {
                    LineReceived?.Invoke(line);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Expected during explicit disconnect.
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            await ClosePortInternalAsync("USB serial connection lost.").ConfigureAwait(false);
        }
    }

    private async Task ClosePortInternalAsync(string? notifyReason)
    {
        var cts = Interlocked.Exchange(ref _readCts, null);
        if (cts is not null)
        {
            await cts.CancelAsync().ConfigureAwait(false);
            cts.Dispose();
        }

        var port = Interlocked.Exchange(ref _port, null);
        if (port is not null)
        {
            try
            {
                if (port.IsOpen)
                    port.Close();
            }
            catch
            {
                // Ignore close errors if USB was already unplugged.
            }
            finally
            {
                port.Dispose();
            }
        }

        var task = Interlocked.Exchange(ref _readTask, null);
        if (task is not null && task.Id != Task.CurrentId)
        {
            try
            {
                await task.ConfigureAwait(false);
            }
            catch
            {
                // Ignore read-loop cleanup exceptions.
            }
        }

        if (notifyReason is not null)
            Disconnected?.Invoke(notifyReason);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        ClosePortInternalAsync(null).GetAwaiter().GetResult();
        _writeLock.Dispose();
    }
}
