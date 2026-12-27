using System;
using System.Text.RegularExpressions;

namespace Cs2Benchmark.Core;

/// <summary>The newest release on GitHub.</summary>
public sealed record Release(Version Version, string Name)
{
    public const string Page = "https://github.com/LandanB16/All_Aim-s-All-in-one-CS2-Benchmarker/releases/latest";

    /// <summary>Reads GitHub's answer. The name of a release is a "v" and three numbers.</summary>
    public static Release Read(string json)
    {
        string name = (Json.Parse(json) as Json.Map)?.Text("tag_name") ?? throw new FormatException("it names no release");
        return Regex.Match(name, @"^v?(\d{1,6}\.\d{1,6}\.\d{1,6})\z") is { Success: true } m ? new Release(System.Version.Parse(m.Groups[1].Value), name) : throw new FormatException($"it calls the release '{name}'");
    }

    /// <summary>The version of a program has a fourth number, which a release does not have.</summary>
    int Order(Version own) => Version.CompareTo(new Version(own.Major, own.Minor, own.Build));
    public bool IsAbove(Version own) => Order(own) > 0;

    /// <summary>What the user is told.</summary>
    public string Compare(Version own)
    {
        int order = Order(own); return order > 0 ? $"Version {Version} is there. You have {own.ToString(3)}." : order == 0 ? "You have the newest version." : $"You have a newer version than the last release, {Version}.";
    }
}
