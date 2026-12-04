namespace VigilWatt.Core.Plugins.Tjx;

/// <summary>
/// 功 能： TJX（A8A5:2255 共用 2.4G dongle）电量协议的帧构造与应答解析（纯函数，零 I/O）。
/// 2026/12/04 10:30:00 maluy
/// 协议来源：VGN 客户端逆向（krisgfx9/Wireless-Device-Battery-Monitor 的 Family::Tjx）。
/// 帧布局与真机实测见 docs/hardware/protocols.md §8。
/// </summary>
public static class TjxCodec
{
    /// <summary>查询与应答共用的 report ID。实测该集合带 report id：首字节填 0x55 会 E_INVALIDARG(87)。</summary>
    public const byte ReportId = 0xF0;

    /// <summary>报文长度 = 接口的 OutputReportByteLength（含 report ID 首字节）。</summary>
    public const int FrameLength = 64;

    /// <summary>应答首字节（跳过 report ID 后）：0x30 = GetBattery 命令回显。</summary>
    private const byte ReplyCommand = 0x30;

    /// <summary>应答第 2 字节：协议版本标记。</summary>
    private const byte ReplyVersion = 0x02;

    /// <summary>应答第 4 字节是载荷长度，小于 2 的帧不是电量应答（读请求的载荷恒为 2）。</summary>
    private const int PayloadLengthOffset = 3;

    /// <summary>电量百分比所在下标（跳过 report ID 后）。</summary>
    private const int PercentOffset = 7;

    /// <summary>充电标志所在下标（跳过 report ID 后）：1 = 有线/充电中。</summary>
    private const int ChargingOffset = 8;

    /// <summary>构造电量查询帧：report ID + 负载 30 02 00 02，其余补 0。</summary>
    public static byte[] BuildQuery(int length = FrameLength)
    {
        var frame = new byte[length];
        frame[0] = ReportId;
        frame[1] = ReplyCommand;
        frame[2] = ReplyVersion;
        frame[4] = 0x02;
        return frame;
    }

    /// <summary>解析应答：跳过 report ID 后需 30 02 且载荷长度 ≥ 2；电量 &gt; 100 判为不可信。</summary>
    public static bool TryParse(byte[] frame, out int percent, out bool charging)
    {
        percent = 0;
        charging = false;
        int off = frame.Length > 0 && frame[0] == ReportId ? 1 : 0;
        if (frame.Length < off + ChargingOffset + 1) return false;
        if (frame[off] != ReplyCommand || frame[off + 1] != ReplyVersion) return false;
        if (frame[off + PayloadLengthOffset] < 2) return false;

        int value = frame[off + PercentOffset];
        if (value > 100) return false;

        percent = value;
        charging = frame[off + ChargingOffset] == 1;
        return true;
    }
}
