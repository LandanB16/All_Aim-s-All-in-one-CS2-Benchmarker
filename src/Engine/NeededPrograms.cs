using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>A program or a file that the tests need, and what to do when it is not there.</summary>
public sealed record NeededProgram(string Name, bool Found, string WhatFor, string Help);

public static class NeededPrograms
{
    /// <summary>What the tests need with these tools. It only looks whether the files are there.</summary>
    public static List<NeededProgram> For(string root, OwnTools tools) => For(Installation.For(root), tools).ToList();

    internal static IEnumerable<NeededProgram> For(Installation at, OwnTools tools)
    {
        const string Again = "Download CS2 Benchmark again.";
        yield return new("Steam", File.Exists(at.Steam), "every test", "Install Steam.");
        yield return new("CS2", File.Exists(Path.Combine(at.Csgo, "steam.inf")), "every test", "Install CS2 in Steam.");
        yield return new("Benchmark map", File.Exists(at.MapData), "the Dust2 test", $"Subscribe to it in the Steam Workshop: https://steamcommunity.com/sharedfiles/filedetails/?id={Installation.MapId}");
        yield return tools.Frames ? new("cs2-frames", File.Exists(at.OwnFrames), "every test", Again) : new("PresentMon", File.Exists(at.PresentMon), "every test", "It comes with CapFrameX. Or use our own frame recorder above.");
        yield return tools.Latency ? new("cs2-latency", File.Exists(at.OwnLatency), "the latency run", Again) : new("LatencyMon", File.Exists(at.LatencyMon), "the latency run", "Install LatencyMon, use our own latency monitor above, or turn that run off.");
        if (tools.Sensors) { yield return new("cs2-sensors", File.Exists(at.OwnSensors), "the sensor run", Again); yield return new("PawnIO", OwnSensors.HasDriver(at), "the sensor run", "Get the driver at https://pawnio.eu"); }
        else yield return new("HWiNFO64", File.Exists(at.HwInfo), "the sensor run", "Install HWiNFO64, use our own sensor log above, or turn that run off.");
        yield return tools.Demos ? new("cs2-demo", File.Exists(at.OwnDemo), "the demo test", Again) : new("CS Demo Manager", File.Exists(at.DemoManager), "the demo test and videos", "Install CS Demo Manager. For the demo test alone, our own demo player above does it too.");
    }
}
