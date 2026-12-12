using System;
using System.IO;
using System.Threading;
using System.Windows;
using DisPreset.View;
using DisPreset.Windows;

namespace DisPreset;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var instance = new Mutex(false, @"Local\DisPreset", out var created);
        Exit += (_, _) => instance.Dispose();
        if (!created)
        {
            MessageBox.Show("DisPreset は起動中です。タスクトレイのアイコンから開いてください。", "DisPreset");
            Shutdown();
            return;
        }

        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DisPreset", "presets.json");
        var window = new MainWindow(new PresetStore(file), new WindowsDisplays());
        MainWindow = window;
        window.Show();
        _ = window.StartUpdatesAsync(new GitHubUpdates());
    }
}
