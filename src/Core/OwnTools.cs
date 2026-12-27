namespace Cs2Benchmark.Core;

/// <summary>Which of our own programs take the place of an outside one. All are off until the user wants them. The last one does not exist so far.</summary>
public sealed record OwnTools
{
    /// <summary>cs2-latency instead of LatencyMon.</summary>
    public bool Latency { get; init; }
    /// <summary>cs2-sensors instead of HWiNFO64.</summary>
    public bool Sensors { get; init; }
    /// <summary>cs2-frames instead of the PresentMon of CapFrameX.</summary>
    public bool Frames { get; init; }
    /// <summary>Instead of CS Demo Manager.</summary>
    public bool Demos { get; init; }

    /// <summary>The program that measures in the extra run after the scored ones, as the texts call it.</summary>
    public string LatencyProgram => Latency ? DpcReport.Own : DpcReport.LatencyMon;
    /// <summary>The program that logs the sensors in the run at the very end.</summary>
    public string SensorProgram => Sensors ? HwSummary.Own : HwSummary.HwInfo;

    /// <summary>The program that records the frames.</summary>
    public string FrameProgram => Frames ? "cs2-frames" : "PresentMon";

    public Json.Map ToMap() => new() { [nameof(Latency)] = Latency, [nameof(Sensors)] = Sensors, [nameof(Frames)] = Frames, [nameof(Demos)] = Demos };

    /// <summary>Settings and requests from before there were these tools have none of them.</summary>
    public static OwnTools From(Json.Map? m) => m == null ? new() : new() { Latency = m.Flag(nameof(Latency)) ?? false, Sensors = m.Flag(nameof(Sensors)) ?? false, Frames = m.Flag(nameof(Frames)) ?? false, Demos = m.Flag(nameof(Demos)) ?? false };
}
