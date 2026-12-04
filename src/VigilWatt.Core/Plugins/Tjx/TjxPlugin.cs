using VigilWatt.Core.Hid;
using VigilWatt.Core.Models;
using VigilWatt.Core.Utils;

namespace VigilWatt.Core.Plugins.Tjx;

/// <summary>
/// 功 能： TJX（A8A5:2255 共用 2.4G dongle）鼠标电量插件，主动发查询帧读电量。
/// 2026/12/04 10:30:00 maluy
/// 帧格式与真机实测见 docs/hardware/protocols.md §8；写入授权见 docs/hardware/safety.md §3.1。
/// </summary>
public sealed class TjxPlugin : BatteryPluginBase
{
    /// <summary>共用 2.4G dongle 的 USB 厂商 ID（A8A5 = dongle，A8A4 = USB 线）。</summary>
    public const ushort TjxVid = 0xA8A5;

    /// <summary>该 dongle 的 PID。同一 PID 还被 VGN N87、K-snake X11 等复用（共用方案），故显示名用泛名。</summary>
    public const ushort TjxPid = 0x2255;

    /// <summary>电量通道的厂商页：实测 0xFF01 / 0x0010，输入输出各 64 字节。</summary>
    private const ushort VendorUsagePage = 0xFF01;

    private const ushort VendorUsage = 0x0010;

    public override string Name => "Tjx";

    public override string DisplayName => "TJX";

    public override DeviceKind Kind => DeviceKind.Mouse;

    /// <summary>探测要写查询帧，不能走零写入的快速发现节拍；改用 SupportsDiscoveryProbe。</summary>
    public override bool SupportsDiscoveryProbe => true;

    /// <summary>10 秒 &lt; 15 秒发现节拍：冷却若 ≥ 一拍，重试间隔会被相位拉成两倍（同 VGN / 迈从）。</summary>
    protected override TimeSpan ProbeCooldown => TimeSpan.FromSeconds(10);

    /// <summary>
    /// 协议里没有"连接状态"字段，沉默毫无信息量；改由发过帧的分支自己报账
    /// （CountPollFailures = false + ReportPollFailure）。
    /// </summary>
    protected override OfflinePolicy Offline { get; } = new()
    {
        Silence = TimeSpan.Zero,
        CountPollFailures = false,
    };

    /// <summary>
    /// 只认那条双向 64 字节的厂商通道（实测为 mi_02&amp;col06）：VID + PID + 厂商页/用法 + 64/64。
    /// 精确匹配而非特征匹配，避免把同 dongle 上其它厂商集合（0xFF03 33/33、0xFFAB 62/62）当成电量通道。
    /// </summary>
    protected override bool IsCandidate(HidDeviceInfo info)
    {
        if (info.VendorId != TjxVid || info.ProductId != TjxPid) return false;
        if (info.UsagePage != VendorUsagePage || info.Usage != VendorUsage) return false;
        return info.InputReportLength == TjxCodec.FrameLength
            && info.OutputReportLength == TjxCodec.FrameLength;
    }

    /// <summary>探测 = 发一条电量查询，1 秒窗口内等应答；收不到 = 鼠标休眠/关机，进冷却。</summary>
    protected override (string Protocol, int? Percent, ChargingState Charging)? Probe(HidDeviceHandle handle)
    {
        var read = Query(handle, TimeSpan.FromSeconds(1), dev: null);
        return read == null ? null : (ProtocolName, read.Value.Percent, read.Value.Charging);
    }

    /// <summary>轮询 = 发一条电量查询读电量；写入被开关/熔断挡住时不发帧，也就不计失败。</summary>
    protected override (int? Percent, ChargingState Charging)? PollDevice(TrackedDevice dev)
    {
        if (!CanWrite(dev)) return null;

        var read = Query(dev.Handle, TimeSpan.FromSeconds(1), dev);
        if (read == null)
        {
            ReportPollFailure(dev);
            return null;
        }

        ReportPollAnswered(dev);
        return (read.Value.Percent, read.Value.Charging);
    }

    /// <summary>协议名（电量通道本身）。</summary>
    private const string ProtocolName = "tjx-0x30";

    /// <summary>
    /// 发查询帧并在窗口内收应答，解析成功即返回。返回 null = 窗口内没读到可识别应答。
    /// <paramref name="dev"/> 只用于日志去重（探测阶段为 null）。
    /// </summary>
    private static (int Percent, ChargingState Charging)? Query(
        HidDeviceHandle handle, TimeSpan window, TrackedDevice? dev)
    {
        var frame = TjxCodec.BuildQuery(handle.Info.OutputReportLength);
        if (!handle.WriteOutput(frame, TimeSpan.FromMilliseconds(500)))
        {
            Log.Info($"TJX 查询写失败: {handle.Info.DevicePath}");
            return null;
        }

        var deadline = DateTime.UtcNow + window;
        while (DateTime.UtcNow < deadline)
        {
            var input = handle.ReadInput(TimeSpan.FromMilliseconds(300));
            if (input == null) continue;
            if (!TjxCodec.TryParse(input, out int percent, out bool charging)) continue;

            // 轮询每分钟一条，逐条 Info 会淹没日志；只在读数变化时记一行（同 VGN）。
            string line = $"TJX 电量: {percent}% 充电={charging} 原始={Log.Hex(input)}";
            if (dev == null) Log.Info(line);
            else Log.InfoOnChange($"tjx-battery:{dev.Status.Id}", $"{percent}|{charging}", line);

            return (percent, ChargingStateMap.FromChargingFlag(charging, percent));
        }

        return null;
    }

    protected override string BuildDisplayName(HidDeviceInfo info)
        => string.IsNullOrWhiteSpace(info.Product) ? $"TJX ({info.VidPid})" : $"TJX {info.Product}";
}
