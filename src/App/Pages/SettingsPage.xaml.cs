using System.Windows.Controls;
using Cs2Benchmark.App.Shell;

namespace Cs2Benchmark.App.Pages;

partial class SettingsPage : UserControl
{
    public SettingsPage(AppModel model, MainWindow window)
    {
        InitializeComponent(); Sky.IsChecked = model.Settings.AnimatedSky && Motion.WindowsAllowsIt; Sky.IsEnabled = Motion.WindowsAllowsIt; Where.Text = model.Root; Where.ToolTip = model.Root; Version.Text = $"CS2 Benchmark {typeof(SettingsPage).Assembly.GetName().Version!.ToString(3)}";
        SkyNote.Text = Motion.WindowsAllowsIt ? "Clouds drift and stars twinkle while this window is in front. It always stands still while a test runs or another program is in front." : "Animations are switched off in Windows: Settings, Accessibility, Visual effects.";
        void Change() { model.Settings.AnimatedSky = Sky.IsChecked == true; window.UpdateMotion(); model.SaveSettings(); }
        Sky.Checked += delegate { Change(); }; Sky.Unchecked += delegate { Change(); }; Open.Click += delegate { Folders.Open(model.Root, model); };
        Loaded += delegate { ResetColors.IsEnabled = model.Settings.Colors.Count > 0; }; ResetColors.Click += delegate { model.Settings.Colors.Clear(); model.SaveSettings(); ResetColors.IsEnabled = false; model.Reload(); };
    }
}
