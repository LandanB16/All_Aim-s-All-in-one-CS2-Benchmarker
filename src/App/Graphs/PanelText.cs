using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Graphs;

/// <summary>What the graphs are called, and what they answer.</summary>
static class PanelText
{
    public static string Title(PanelKind kind) => kind switch
    {
        PanelKind.FrameTime => "Frame time", PanelKind.Fps => "FPS over time", PanelKind.CpuGpu => "CPU and GPU time", PanelKind.Latency => "Latency", PanelKind.Spread => "Spread", PanelKind.Percentiles => "Percentiles", PanelKind.Averages => "Averages", PanelKind.Sensor => "Sensor", PanelKind.Sensor2 => "Second sensor", PanelKind.Events => "Demo events", _ => "Slowest frames"
    };

    /// <summary>What the numbers at the left are.</summary>
    public static string Unit(PanelKind kind) => kind switch { PanelKind.CpuGpu => "ms, GPU dashed", PanelKind.FrameTime or PanelKind.Latency or PanelKind.Percentiles => "ms", PanelKind.Fps or PanelKind.Averages => "FPS", PanelKind.Spread => "% of frames", _ => "" };

    public static string About(PanelKind kind) => kind switch
    {
        PanelKind.FrameTime => "How long each frame took, in milliseconds. Every peak is a stutter. The band goes from the shortest to the longest frame of that moment.",
        PanelKind.Fps => "Frames per second along the way. Each point is the average over one second, or over the time that is set under Customize.",
        PanelKind.CpuGpu => "How long the processor and the graphics card worked on each frame, in milliseconds. The longer one is the limit. The dashed line is the graphics card.",
        PanelKind.Latency => "The PC latency that PresentMon measured for each frame, in milliseconds.",
        PanelKind.Spread => "How often each frame time happened, in percent of all frames. Narrow and far left is best.",
        PanelKind.Percentiles => "How long the slowest frames took. At 99, one frame in a hundred took longer than the line shows.",
        PanelKind.Averages => "The average of all runs of each set, in FPS. A click opens the runs.",
        PanelKind.Sensor or PanelKind.Sensor2 => "A temperature, clock, power or load over the time of the test, one line for each set. It was logged in the sensor run of the set, which is another run of the same test than the ones whose frames are shown. Choose the value at the top of the graph.",
        PanelKind.Events => "The smokes, fires, grenades and kills in the measured part of a demo test, and when the round began and ended. They say what was to be seen when the FPS dropped.",
        _ => "The longest frames over the stutter limit. A click goes there."
    };
}
