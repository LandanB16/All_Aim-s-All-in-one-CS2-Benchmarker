namespace Cs2Benchmark.Core;

/// <summary>Which of our own programs take the place of an outside one. The app turns the demo player and the latency monitor on at its first start.</summary>
public sealed record OwnTools
{
    /// <summary>cs2-latency instead of LatencyMon.</summary>
    public bool Latency { get; init; }
    /// <summary>cs2-sensors instead of HWiNFO64.</summary>
    public bool Sensors { get; init; }
    /// <summary>cs2-frames instead of the PresentMon of CapFrameX.</summary>
    public bool Frames { get; init; }
    /// <summary>cs2-demo instead of CS Demo Manager, for reading and testing demos. A video always needs CS Demo Manager.</summary>
    public bool Demos { get; init; }

    /// <summary>The program that measures in the extra run after the scored ones, as the texts call it.</summary>
    public string LatencyProgram => Latency ? DpcReport.Own : DpcReport.LatencyMon;
    /// <summary>The program that logs the sensors in the run at the very end.</summary>
    public string SensorProgram => Sensors ? HwSummary.Own : HwSummary.HwInfo;

    /// <summary>The program that records the frames.</summary>
    public string FrameProgram => Frames ? "cs2-frames" : "PresentMon";
    /// <summary>The program that reads the demos and plays them in a test.</summary>
    public string DemoProgram => Demos ? "cs2-demo" : "CS Demo Manager";
    /// <summary>What the user has to update when that program does not work. Ours comes with the app.</summary>
    public string DemoSource => Demos ? "CS2 Benchmark, which brings cs2-demo" : "CS Demo Manager";

    /// <summary>The program that plays the demo of a test. It is saved with the results, because the same demo gives other FPS with the other one.</summary>
    public string DemoPlayer => Demos ? "cs2-demo" : CsDemoManager;
    public const string CsDemoManager = "CS Demo Manager";

    public Json.Map ToMap() => new() { [nameof(Latency)] = Latency, [nameof(Sensors)] = Sensors, [nameof(Frames)] = Frames, [nameof(Demos)] = Demos };

    /// <summary>Settings and requests from before there were these tools have none of them.</summary>
    public static OwnTools From(Json.Map? m) => m == null ? new() : new() { Latency = m.Flag(nameof(Latency)) ?? false, Sensors = m.Flag(nameof(Sensors)) ?? false, Frames = m.Flag(nameof(Frames)) ?? false, Demos = m.Flag(nameof(Demos)) ?? false };
}
