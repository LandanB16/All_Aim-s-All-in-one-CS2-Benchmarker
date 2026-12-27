using System.IO;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>A test that needs something Wine does not have. It is skipped there, and the reason is shown. On GitHub's Windows PC nothing is skipped.</summary>
sealed class WindowsFactAttribute : FactAttribute
{
    public static readonly bool Wine = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Wine") != null;
    public bool NeedsPowerShell { get => false; set { if (value && Wine) Skip = "Wine has no Windows PowerShell"; } }
    public bool NeedsWindows { get => false; set { if (value && Wine) Skip = "Wine does this differently from Windows"; } }
}
