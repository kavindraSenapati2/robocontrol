using RoboControl.Core.Protocol;
using RoboControl.Core.Transport;

namespace RoboControl.Tests;

public class SimulatorTests
{
    [Fact]
    public async Task Connect_EmitsReady_AndPingRepliesOk()
    {
        using var sim = new SimulatedArmDevice(randomSeed: 7);
        var received = new List<string>();
        sim.LineReceived += line => received.Add(line);

        await sim.ConnectAsync(SimulatedArmDevice.DemoPortName, 115200);
        Assert.True(sim.IsConnected);

        await sim.SendLineAsync("PING");
        Assert.Equal(["READY", "OK"], received);
    }

    [Fact]
    public async Task MoveAndStepMotion_MoveGraduallyTowardTargetAndEnforceLimits()
    {
        using var sim = new SimulatedArmDevice(randomSeed: 7);
        var received = new List<string>();
        sim.LineReceived += line => received.Add(line);
        await sim.ConnectAsync(SimulatedArmDevice.DemoPortName, 115200);

        await sim.SendLineAsync("MOVE,0,150");
        Assert.IsType<OkResponse>(ProtocolCodec.ParseResponse(received[^1]));

        // After 0.3 seconds (~20 deg at 66.7 deg/s), joint 0 moves partly toward 150
        sim.StepMotion(0.3);
        double midAngle = sim.CurrentAngles[0];
        Assert.InRange(midAngle, 95, 130);

        // After enough time, joint 0 settles cleanly on 150
        sim.StepMotion(2.0);
        Assert.Equal(150.0, sim.CurrentAngles[0], 2);

        // Out-of-limits Shoulder angle (<15 or >165) returns ERR,4
        await sim.SendLineAsync("MOVE,1,5");
        var errLimit = Assert.IsType<ErrorResponse>(ProtocolCodec.ParseResponse(received[^1]));
        Assert.Equal(ProtocolErrorCodes.AngleOutsideLimits, errLimit.Code);

        // Bad joint returns ERR,3
        await sim.SendLineAsync("MOVE,9,90");
        var errJoint = Assert.IsType<ErrorResponse>(ProtocolCodec.ParseResponse(received[^1]));
        Assert.Equal(ProtocolErrorCodes.JointOutOfRange, errJoint.Code);

        // Unknown command returns ERR,1
        await sim.SendLineAsync("TURBO");
        var errUnknown = Assert.IsType<ErrorResponse>(ProtocolCodec.ParseResponse(received[^1]));
        Assert.Equal(ProtocolErrorCodes.UnknownCommand, errUnknown.Code);
    }

    [Fact]
    public async Task StopAndClear_FreezeMotionAndRejectMovesUntilCleared()
    {
        using var sim = new SimulatedArmDevice(randomSeed: 7);
        var received = new List<string>();
        sim.LineReceived += line => received.Add(line);
        await sim.ConnectAsync(SimulatedArmDevice.DemoPortName, 115200);

        await sim.SendLineAsync("MOVE,0,160");
        sim.StepMotion(0.2);
        double frozenAt = sim.CurrentAngles[0];

        await sim.SendLineAsync("STOP");
        Assert.True(sim.IsStopped);

        // Stepping time while stopped must not move joints
        sim.StepMotion(1.0);
        Assert.Equal(frozenAt, sim.CurrentAngles[0], 4);

        // Move commands rejected with ERR,5 while stopped
        await sim.SendLineAsync("MOVEALL,90,90,90,30");
        var stoppedErr = Assert.IsType<ErrorResponse>(ProtocolCodec.ParseResponse(received[^1]));
        Assert.Equal(ProtocolErrorCodes.Stopped, stoppedErr.Code);

        await sim.SendLineAsync("CLEAR");
        Assert.False(sim.IsStopped);

        await sim.SendLineAsync("HOME");
        Assert.IsType<OkResponse>(ProtocolCodec.ParseResponse(received[^1]));
        sim.StepMotion(2.0);
        Assert.Equal(90.0, sim.CurrentAngles[0], 2);
    }

    [Fact]
    public async Task Telemetry_FormatsValidTelLinesAndStreamsOnDemand()
    {
        using var sim = new SimulatedArmDevice(randomSeed: 12);
        var telLines = new List<TelemetryResponse>();
        sim.LineReceived += line =>
        {
            if (ProtocolCodec.ParseResponse(line) is TelemetryResponse tel)
                telLines.Add(tel);
        };

        await sim.ConnectAsync(SimulatedArmDevice.DemoPortName, 115200);
        await sim.SendLineAsync("MOVE,3,15");
        sim.StepMotion(1.0);

        string singleTel = sim.BuildCurrentTelemetryLine(500);
        var parsed = Assert.IsType<TelemetryResponse>(ProtocolCodec.ParseResponse(singleTel));
        Assert.Equal(500, parsed.ElapsedMs);
        Assert.InRange(parsed.TemperatureC, 20.0, 45.0);
        Assert.InRange(parsed.PressurePercent, 0.0, 100.0);
        Assert.Equal(15.0, parsed.Joint3Deg, 1);

        await sim.SendLineAsync("STREAM,40");
        await Task.Delay(180);
        await sim.SendLineAsync("STREAM,0");
        Assert.NotEmpty(telLines);
    }
}
