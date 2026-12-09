using System.Text;
using RoboControl.Core.Models;
using RoboControl.Core.Protocol;

namespace RoboControl.Tests;

public class ProtocolTests
{
    [Fact]
    public void BuildCommands_FormatProtocolLinesCorrectly()
    {
        Assert.Equal("PING", ProtocolCodec.BuildPing());
        Assert.Equal("HOME", ProtocolCodec.BuildHome());
        Assert.Equal("STOP", ProtocolCodec.BuildStop());
        Assert.Equal("CLEAR", ProtocolCodec.BuildClear());
        Assert.Equal("STREAM,100", ProtocolCodec.BuildStream(100));
        Assert.Equal("MOVE,2,123.5", ProtocolCodec.BuildMove(2, 123.5));
        Assert.Equal("MOVEALL,90,45.25,120,30", ProtocolCodec.BuildMoveAll(90, 45.25, 120, 30));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void BuildMove_RejectsInvalidJoint(int joint)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ProtocolCodec.BuildMove(joint, 90));
    }

    [Fact]
    public void ParseResponse_RecognizesValidMessages()
    {
        Assert.IsType<ReadyResponse>(ProtocolCodec.ParseResponse("READY"));
        Assert.IsType<OkResponse>(ProtocolCodec.ParseResponse("OK"));

        var err = Assert.IsType<ErrorResponse>(ProtocolCodec.ParseResponse("ERR,4,angle outside limits"));
        Assert.Equal(4, err.Code);
        Assert.Equal("angle outside limits", err.Message);

        var tel = Assert.IsType<TelemetryResponse>(
            ProtocolCodec.ParseResponse("TEL,1250,27.4,12.5,90,85,110,30"));
        Assert.Equal(1250, tel.ElapsedMs);
        Assert.Equal(27.4, tel.TemperatureC, 2);
        Assert.Equal(12.5, tel.PressurePercent, 2);
        Assert.Equal([90, 85, 110, 30], tel.Angles);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("UNKNOWN_TAG")]
    [InlineData("OK,extra")]
    [InlineData("READY,1")]
    [InlineData("ERR,2")]
    [InlineData("ERR,notanumber,msg")]
    [InlineData("TEL,100,25,10,90,90,90")]
    [InlineData("TEL,-5,25,10,90,90,90,30")]
    [InlineData("TEL,100,NaN,10,90,90,90,30")]
    public void ParseResponse_ReturnsInvalidLineWithoutThrowing(string malformed)
    {
        var result = ProtocolCodec.ParseResponse(malformed);
        Assert.IsType<InvalidLineResponse>(result);
    }

    [Fact]
    public void ParseCommand_CoversAllCommandsAndErrors()
    {
        Assert.IsType<PingCommand>(ProtocolCodec.ParseCommand("PING"));
        Assert.IsType<HomeCommand>(ProtocolCodec.ParseCommand("HOME"));
        Assert.IsType<StopCommand>(ProtocolCodec.ParseCommand("STOP"));
        Assert.IsType<ClearCommand>(ProtocolCodec.ParseCommand("CLEAR"));

        var stream = Assert.IsType<StreamCommand>(ProtocolCodec.ParseCommand("STREAM,50"));
        Assert.Equal(50, stream.IntervalMs);

        var move = Assert.IsType<MoveCommand>(ProtocolCodec.ParseCommand("MOVE,1,95.5"));
        Assert.Equal(1, move.Joint);
        Assert.Equal(95.5, move.Angle);

        var moveAll = Assert.IsType<MoveAllCommand>(ProtocolCodec.ParseCommand("MOVEALL,10,20,30,40"));
        Assert.Equal(40, moveAll.A3);

        Assert.Equal(ProtocolErrorCodes.UnknownCommand,
            Assert.IsType<InvalidCommand>(ProtocolCodec.ParseCommand("FOO")).ErrorCode);
        Assert.Equal(ProtocolErrorCodes.BadArguments,
            Assert.IsType<InvalidCommand>(ProtocolCodec.ParseCommand("MOVE,1")).ErrorCode);
        Assert.Equal(ProtocolErrorCodes.JointOutOfRange,
            Assert.IsType<InvalidCommand>(ProtocolCodec.ParseCommand("MOVE,7,90")).ErrorCode);
    }

    [Fact]
    public void LineAssembler_HandlesSplitChunksJoinedLinesCrLfAndGarbageBytes()
    {
        var assembler = new LineAssembler();

        // Split across two chunks + CRLF
        Assert.Empty(assembler.Append(Encoding.ASCII.GetBytes("TE")));
        var firstBatch = assembler.Append(Encoding.ASCII.GetBytes("L,10,24.5,0,90,90,90,30\r\nOK\n"));
        Assert.Equal(["TEL,10,24.5,0,90,90,90,30", "OK"], firstBatch);

        // Garbage non-ASCII / control bytes stripped safely before valid line
        byte[] noisy = [0x00, 0xFF, 0x01, (byte)'P', (byte)'I', (byte)'N', (byte)'G', 0xFE, (byte)'\n'];
        var secondBatch = assembler.Append(noisy, noisy.Length);
        Assert.Equal(["PING"], secondBatch);
    }

    [Fact]
    public void JointDefaults_MatchSpecAndClampCorrectly()
    {
        var joints = JointConfig.CreateDefaults();
        Assert.Equal(4, joints.Count);
        Assert.Equal("Base", joints[0].Name);
        Assert.Equal(15, joints[1].MinAngle);
        Assert.Equal(165, joints[1].MaxAngle);
        Assert.Equal(30, joints[3].HomeAngle);
        Assert.Equal(15, joints[1].Clamp(0));
        Assert.True(joints[3].IsWithinLimits(30));
        Assert.False(joints[3].IsWithinLimits(95));
    }
}
