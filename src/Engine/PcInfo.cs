using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security;
using Cs2Benchmark.Core;
using Microsoft.Win32;

namespace Cs2Benchmark.Engine;

/// <summary>Reads what can change the FPS besides the test itself: the parts of the PC, some switches of Windows, and the settings of CS2. It changes nothing, and nothing in it says who the user is.</summary>
static class PcInfo
{
    const string WindowsKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", Schemes = @"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes", Bios = @"HARDWARE\DESCRIPTION\System\BIOS";

    /// <param name="settings">The folder with the settings that CS2 gets in this test, or null when it is not known.</param>
    public static PcState Read(string? settings)
    {
        var state = new PcState();
        void Try(string name, Func<string?> read) { try { state.Add(name, read()); } catch (Exception e) when (IsHarmless(e)) { } } // then this one is not known, and the test goes on
        void Files(string file, Action<string> use) { try { string path = Path.Combine(settings!, file); if (File.Exists(path)) use(System.Text.Encoding.UTF8.GetString(SafeFile.Read(path))); } catch (Exception e) when (IsHarmless(e)) { } }

        Try("processor", () => Machine(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString") as string);
        Try("memory", Memory);
        List<(string Name, string Hz, double Memory)> cards = new(); try { cards = Cards(); } catch (Exception e) when (IsHarmless(e)) { }
        Try("graphics card", () => cards.Select(c => c.Name).FirstOrDefault());
        Try("screen refresh rate", () => cards.Select(c => c.Hz).FirstOrDefault(hz => hz.Length > 0) is string hz ? $"{hz} Hz" : null);
        Try("BIOS", () => $"{Machine(Bios, "BaseBoardProduct")} {Machine(Bios, "BIOSVersion")}");
        Try("Windows build", () => Machine(WindowsKey, "CurrentBuildNumber") is string build ? $"{build}.{Machine(WindowsKey, "UBR") ?? 0}" : null);
        Try("power plan", PowerPlan);
        Try("power mode", () => PowerMode(Machine(Schemes, "ActiveOverlayAcPowerScheme") as string));
        Try("hardware-accelerated GPU scheduling", () => Machine(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode") is int mode ? mode == 2 ? "on" : "off" : null);
        Try("memory integrity", () => Machine(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled") is int on ? OnOff(on) : null);
        Try("Game Mode", () => OnOff(User(@"Software\Microsoft\GameBar", "AutoGameModeEnabled") as int? ?? 1)); // Windows has it on until somebody switches it off
        Try("background recording of Windows", () => User(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "HistoricalCaptureEnabled") is int on ? OnOff(on) : null);
        if (settings != null) { Files("cs2_video.txt", state.AddVideoSettings); Files("cs2_machine_convars.vcfg", state.AddFpsLimit); }
        return state;
    }

    static bool IsHarmless(Exception e) => e is IOException or UnauthorizedAccessException or SecurityException or ManagementException or COMException or InvalidCastException or FormatException;
    static string OnOff(int value) => value != 0 ? "on" : "off";

    static object? Machine(string key, string name) { using RegistryKey all = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64); using RegistryKey? k = all.OpenSubKey(key); return k?.GetValue(name); }
    static object? User(string key, string name) { using RegistryKey? k = Registry.CurrentUser.OpenSubKey(key); return k?.GetValue(name); }

    static string? PowerPlan() => Machine(Schemes, "ActivePowerScheme") is string id ? PlanName(Machine($@"{Schemes}\{id}", "FriendlyName") as string) ?? id : null;
    internal static bool HasPlan(Guid plan) { using RegistryKey all = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64); using RegistryKey? k = all.OpenSubKey($@"{Schemes}\{plan}"); return k != null; }
    internal static string? PlanName(Guid plan) => PlanName(Machine($@"{Schemes}\{plan}", "FriendlyName") as string);

    /// <summary>Windows saves the names of its own plans as "@file,-number,Balanced", and those of the user as they are.</summary>
    internal static string? PlanName(string? saved) => string.IsNullOrWhiteSpace(saved) ? null : saved![0] != '@' ? saved : saved.Split(new[] { ',' }, 3) is { Length: 3 } parts ? parts[2] : null;

    /// <summary>The switch under Settings, Power. It lies over the plan. Balanced is the normal one.</summary>
    internal static string? PowerMode(string? id) => id?.Trim('{', '}').ToLowerInvariant() switch
    {
        null or "" => null, "00000000-0000-0000-0000-000000000000" => "balanced", "ded574b5-45a0-4f42-8737-46345c09c238" => "best performance", "961cc777-2547-4f9d-8174-7d86181b8a7a" => "best power efficiency", string other => other
    };

    static string? Memory()
    {
        using var search = new ManagementObjectSearcher("SELECT Capacity, ConfiguredClockSpeed FROM Win32_PhysicalMemory"); double bytes = 0, speed = 0;
        foreach (ManagementBaseObject m in search.Get()) using (m) { bytes += Convert.ToDouble(m["Capacity"] ?? 0); speed = Math.Max(speed, Convert.ToDouble(m["ConfiguredClockSpeed"] ?? 0)); }
        return bytes > 0 ? $"{Numbers.Write(Math.Round(bytes / (1L << 30)))} GB{(speed > 0 ? $" at {Numbers.Write(speed)} MT/s" : "")}" : null;
    }

    /// <summary>The card with the most memory comes first, as in <see cref="BenchTest.DriverOf"/>.</summary>
    static List<(string Name, string Hz, double Memory)> Cards()
    {
        using var search = new ManagementObjectSearcher("SELECT Name, CurrentRefreshRate, AdapterRAM FROM Win32_VideoController"); var cards = new List<(string Name, string Hz, double Memory)>();
        foreach (ManagementBaseObject c in search.Get()) using (c) cards.Add(($"{c["Name"]}", $"{c["CurrentRefreshRate"]}", Convert.ToDouble(c["AdapterRAM"] ?? 0)));
        return cards.OrderByDescending(c => c.Memory).ToList();
    }
}
