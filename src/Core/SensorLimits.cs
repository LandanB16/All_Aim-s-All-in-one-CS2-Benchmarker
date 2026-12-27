using System;

namespace Cs2Benchmark.Core;

/// <summary>
/// Says when a value of a sensor is one to look at, and why. The limits are where common parts begin to slow themselves down, so they are a hint and not the
/// limit of this very part. Only a value that the part itself reports, such as its distance to its limit, is exact.
/// </summary>
public sealed record SensorLimits(string Why, bool Low = false)
{
    const string Degrees = "\u00B0C";

    /// <returns>Null when nothing is wrong, or when nothing is known about this value.</returns>
    public static SensorLimits? Of(string name, string unit, double? min, double? average, double? max)
    {
        bool Has(string part) => name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        if (Has("Distance to TjMax")) return min <= 3 ? new("the processor was at its own temperature limit, or nearly", true) : null;
        if (unit == "% of the time") return average > 0 && (Has("Thermal") || Has("PROCHOT") || Has("Overheat")) ? new($"slowed down because of heat for {Numbers.Show(average!.Value, "0.#")} % of the time") : null;
        if (unit != Degrees || max is not double top) return null;
        (double limit, string what) = Has("GPU Memory") || Has("Hot Spot") ? (100, "graphics cards slow down not far above this")
            : Has("GPU") ? (83, "many graphics cards lower their clock from here on")
            : Has("SPD") || Has("DIMM") ? (80, "DDR5 memory is made for up to 85 \u00B0C, and gets errors sooner when it is overclocked")
            : Has("Drive") ? (70, "SSDs slow down from about here on")
            : Has("CPU") || Has("Core") || Has("CCD") ? (90, "processors slow down between about 90 and 105 \u00B0C") : (double.MaxValue, "");
        return top >= limit ? new($"reached {Numbers.Show(top, "0.#")} \u00B0C, and {what}") : null;
    }
}
