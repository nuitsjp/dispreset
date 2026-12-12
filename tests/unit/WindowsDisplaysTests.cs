using System;
using System.Collections.Generic;
using System.Linq;
using DisPreset.Windows;
using Xunit;

namespace DisPreset.UnitTests;

public sealed class WindowsDisplaysTests
{
    private const int ScreenWidth = 1_920;
    private const int ScreenHeight = 1_080;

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

    [Fact]
    public void RejectsThePresetIfOnlyUnrelatedDisplaysAreConnected()
    {
        var saved = TestLayout.Single(ScreenWidth);
        var available = new Dictionary<string, DisplayPath[]>
        {
            ["extra"] = [saved.Displays[0].Path],
        };

        var error = Assert.Throws<InvalidOperationException>(() => WindowsDisplays.Resolve(saved, available));

        Assert.Equal("このプリセットのディスプレイが1台も接続されていません。", error.Message);
    }

    [Fact]
    public void RefusesToSubstituteADifferentOutputPathForAConnectedMonitor()
    {
        var saved = TestLayout.Single(ScreenWidth);
        var available = new Dictionary<string, DisplayPath[]>
        {
            [TestLayout.MonitorKey] = [new DisplayPath { SourceId = 7 }],
        };

        var error = Assert.Throws<InvalidOperationException>(() => WindowsDisplays.Resolve(saved, available));

        Assert.Contains(TestLayout.MonitorName, error.Message, StringComparison.Ordinal);
        Assert.Contains("保存時の出力経路が見つかりません", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ClosesTheGapWithoutMovingThePrimaryOrChangingRelativePositionsInAnAdjacentGroup()
    {
        const string lower = "lower";
        const string upper = "upper";
        const string removed = "removed";
        const string primary = "primary";
        (string Key, int X, int Y)[] positions =
        [
            (lower, 2 * ScreenWidth, ScreenHeight),
            (upper, 2 * ScreenWidth, 0),
            (removed, ScreenWidth, 0),
            (primary, 0, 0),
        ];
        var saved = ExtendedLayout(positions);
        var originalModes = (DisplayMode[])saved.Modes.Clone();

        var partial = WindowsDisplays.Resolve(saved, Connected(saved, primary, upper, lower));

        Assert.Equal([(lower, ScreenWidth, ScreenHeight), (upper, ScreenWidth, 0), (primary, 0, 0)], Positions(partial));
        Assert.Equal(6, partial.Modes.Length);
        Assert.Equal(positions, Positions(saved));
        Assert.Equal(originalModes, saved.Modes);

        var fullyReconnected = WindowsDisplays.Resolve(saved, Connected(saved, primary, removed, upper, lower));

        Assert.Equal(positions, Positions(fullyReconnected));
        Assert.True(saved.Matches(fullyReconnected));
    }

    [Fact]
    public void UsesTheFirstRemainingSavedPathAsPrimaryWhenTheOriginalPrimaryIsDisconnected()
    {
        const string primary = "primary";
        const string lower = "lower";
        const string upper = "upper";
        var saved = ExtendedLayout(
            (primary, 0, 0), (lower, ScreenWidth, ScreenHeight), (upper, ScreenWidth, 0));

        var partial = WindowsDisplays.Resolve(saved, Connected(saved, upper, lower));

        Assert.Equal([(lower, 0, 0), (upper, 0, -ScreenHeight)], Positions(partial));
    }

    [Fact]
    public void JoinsScreensThatOnlyMeetAtACornerAfterTheMiddleScreenIsRemoved()
    {
        var saved = ExtendedLayout(("main", 0, 0), ("middle", -ScreenWidth, 0), ("lower", -ScreenWidth, ScreenHeight));

        var partial = WindowsDisplays.Resolve(saved, Connected(saved, "main", "lower"));

        Assert.Equal([("main", 0, 0), ("lower", -ScreenWidth, 0)], Positions(partial));
    }

    [Fact]
    public void PreservesDisplaySettingsAndAnAbsentDesktopModeWhenOnlyOneScreenRemains()
    {
        var original = ExtendedLayout(("main", 0, 0), ("left", -ScreenWidth, 0));
        var path = original.Displays[1].Path;
        path.Flags |= 8;
        path.SourceIndex = (path.SourceIndex << 16) | ushort.MaxValue;
        path.TargetIndex = (path.TargetIndex << 16) | ushort.MaxValue;
        var left = new DisplayInfo { Key = "left", Name = "左", Path = path, Scale = 150, Hdr = true };
        var saved = new DisplayLayout([original.Displays[0], left], original.Modes);

        var partial = WindowsDisplays.Resolve(saved, Connected(saved, left.Key));

        var single = Assert.Single(partial.Displays);
        Assert.True(single.Primary);
        Assert.Equal(left.Details, single.Details);
        Assert.Equal(-1, single.Path.DesktopMode);
        Assert.Equal(2, partial.Modes.Length);
        Assert.Equal(-ScreenWidth, left.X);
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
            [CloneDisplay(TestLayout.MonitorKey, 2, 0, 1, 2), CloneDisplay(secondMonitor, 3, 0, 3, 4)],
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

    [Fact]
    public void CompactsVirtualModeReferencesWithoutSplittingASharedCloneSource()
    {
        const string removed = "removed";
        const string another = "another";
        var saved = new DisplayLayout(
            [
                CloneDisplay(removed, 2, 2, 0, 1),
                CloneDisplay(TestLayout.MonitorKey, 3, 2, 3, 4),
                CloneDisplay(another, 4, 2, 5, 6),
            ],
            [
                new DisplayMode { Kind = 2, Adapter = 10, Id = 2 },
                new DisplayMode { Kind = 3, Adapter = 10, Id = 2 },
                new DisplayMode { Kind = 1, Adapter = 10, Width = ScreenWidth, Height = ScreenHeight },
                new DisplayMode { Kind = 2, Adapter = 10, Id = 3 },
                new DisplayMode { Kind = 3, Adapter = 10, Id = 3 },
                new DisplayMode { Kind = 2, Adapter = 10, Id = 4 },
                new DisplayMode { Kind = 3, Adapter = 10, Id = 4 },
            ]);

        var partial = WindowsDisplays.Resolve(saved, Connected(saved, TestLayout.MonitorKey, another));

        Assert.Equal(5, partial.Modes.Length);
        Assert.Equal([(TestLayout.MonitorKey, 0, 0), (another, 0, 0)], Positions(partial));
        Assert.Equal(partial.Displays[0].Path.SourceMode, partial.Displays[1].Path.SourceMode);
        Assert.All(partial.Displays, display =>
        {
            Assert.Equal(5u, display.Path.SourceIndex & ushort.MaxValue);
            Assert.Equal(display.Path.TargetId, partial.Modes[display.Path.TargetMode].Id);
            Assert.Equal(display.Path.TargetId, partial.Modes[display.Path.DesktopMode].Id);
        });
    }

    private static DisplayLayout ExtendedLayout(params (string Key, int X, int Y)[] positions)
    {
        var displays = new DisplayInfo[positions.Length];
        var modes = new DisplayMode[2 * positions.Length];
        for (var i = 0; i < positions.Length; i++)
        {
            var (key, x, y) = positions[i];
            var source = 2 * i;
            var target = source + 1;
            var id = (uint)i;
            displays[i] = new DisplayInfo
            {
                Key = key,
                Name = key,
                Path = new DisplayPath
                {
                    SourceAdapter = 10,
                    SourceId = id,
                    SourceIndex = (uint)source,
                    TargetAdapter = 10,
                    TargetId = id,
                    TargetIndex = (uint)target,
                    Rotation = 1,
                    Frequency = 60,
                    Divisor = 1,
                    Flags = 1,
                },
            };
            modes[source] = new DisplayMode
            {
                Kind = 1,
                Adapter = 10,
                Id = id,
                Width = ScreenWidth,
                Height = ScreenHeight,
                X = x,
                Y = y,
            };
            modes[target] = new DisplayMode { Kind = 2, Adapter = 10, Id = id };
        }

        return new DisplayLayout(displays, modes);
    }

    private static Dictionary<string, DisplayPath[]> Connected(DisplayLayout saved, params string[] keys) =>
        keys.ToDictionary(key => key, key => new[] { saved.Find(key)!.Path }, StringComparer.OrdinalIgnoreCase);

    private static (string Key, int X, int Y)[] Positions(DisplayLayout layout) =>
        Array.ConvertAll(layout.Displays, display => (display.Key, display.X, display.Y));

    private static DisplayInfo CloneDisplay(string key, uint targetId, uint sourceMode, uint targetMode, uint desktopMode) =>
        new()
        {
            Key = key,
            Name = key,
            Path = new DisplayPath
            {
                SourceAdapter = 10,
                SourceIndex = (sourceMode << 16) | 5, // 複製グループ 5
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
