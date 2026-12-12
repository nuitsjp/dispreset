using System;
using System.Diagnostics;
using DisPreset.View;
using Xunit;

namespace DisPreset.E2eTests;

internal static class TimeoutScenario
{
    internal static void Run(MainWindow window, ValidationDisplays displays)
    {
        // 分岐条件
        displays.Calls.Clear();
        window.Presets.SelectedIndex = 0;

        // 手順1
        var clock = Stopwatch.StartNew();
        Program.Click(window.Action);

        // 受け入れ条件
        Assert.InRange(clock.Elapsed.TotalSeconds, 15, 25);
        Assert.Equal(2, displays.Calls.Count);
        Assert.False(displays.Calls[0].Persist);
        Assert.Same(displays.Before, displays.Calls[1].Layout);
        Assert.False(displays.Calls[1].Persist);
        Assert.Contains("戻しました", window.Status.Text, StringComparison.Ordinal);
        Console.WriteLine($"時間切れ・復元 OK ({clock.Elapsed.TotalSeconds:F1} 秒)");
    }
}
