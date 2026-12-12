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
        Program.WhenOpened<KeepDialog>(dialog => Program.Click(dialog.Keep));
        Program.Click(window.Action);

        // 受け入れ条件
        Assert.Equal(2, displays.Calls.Count);
        var temporary = displays.Calls[0];
        Assert.False(temporary.Persist);
        Assert.Equal((temporary.Layout, true), displays.Calls[1]);
        Assert.Contains("適用しました", window.Status.Text, StringComparison.Ordinal);
        Console.WriteLine("プリセット選択・一時適用・確定 OK");

        window.Close();
        Assert.False(window.IsVisible);
        displays.Calls.Clear();
        var items = window.Tray.Menu.Items.OfType<ToolStripMenuItem>().ToArray();
        var preset = Assert.IsType<Preset>(window.Presets.Items[0]);
        var menuItem = Assert.Single(items, item => item.Text == preset.Name);
        Program.WhenOpened<KeepDialog>(dialog => dialog.Close());
        menuItem.PerformClick();
        Assert.Equal(2, displays.Calls.Count);
        Assert.Same(displays.Before, displays.Calls[1].Layout);
        Assert.False(displays.Calls[1].Persist);
        Assert.False(window.IsVisible);
        items[0].PerformClick();
        Assert.True(window.IsVisible);
        Console.WriteLine("トレイ常駐・メニューから適用・確認画面を閉じて復元・再表示 OK");
    }
}
