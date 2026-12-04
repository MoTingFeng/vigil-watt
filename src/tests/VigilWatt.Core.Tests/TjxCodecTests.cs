using VigilWatt.Core.Plugins.Tjx;
using Xunit;

namespace VigilWatt.Core.Tests;

/// <summary>
/// 功 能： TjxCodec —— TJX 共用 dongle（A8A5:2255）电量帧的构造与应答解析。
/// 2026/12/04 10:30:00 maluy
/// 真机用例取自本机 Smailwolf M3 接收器实测（读回 100%）。
/// </summary>
public class TjxCodecTests
{
    /// <summary>真机应答：F0 30 02 66 02 00 00 00 64 ...（电量 0x64 = 100%、未充电）。</summary>
    private static readonly byte[] RealReply = BuildFrame(percent: 0x64, charging: 0x00);

    /// <summary>按真机布局造一帧，便于逐字节改出边界用例。</summary>
    private static byte[] BuildFrame(byte percent, byte charging, byte payloadLength = 0x02)
    {
        var frame = new byte[TjxCodec.FrameLength];
        frame[0] = TjxCodec.ReportId;
        frame[1] = 0x30;
        frame[2] = 0x02;
        frame[3] = 0x66;   // 真机固定值，解码不依赖
        frame[4] = payloadLength;
        frame[8] = percent;
        frame[9] = charging;
        return frame;
    }

    private static byte[] WithByte(byte[] frame, int index, byte value)
    {
        var copy = (byte[])frame.Clone();
        copy[index] = value;
        return copy;
    }

    [Fact]
    public void 查询帧按协议构造()
    {
        var frame = TjxCodec.BuildQuery();
        Assert.Equal(TjxCodec.FrameLength, frame.Length);
        Assert.Equal(0xF0, frame[0]);   // report ID
        Assert.Equal(0x30, frame[1]);   // GetBattery
        Assert.Equal(0x02, frame[2]);   // 协议版本
        Assert.Equal(0x02, frame[4]);   // 载荷长度
        for (int i = 3; i < frame.Length; i++)
        {
            if (i == 4) continue;
            Assert.Equal(0, frame[i]);
        }
    }

    [Fact]
    public void 真机应答解析出电量与充电标志()
    {
        Assert.True(TjxCodec.TryParse(RealReply, out int percent, out bool charging));
        Assert.Equal(100, percent);
        Assert.False(charging);
    }

    [Fact]
    public void 充电标志为1时判为充电中()
    {
        Assert.True(TjxCodec.TryParse(BuildFrame(percent: 55, charging: 0x01), out int percent, out bool charging));
        Assert.Equal(55, percent);
        Assert.True(charging);
    }

    [Fact]
    public void 命令字节不匹配的帧被拒绝()
    {
        Assert.False(TjxCodec.TryParse(WithByte(RealReply, 1, 0x31), out _, out _));
    }

    [Fact]
    public void 协议版本不匹配的帧被拒绝()
    {
        Assert.False(TjxCodec.TryParse(WithByte(RealReply, 2, 0x03), out _, out _));
    }

    [Fact]
    public void 载荷长度小于2的帧被拒绝()
    {
        Assert.False(TjxCodec.TryParse(BuildFrame(percent: 80, charging: 0x00, payloadLength: 0x01), out _, out _));
    }

    [Fact]
    public void 电量越界的帧被拒绝()
    {
        Assert.False(TjxCodec.TryParse(BuildFrame(percent: 101, charging: 0x00), out _, out _));
    }

    [Fact]
    public void 短帧被拒绝()
    {
        var shortFrame = new byte[8];
        shortFrame[0] = TjxCodec.ReportId;
        shortFrame[1] = 0x30;
        shortFrame[2] = 0x02;
        shortFrame[4] = 0x02;
        Assert.False(TjxCodec.TryParse(shortFrame, out _, out _));
    }
}
