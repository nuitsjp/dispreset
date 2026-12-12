using System;
using System.Linq;
using DisPreset.View;
using DisPreset.Windows;
using Xunit;

namespace DisPreset.E2eTests;

internal static class SaveScenario
{
    internal static void Run(MainWindow window, string file)
    {
        // 開始条件
        Assert.Empty(window.Presets.Items);
        Assert.NotEmpty(window.Displays.Items);

        // 手順1
        Program.Click(window.CurrentButton);
        var original = window.Displays.Items.Cast<DisplayInfo>().ToArray();
        Assert.Contains(original, d => d.Primary);
        Assert.True(window.Preview.ActualWidth > 0);

        // 手順2
        const string name = "デスク A";
        Program.WhenOpened<NameDialog>(dialog =>
        {
            dialog.Input.Text = name;
            Program.Click(dialog.Save);
        });
        Program.Click(window.Action);

        // 受け入れ条件
        Assert.Equal(name, window.Heading.Text);
        var reader = new PresetStore(file);
        reader.Load();
        var saved = Assert.Single(reader.Items);
        Assert.Equal(name, saved.Name);
        var windows = new WindowsDisplays();
        var preview = saved.Layout.PreviewDisplays(windows.Capture());
        Assert.Equal(original.Select(d => (d.Key, d.Number, d.X, d.Y, d.Details)),
            preview.Select(d => (d.Key, d.Number, d.X, d.Y, d.Details)));
        Assert.Equal(original.Select(d => d.NumberLabel), window.Displays.Items.Cast<DisplayInfo>().Select(d => d.NumberLabel));
        var validated = windows.Prepare(saved.Layout);
        Assert.True(saved.Layout.Matches(validated));
        Console.WriteLine($"保存・再読込 OK ({saved.Layout.Summary})");
    }
}
