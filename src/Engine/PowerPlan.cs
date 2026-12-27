using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>The power plans of Windows. The tests use others, so that they never change the PC they run on.</summary>
class PowerPlans
{
    public virtual Guid Active()
    {
        int error = Native.PowerGetActiveScheme(IntPtr.Zero, out IntPtr at); if (error != 0) throw new Win32Exception(error);
        try { return (Guid)Marshal.PtrToStructure(at, typeof(Guid))!; } finally { Native.LocalFree(at); }
    }
    public virtual void Use(Guid plan) { int error = Native.PowerSetActiveScheme(IntPtr.Zero, ref plan); if (error != 0) throw new Win32Exception(error); }
    public virtual bool Has(Guid plan) => PcInfo.HasPlan(plan);
    public virtual string Name(Guid plan) => PcInfo.PlanName(plan) ?? plan.ToString();
}

/// <summary>
/// Uses the plan "High performance" only while a test runs. Which plan the user has is written down before it is changed, and the note stays until that one is back. So it also comes back
/// after a crash or a power cut: Windows itself would keep the plan of the test.
/// </summary>
sealed class PowerPlan
{
    public static readonly Guid High = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    readonly Installation at;
    public PowerPlan(Installation at) => this.at = at;

    /// <summary>Why it cannot be used, or null. Some laptops only have the plan "Balanced".</summary>
    public string? Problem => at.Power.Has(High) ? null : "Windows has no power plan \"High performance\" on this PC. Switch \"High performance during tests\" off under Settings";

    /// <summary>Returns what was done.</summary>
    public string Use()
    {
        Restore(); // what an interrupted test left behind, or its plan would be taken for the one of the user
        Guid own = at.Power.Active(); if (own == High) return "Power plan: High performance, as always on this PC";
        string fresh = at.PowerState + ".new"; SafeFile.WriteNew(fresh, Encoding.UTF8.GetBytes(new Json.Map { ["Own"] = own.ToString() }.ToText())); SafeFile.Move(fresh, at.PowerState); // from here on it comes back
        at.Power.Use(High); return $"Power plan: High performance until this test ends, then {at.Power.Name(own)} again";
    }

    /// <summary>Puts the plan of the user back. Returns its name, or null when there was nothing to do. When somebody has chosen another plan meanwhile, that one stays.</summary>
    public string? Restore()
    {
        if (!File.Exists(at.PowerState)) return null;
        Guid own;
        try { if (!Guid.TryParse((Json.Parse(Encoding.UTF8.GetString(SafeFile.Read(at.PowerState))) as Json.Map)?.Text("Own"), out own)) throw new FormatException("it names no plan"); }
        catch (FormatException e) { SafeFile.Delete(at.PowerState); throw new InvalidDataException($"the note about your own plan was damaged ({e.Message}). Choose your plan in the Control Panel under Power Options"); }
        bool changed = at.Power.Active() == High; if (changed) at.Power.Use(own);
        SafeFile.Delete(at.PowerState); return changed ? at.Power.Name(own) : null;
    }

    /// <summary>For the start of the window. Returns a message, or null when there was nothing to do.</summary>
    public string? Repair() => Restore() is string own ? $"An earlier test was interrupted. Your power plan {own} was put back" : null;
}
