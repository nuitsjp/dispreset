using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using DisPreset.View;
using Xunit;

namespace DisPreset.E2eTests;

internal static class PartialSwitchScenario
{
    internal static void Run(string file)
    {
        // 分岐条件
        var displays = new ValidationDisplays();
        var current = displays.Capture();
        var primary = current.Displays.First(d => d.Primary);
        // 保存データにだけ、現在は接続されていないデバイスを含める。
        var missing = new DisplayInfo { Key = "missing", Name = "未接続", Path = primary.Path };
        var saved = new DisplayLayout([.. current.Displays, missing], current.Modes);
        var store = new PresetStore(file);
        store.Put(new Preset("一部接続", saved), null);
        store.Put(new Preset("接続なし", new DisplayLayout([missing], current.Modes)), null);
        var original = File.ReadAllBytes(file);
        var window = new MainWindow(new PresetStore(file), displays) { ShowActivated = false };
        window.Show();
        window.UpdateLayout();

        // 手順1
        window.Presets.SelectedIndex = 0;
        Assert.True(window.Action.IsEnabled);
        var count = current.Displays.Length;
        Assert.Equal(current.Summary, window.Subtitle.Text);
        Assert.Contains($"保存した {count + 1} 台のうち、接続中の {count} 台", window.Status.Text, StringComparison.Ordinal);
        Assert.Equal(current.PreviewDisplays(current).Select(d => (d.Key, d.Number, d.X, d.Y, d.Details)),
            window.Displays.Items.Cast<DisplayInfo>().Select(d => (d.Key, d.Number, d.X, d.Y, d.Details)));
        Assert.Empty(displays.Calls);

        // 手順2
        Program.Click(window.Action);
        Assert.Contains($"接続中の {count} 台に適用しました", window.Status.Text, StringComparison.Ordinal);
        AssertApplied(displays, current);

        // 受け入れ条件
        displays.Calls.Clear();
        window.Tray.Menu.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == "一部接続").PerformClick();
        AssertApplied(displays, current);
        Assert.Equal(original, File.ReadAllBytes(file));
        displays.Calls.Clear();
        window.Presets.SelectedIndex = 1;
        Assert.False(window.Action.IsEnabled);
        Assert.Empty(window.Displays.Items);
        Assert.Contains("1台も接続されていません", window.Status.Text, StringComparison.Ordinal);
        Assert.Empty(displays.Calls);
        Console.WriteLine("一部接続のプレビュー・画面とトレイからの適用・保存内容の維持・全台未接続時の停止 OK");
    }

    private static void AssertApplied(ValidationDisplays displays, DisplayLayout expected)
    {
        Assert.Equal(2, displays.Calls.Count);
        Assert.False(displays.Calls[0].Persist);
        Assert.True(displays.Calls[1].Persist);
        Assert.All(displays.Calls, call => Assert.True(expected.Matches(call.Layout)));
    }
}
