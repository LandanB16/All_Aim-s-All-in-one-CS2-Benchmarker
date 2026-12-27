using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using Cs2Benchmark.Core;

[assembly: CollectionBehavior(DisableTestParallelization = true)] // some tests watch the whole program or change its language

namespace Cs2Benchmark.Tests;

static class Setup
{
#if NET8_0
    // .NET Framework always has HWiNFO64's text encoding, newer versions only after this
    [ModuleInitializer]
    internal static void Encodings() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
}

/// <summary>A folder for one test. It is deleted afterwards.</summary>
public sealed class TempFolder : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cs2bench-test-" + Guid.NewGuid().ToString("N"));
    public TempFolder() => Directory.CreateDirectory(Path);
    public string this[string name] => System.IO.Path.Combine(Path, name);
    public string Write(string name, string text) { Directory.CreateDirectory(System.IO.Path.GetDirectoryName(this[name])!); File.WriteAllText(this[name], text); return this[name]; }
    public string Lines(string name, params string[] lines) => Write(name, string.Join("\r\n", lines) + "\r\n");
    public void Dispose() { try { Directory.Delete(Path, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } } // a file that is still open is only left in the temporary folder
}

static class Recordings
{
    /// <summary>1000 frames: 990 of 1 ms, 9 of 10 ms and one of 20 ms, plus a second swap chain, an NA line and a line that is cut off at the end.</summary>
    public static string Known(TempFolder folder)
    {
        var lines = new List<string> { "SwapChainAddress,PresentMode,TimeInMs,MsBetweenPresents,MsCPUBusy,MsGPUBusy,MsPCLatency", "A,Flip,NA,NA,NA,NA,NA" };
        double t = 0;
        for (int i = 1; i <= 1000; i++)
        {
            double f = i == 500 ? 20 : i % 100 == 0 ? 10 : 1; t += f;
            lines.Add(string.Format(Numbers.Invariant, "A,Flip,{0},{1},{1},0.5,{2}", t, f, i > 980 ? 4 : 2));
        }
        for (int x = 1; x <= 5; x++) lines.Add($"B,Other,{x},500,500,1,9");
        lines.Add("A,Flip,20");
        File.WriteAllText(folder["known.csv"], string.Join("\r\n", lines));
        return folder["known.csv"];
    }

    /// <summary>
    /// A made-up run that looks like CS2 on Dust2: about a thousand frames a second, a slower one with every game tick, and a few stutters.
    /// <paramref name="speed"/> above 1 is a faster PC.
    /// </summary>
    public static Frame[] Dust2(int seed, double speed = 1, double seconds = 110, double loading = 12, double start = 5_000_000)
    {
        var r = new Random(seed); var frames = new List<Frame>(); double at = start, tick = 15.625, next = start + tick; double begin = start + 1000 * loading, end = begin + 1000 * (seconds + 4);
        bool flew = false;
        while (at < end)
        {
            bool load = at < begin; double part = (at - begin) / 1000 / seconds;
            double usual = load ? 2.2 + r.NextDouble() : (0.74 + 0.10 * Math.Sin(part * 21) + 0.08 * Math.Sin(part * 53 + 1) + 0.12 * r.NextDouble() * r.NextDouble()) / speed;
            double ft = usual, gpu = usual * (0.74 + 0.12 * Math.Sin(part * 33) + 0.05 * r.NextDouble()), cpu = usual * 0.93;
            if (at >= next) { next += tick; if (r.NextDouble() < 0.8) { ft = (1.7 + 0.9 * r.NextDouble() + 0.4 * Math.Sin(part * 17)) / speed; cpu = ft * 0.95; gpu = usual * 0.8; } }
            if (!load && !flew) { flew = true; ft = 22.4 + r.NextDouble(); cpu = ft * 0.98; gpu = 0.3; }
            else if (!load && r.NextDouble() < 0.00004) { ft = 4.5 + 4 * r.NextDouble(); cpu = r.NextDouble() < 0.5 ? ft * 0.9 : ft * 0.3; gpu = usual; }
            at += ft;
            frames.Add(new Frame { Time = at, FrameTime = ft, CpuBusy = cpu, GpuBusy = gpu, Latency = ft + 1.1 + 0.6 * r.NextDouble(), Chain = "0x1", Mode = "Hardware: Independent Flip" });
        }
        return frames.ToArray();
    }

    public static void Save(string file, Frame[] frames)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using var w = new StreamWriter(file, false, new System.Text.UTF8Encoding(true));
        w.WriteLine("Application,ProcessID,SwapChainAddress,PresentRuntime,SyncInterval,PresentFlags,AllowsTearing,PresentMode,CPUStartQPCTimeInMs,MsBetweenPresents,MsCPUBusy,MsGPUBusy,MsPCLatency");
        foreach (Frame f in frames)
            w.WriteLine(string.Format(Numbers.Invariant, "cs2.exe,4242,{0},DXGI,0,512,1,{1},{2:0.0000},{3:0.0000},{4:0.0000},{5:0.0000},{6:0.0000}", f.Chain, f.Mode, f.Time, f.FrameTime, f.CpuBusy, f.GpuBusy, f.Latency));
    }
}
