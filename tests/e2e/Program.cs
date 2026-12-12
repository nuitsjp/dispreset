using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DisPreset.View;
using DisPreset.Windows;

namespace DisPreset.E2eTests;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var app = new TestApp();
        app.Resources.Source = new Uri("/DisPreset;component/View/Styles.xaml", UriKind.Relative);
        app.NoPhysicalDisplays = args.Contains("--no-physical-displays", StringComparer.Ordinal);
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        return app.Run();
    }

    private sealed class TestApp : Application
    {
        internal bool NoPhysicalDisplays { get; set; }

        protected override async void OnStartup(StartupEventArgs e)
        {
            var file = Path.Combine(Path.GetTempPath(), $"DisPreset-{Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)}.json");
            var partialFile = Path.ChangeExtension(file, "partial.json");
            var restoreFile = Path.ChangeExtension(file, "restore.json");
            var updateFile = Path.ChangeExtension(file, "update.json");
            var startupFile = Path.ChangeExtension(file, "startup.json");
            var shortcutFile = Path.ChangeExtension(file, "shortcut.json");
            try
            {
                if (!NoPhysicalDisplays)
                {
                    var displays = new ValidationDisplays();
                    var window = new MainWindow(new PresetStore(file), displays) { ShowActivated = false };
                    window.Show();
                    window.UpdateLayout();
                    SaveScenario.Run(window, file);
                    SwitchScenario.Run(window, displays);
                    PartialSwitchScenario.Run(partialFile);
                    Console.WriteLine("実機 3 件成功。Windows の構成を読み取り、SDC_VALIDATE で検証しました。");
                }

                RestoreScenario.Run(restoreFile);
                await UpdateScenario.RunAsync(updateFile);
                SignInScenario.Run(startupFile);
                await ShortcutScenario.RunAsync(shortcutFile);
                Console.WriteLine("接続変更・更新・自動起動・ショートカットの画面テスト 4 件成功。");
                Shutdown(0);
            }
            catch (Exception error) when (error is Xunit.Sdk.XunitException or InvalidOperationException or IOException)
            {
                Console.Error.WriteLine(error);
                Shutdown(1);
            }
            finally
            {
                File.Delete(file);
                File.Delete(partialFile);
                File.Delete(restoreFile);
                File.Delete(Path.ChangeExtension(restoreFile, "autorestore.json"));
                File.Delete(updateFile);
                File.Delete(startupFile);
                File.Delete(shortcutFile);
            }
        }
    }

    internal static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    internal static void WhenOpened<T>(Action<T> action) where T : Window
    {
        Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            action(Application.Current.Windows.OfType<T>().Single()));
    }
}

// 実機の接続と保存内容を Windows で検証し、書き込みだけを記録に置き換える。
internal sealed class ValidationDisplays : IDisplays
{
    private readonly WindowsDisplays _windows = new();
    internal List<(DisplayLayout Layout, bool Persist)> Calls { get; } = [];

    public DisplayLayout Capture() => _windows.Capture();

    public DisplayLayout Prepare(DisplayLayout layout) => _windows.Prepare(layout);

    public DisplayLayout Apply(DisplayLayout layout, bool persist)
    {
        Calls.Add((layout, persist));
        return _windows.Capture();
    }

    public void SetEffects(DisplayLayout desired, DisplayLayout active) =>
        Xunit.Assert.True(desired.Matches(active));
}
