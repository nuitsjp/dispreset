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
    private static int Main()
    {
        var app = new TestApp();
        app.Resources.Source = new Uri("/DisPreset;component/View/Styles.xaml", UriKind.Relative);
        return app.Run();
    }

    private sealed class TestApp : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            var file = Path.Combine(Path.GetTempPath(), $"DisPreset-{Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)}.json");
            try
            {
                var displays = new ValidationDisplays();
                var window = new MainWindow(new PresetStore(file), displays) { ShowActivated = false };
                window.Show();
                window.UpdateLayout();
                SaveScenario.Run(window, file);
                SwitchScenario.Run(window, displays);
                TimeoutScenario.Run(window, displays);
                Console.WriteLine("3 件成功。Windows の構成を読み取り、SDC_VALIDATE で検証しました。");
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
    internal DisplayLayout? Before { get; private set; }

    public DisplayLayout Capture()
    {
        var current = _windows.Capture();
        if (Calls.Count == 0)
        {
            Before = current;
        }

        return current;
    }

    public DisplayLayout Prepare(DisplayLayout layout) => _windows.Prepare(layout);

    public DisplayLayout Apply(DisplayLayout layout, bool persist)
    {
        Calls.Add((layout, persist));
        return _windows.Capture();
    }

    public void SetEffects(DisplayLayout desired, DisplayLayout active) =>
        Xunit.Assert.True(desired.Matches(active));
}
