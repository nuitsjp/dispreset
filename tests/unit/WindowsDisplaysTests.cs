using System;
using System.Collections.Generic;
using DisPreset.Windows;
using Xunit;

namespace DisPreset.UnitTests;

public sealed class WindowsDisplaysTests
{
    [Theory]
    [InlineData(@"\\.\DISPLAY2", 2)]
    [InlineData(@"\\.\DISPLAY12", 12)]
    [InlineData(@"\\.\DISPLAY0", null)]
    [InlineData(@"\\.\DISPLAY1\Monitor0", null)]
    [InlineData("Unknown", null)]
    public void ReadsWindowsDisplayNumberFromGdiDeviceName(string name, int? expected)
    {
        Assert.Equal(expected, DisplayConfig.ParseNumber(name));
    }

    [Fact]
    public void ShowsTheConnectedDisplayNumberWithoutRenumberingTheStoredPaths()
    {
        var saved = TestLayout.Single(1_920);
        var current = TestLayout.Single(2_560);
        current.Displays[0].Number = 3;
        var display = Assert.Single(saved.PreviewDisplays(current));
        Assert.Equal("3", display.NumberLabel);
        Assert.Equal(1_920, display.Width);
        Assert.Equal("—", Assert.Single(saved.PreviewDisplays(null)).NumberLabel);
    }

    [Fact]
    public void AnExtraConnectedScreenIsNotAddedToThePreset()
    {
        var saved = TestLayout.Single(1_920);
        var available = new Dictionary<string, DisplayPath[]>
        {
            [TestLayout.MonitorKey] = [saved.Displays[0].Path],
            ["extra"] = [new DisplayPath { SourceId = 1, TargetId = 3 }]
        };

        var resolved = WindowsDisplays.Resolve(saved, available);
        Assert.Equal(TestLayout.MonitorKey, Assert.Single(resolved.Displays).Key);
    }

    [Fact]
    public void DistinguishesPhysicalRefreshRatesAtTheSameDesktopFrequency()
    {
        var saved = TestLayout.Single(1_920).Displays[0];
        var active = TestLayout.Single(1_920).Displays[0];
        saved.Target = new DisplayMode { VerticalNumerator = 120, VerticalDenominator = 1 };
        active.Target = new DisplayMode { VerticalNumerator = 60, VerticalDenominator = 1 };
        Assert.False(saved.Matches(active));

        active.Target = new DisplayMode { VerticalNumerator = 120_000, VerticalDenominator = 1_000 };
        Assert.True(saved.Matches(active));
    }

    [Fact]
    public void OnlyChecksEffectValuesThatWereAvailableAtCaptureTime()
    {
        var saved = TestLayout.Single(1_920).Displays[0];
        var unavailable = new DisplayInfo();
        Assert.False(saved.MatchesEffects(unavailable));
        Assert.False(saved.MatchesEffects(new DisplayInfo { Hdr = false, Scale = saved.Scale }));
        Assert.False(saved.MatchesEffects(new DisplayInfo { Hdr = saved.Hdr, Scale = 100 }));
        Assert.True(unavailable.MatchesEffects(saved));
    }

    [Theory]
    [InlineData(false, "が見つかりません")]
    [InlineData(true, "保存時の出力経路が見つかりません")]
    public void RefusesToSubstituteADifferentMonitorOrOutputPath(bool monitorConnected, string message)
    {
        var saved = TestLayout.Single(1_920);
        var available = new Dictionary<string, DisplayPath[]>();
        if (monitorConnected)
        {
            available.Add(TestLayout.MonitorKey, [new DisplayPath { SourceId = 7 }]);
        }

        var error = Assert.Throws<InvalidOperationException>(() => WindowsDisplays.Resolve(saved, available));

        Assert.Contains(TestLayout.MonitorName, error.Message, StringComparison.Ordinal);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RemapsAdaptersAndTargetForTheMatchingSourcePathWithoutAlteringTheSavedLayout()
    {
        var saved = TestLayout.Single(1_920);
        var original = Assert.Single(saved.Displays).Path;
        var available = new Dictionary<string, DisplayPath[]>
        {
            [TestLayout.MonitorKey] =
            [
                new DisplayPath { SourceId = 7, SourceAdapter = 90, TargetAdapter = 91, TargetId = 4 },
                new DisplayPath { SourceId = original.SourceId, SourceAdapter = 20, TargetAdapter = 21, TargetId = 9 },
            ],
        };

        var resolved = WindowsDisplays.Resolve(saved, available);

        var display = Assert.Single(resolved.Displays);
        Assert.Equal(20, display.Path.SourceAdapter);
        Assert.Equal(21, display.Path.TargetAdapter);
        Assert.Equal(9u, display.Path.TargetId);
        Assert.Equal(20, resolved.Modes[original.SourceMode].Adapter);
        Assert.Equal(21, resolved.Modes[original.TargetMode].Adapter);
        Assert.Equal(9u, resolved.Modes[original.TargetMode].Id);
        Assert.Equal(original.TargetId, saved.Modes[original.TargetMode].Id);
        Assert.Equal(original.TargetAdapter, saved.Modes[original.TargetMode].Adapter);
        Assert.Equal(original.SourceAdapter, saved.Modes[original.SourceMode].Adapter);
        Assert.True(saved.Matches(resolved));
    }

    [Fact]
    public void KeepsCloneSourceSharedAndRemapsEachVirtualDesktopImageMode()
    {
        const string secondMonitor = "monitor-b";
        var saved = new DisplayLayout(
            [CloneDisplay(TestLayout.MonitorKey, 2, 1, 2), CloneDisplay(secondMonitor, 3, 3, 4)],
            [
                new DisplayMode { Kind = 1, Adapter = 10, Width = 1_920, Height = 1_080 },
                new DisplayMode { Kind = 2, Adapter = 10, Id = 2 },
                new DisplayMode { Kind = 3, Adapter = 10, Id = 2 },
                new DisplayMode { Kind = 2, Adapter = 10, Id = 3 },
                new DisplayMode { Kind = 3, Adapter = 10, Id = 3 },
            ]);
        var available = new Dictionary<string, DisplayPath[]>
        {
            [TestLayout.MonitorKey] = [new DisplayPath { SourceAdapter = 20, TargetAdapter = 21, TargetId = 7 }],
            [secondMonitor] = [new DisplayPath { SourceAdapter = 20, TargetAdapter = 22, TargetId = 8 }],
        };

        var resolved = WindowsDisplays.Resolve(saved, available);

        Assert.All(resolved.Displays, display =>
        {
            Assert.Equal(0, display.Path.SourceMode);
            Assert.Equal(5u, display.Path.SourceIndex & ushort.MaxValue);
            Assert.True(display.Primary);
        });
        Assert.Equal((21L, 7u), (resolved.Modes[2].Adapter, resolved.Modes[2].Id));
        Assert.Equal((22L, 8u), (resolved.Modes[4].Adapter, resolved.Modes[4].Id));
        Assert.True(saved.Matches(resolved));
    }

    private static DisplayInfo CloneDisplay(string key, uint targetId, uint targetMode, uint desktopMode) =>
        new()
        {
            Key = key,
            Name = key,
            Path = new DisplayPath
            {
                SourceAdapter = 10,
                SourceIndex = 5, // 共有ソースモード 0、複製グループ 5
                TargetAdapter = 10,
                TargetId = targetId,
                TargetIndex = (targetMode << 16) | desktopMode,
                Rotation = 1,
                Frequency = 60,
                Divisor = 1,
                Flags = 1 | 8, // 有効、仮想モード対応
            },
        };
}
