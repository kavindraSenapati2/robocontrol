using RoboControl.Core.Protocol;
using RoboControl.Core.Transport;

namespace RoboControl.Tests;

/// <summary>
/// Verifies that SimulatedArmDevice, ProtocolCodec, docs/PROTOCOL.md, and firmware/robo_arm/robo_arm.ino
/// agree on all commands, responses, and error codes.
/// </summary>
public class ProtocolConformanceTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "RoboControl.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("Could not locate RoboControl.sln");
    }

    [Fact]
    public void DocumentedCommandsAndErrorCodes_MatchProtocolDocAndArduinoSketch()
    {
        string root = FindRepoRoot();
        string protocolDoc = File.ReadAllText(Path.Combine(root, "docs", "PROTOCOL.md"));
        string sketch = File.ReadAllText(Path.Combine(root, "firmware", "robo_arm", "robo_arm.ino"));

        foreach (string cmd in new[] { "PING", "HOME", "MOVE", "MOVEALL", "STREAM", "STOP", "CLEAR" })
        {
            Assert.Contains(cmd, protocolDoc);
            Assert.Contains($"\"{cmd}\"", sketch);
        }

        foreach (string resp in new[] { "READY", "OK", "ERR", "TEL" })
        {
            Assert.Contains(resp, protocolDoc);
            Assert.Contains(resp, sketch);
        }

        foreach (int code in new[] { 1, 2, 3, 4, 5 })
        {
            Assert.Contains($"sendError({code},", sketch);
        }
    }

    [Theory]
    [InlineData("PING", "OK")]
    [InlineData("HOME", "OK")]
    [InlineData("MOVE,0,120", "OK")]
    [InlineData("MOVEALL,90,90,90,30", "OK")]
    [InlineData("STREAM,100", "OK")]
    [InlineData("STOP", "OK")]
    [InlineData("CLEAR", "OK")]
    public async Task Simulator_AcceptsEveryDocumentedValidCommand(string command, string expectedPrefix)
    {
        using var sim = new SimulatedArmDevice();
        await sim.ConnectAsync("DEMO-ARM", 115200);
        string reply = sim.ProcessCommandLine(command);
        Assert.StartsWith(expectedPrefix, reply);
    }

    [Theory]
    [InlineData("NOPE", ProtocolErrorCodes.UnknownCommand)]
    [InlineData("MOVE,0", ProtocolErrorCodes.BadArguments)]
    [InlineData("MOVEALL,90,90", ProtocolErrorCodes.BadArguments)]
    [InlineData("STREAM,-10", ProtocolErrorCodes.BadArguments)]
    [InlineData("MOVE,8,90", ProtocolErrorCodes.JointOutOfRange)]
    [InlineData("MOVE,1,175", ProtocolErrorCodes.AngleOutsideLimits)]
    public async Task Simulator_ReturnsDocumentedErrorCodesForInvalidCommands(string command, int expectedCode)
    {
        using var sim = new SimulatedArmDevice();
        await sim.ConnectAsync("DEMO-ARM", 115200);
        var err = Assert.IsType<ErrorResponse>(ProtocolCodec.ParseResponse(sim.ProcessCommandLine(command)));
        Assert.Equal(expectedCode, err.Code);
    }
}
