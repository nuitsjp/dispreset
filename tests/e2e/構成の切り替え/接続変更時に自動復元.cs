using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls.Primitives;
using DisPreset.View;
using DisPreset.Windows;
using Xunit;

namespace DisPreset.E2eTests;

internal static class RestoreScenario
{
    internal static void Run(string file)
    {
        // 分岐条件
        var displays = new SimulatedDisplays();
        var store = new PresetStore(file);
        store.Put(new Preset("作業", displays.Full), null);
        var original = File.ReadAllBytes(file);
        var window = new MainWindow(store, displays, () => displays.Connected) { ShowActivated = false };
        window.Show();
        window.UpdateLayout();
        Assert.True(window.RestoreEnabled.IsChecked);
        window.Presets.SelectedIndex = 0;
        Program.Click(window.Action);
        Assert.Equal("作業", window.RestoreTarget.Text);
        window.Close();
        Assert.False(window.IsVisible);

        // 手順1
        displays.Connected = [SimulatedDisplays.Right];
        displays.Active = displays.Prepare(displays.Full);
        window.RefreshConnections(monitorChanged: true);
        var single = Assert.Single(displays.Active.Displays);
        Assert.True(single.Primary);
        Assert.Equal(SimulatedDisplays.Right, single.Key);
        Assert.Equal(2, displays.Commits);

        // 手順2
        displays.Connected = [SimulatedDisplays.Primary, SimulatedDisplays.Right];
        window.RefreshConnections(monitorChanged: true);
        Assert.True(displays.Full.Matches(displays.Active));
        Assert.Equal(3, displays.Commits);

        // 受け入れ条件
        Assert.False(window.IsVisible);
        window.RefreshConnections(monitorChanged: false);
        Assert.Equal(3, displays.Commits);
        displays.Active = new DisplayLayout([displays.Full.Displays[0]], displays.Full.Modes);
        window.RefreshConnections(monitorChanged: false);
        Assert.Contains("解除", window.Status.Text, StringComparison.Ordinal);
        displays.Connected = [SimulatedDisplays.Primary];
        window.RefreshConnections(monitorChanged: true);
        Assert.Equal(3, displays.Commits);
        window.Show();
        window.Presets.SelectedIndex = 0;
        Program.Click(window.Action);
        window.RestoreEnabled.IsChecked = false;
        window.RestoreEnabled.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.False(new PresetStore(file).AutoRestoreEnabled);
        displays.Connected = [SimulatedDisplays.Primary, SimulatedDisplays.Right];
        window.RefreshConnections(monitorChanged: true);
        Assert.Equal(4, displays.Commits);
        Assert.Equal(original, File.ReadAllBytes(file));
        Console.WriteLine("常駐時の部分適用・再接続時の復元・手動変更とオフによる解除 OK");
    }
}

internal sealed class SimulatedDisplays : IDisplays
{
    internal const string Right = "right";
    internal const string Primary = "main";
    internal DisplayLayout Full { get; }
    internal DisplayLayout Active { get; set; }
    internal string[] Connected { get; set; } = [SimulatedDisplays.Primary, SimulatedDisplays.Right];
    internal int Commits { get; private set; }

    internal SimulatedDisplays()
    {
        var displays = new DisplayInfo[Connected.Length];
        var modes = new DisplayMode[Connected.Length * 2];
        for (var i = 0; i < Connected.Length; i++)
        {
            var source = 2 * i;
            var target = source + 1;
            displays[i] = new DisplayInfo
            {
                Key = Connected[i],
                Name = Connected[i],
                Path = new DisplayPath
                {
                    SourceId = (uint)i,
                    TargetId = (uint)i,
                    SourceIndex = (uint)source,
                    TargetIndex = (uint)target,
                    Frequency = 60,
                    Divisor = 1,
                    Flags = 1,
                    Rotation = 1
                },
                Scale = 125,
                Hdr = i == 0
            };
            modes[source] = new DisplayMode { Kind = 1, Id = (uint)i, Width = 1920, Height = 1080, X = i * 1920 };
            modes[target] = new DisplayMode { Kind = 2, Id = (uint)i };
        }

        Active = Full = new DisplayLayout(displays, modes);
    }

    public DisplayLayout Capture() => Active;

    public DisplayLayout Prepare(DisplayLayout layout) => WindowsDisplays.Resolve(layout,
        Connected.ToDictionary(key => key, key => new[] { Full.Find(key)!.Path }, StringComparer.OrdinalIgnoreCase));

    public DisplayLayout Apply(DisplayLayout layout, bool persist)
    {
        if (persist)
        {
            Commits++;
        }

        Active = layout;
        return Active;
    }

    public void SetEffects(DisplayLayout desired, DisplayLayout active)
    {
        Assert.All(desired.Displays, d => Assert.True(d.MatchesEffects(active.Find(d.Key)!)));
    }
}
