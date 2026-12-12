using System;
using System.Linq;
using System.Windows.Forms;
using DisPreset.View;
using Xunit;

namespace DisPreset.E2eTests;

internal static class SwitchScenario
{
    internal static void Run(MainWindow window, ValidationDisplays displays)
    {
        // 開始条件
        Assert.Single(window.Presets.Items);
        Program.Click(window.CurrentButton);

        // 手順1
        window.Presets.SelectedIndex = 0;
        Assert.Equal("この構成を適用", window.Action.Content);

        // 手順2
        Program.Click(window.Action);

        // 受け入れ条件
        AssertApplied(displays);
        Assert.Contains("適用しました", window.Status.Text, StringComparison.Ordinal);
        Console.WriteLine("プリセット選択・確認操作なしで適用確定 OK");

        window.Close();
        Assert.False(window.IsVisible);
        displays.Calls.Clear();
        var items = window.Tray.Menu.Items.OfType<ToolStripMenuItem>().ToArray();
        var preset = Assert.IsType<Preset>(window.Presets.Items[0]);
        var menuItem = Assert.Single(items, item => item.Text == preset.Name);
        menuItem.PerformClick();
        AssertApplied(displays);
        Assert.False(window.IsVisible);
        items[0].PerformClick();
        Assert.True(window.IsVisible);
        Console.WriteLine("トレイ常駐・メニューから確認操作なしで適用確定・再表示 OK");
    }

    private static void AssertApplied(ValidationDisplays displays)
    {
        Assert.Equal(2, displays.Calls.Count);
        var temporary = displays.Calls[0];
        Assert.False(temporary.Persist);
        Assert.Equal((temporary.Layout, true), displays.Calls[1]);
    }
}
