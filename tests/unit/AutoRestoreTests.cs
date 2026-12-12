using DisPreset.Windows;
using Xunit;

namespace DisPreset.UnitTests;

public sealed class AutoRestoreTests
{
    private const string Main = "main";
    private const string Second = "second";
    private const string Other = "other";

    [Fact]
    public void RestoresTheFullPresetAfterApplyingItWithOneMonitorMissing()
    {
        var saved = new Preset("作業", Layout(Main, Second));
        var partial = Layout(Main);
        var restore = new AutoRestore();
        restore.Track(saved, saved.Layout, [Main, Second]);

        Assert.Same(saved, restore.Check(partial, [Main], monitorChanged: true));
        restore.Track(saved, partial, [Main]);
        Assert.Same(saved, restore.Check(partial, [Main, Second], monitorChanged: true));
        restore.Track(saved, saved.Layout, [Main, Second]);

        Assert.Null(restore.Check(saved.Layout, ["SECOND", "MAIN"], monitorChanged: false));
        Assert.Same(saved, restore.Tracked);
    }

    [Fact]
    public void RemainsArmedWhenAllPresetMonitorsAreDisconnected()
    {
        var active = Layout(Main);
        var saved = new Preset("作業", active);
        var restore = new AutoRestore();
        restore.Track(saved, active, [Main]);

        Assert.Null(restore.Check(null, [], monitorChanged: true));
        Assert.Null(restore.Check(null, [Main], monitorChanged: true));
        Assert.Same(saved, restore.Check(active, [Main], monitorChanged: false));
    }

    [Fact]
    public void RenamingThePresetPreservesThePendingRestore()
    {
        var active = Layout(Main);
        var saved = new Preset("作業", active);
        var renamed = new Preset("会議", active);
        var restore = new AutoRestore();
        restore.Track(saved, active, [Main]);
        Assert.Null(restore.Check(null, [], monitorChanged: true));

        restore.Rename(saved, renamed);

        Assert.Same(renamed, restore.Check(active, [Main], monitorChanged: true));
    }

    [Fact]
    public void DetectsAConnectionChangeWhenOnlyTheDisplayNotificationArrives()
    {
        var saved = new Preset("作業", Layout(Main, Second));
        var restore = new AutoRestore();
        restore.Track(saved, saved.Layout, [Main, Second]);

        Assert.Same(saved, restore.Check(Layout(Main), [Main], monitorChanged: false));
    }

    [Fact]
    public void ATransientLayoutDuringDeviceArrivalDoesNotCancelThePreset()
    {
        var saved = new Preset("作業", Layout(Main, Second));
        var restore = new AutoRestore();
        restore.Track(saved, saved.Layout, [Main, Second]);

        Assert.Null(restore.Check(Layout(Main), [Main, Second], monitorChanged: true));
        Assert.Same(saved, restore.Check(Layout(Main), [Main], monitorChanged: false));
    }

    [Fact]
    public void ALayoutChangeWithNoConnectionChangeCancelsThePreset()
    {
        var saved = new Preset("作業", Layout(Main, Second));
        var restore = new AutoRestore();
        restore.Track(saved, saved.Layout, [Main, Second]);

        // Windows で 2 台目を無効にしても、デバイスは接続されたまま。
        Assert.Null(restore.Check(Layout(Main), [Main, Second], monitorChanged: false));
        Assert.Null(restore.Tracked);
        Assert.Null(restore.Check(Layout(Main), [Main], monitorChanged: true));
    }

    [Fact]
    public void AnUnrelatedMonitorDoesNotCauseAnApplyOrGetDisabled()
    {
        var saved = new Preset("作業", Layout(Main, Second));
        var restore = new AutoRestore();
        restore.Track(saved, saved.Layout, [Main, Second]);

        Assert.Null(restore.Check(Layout(Main, Second, Other), [Main, Second, Other], monitorChanged: true));
        Assert.Null(restore.Check(Layout(Main, Other), [Main, Other], monitorChanged: true));
        Assert.Same(saved, restore.Check(Layout(Main), [Main], monitorChanged: true));
    }

    private static DisplayLayout Layout(params string[] keys)
    {
        var displays = new DisplayInfo[keys.Length];
        var modes = new DisplayMode[keys.Length * 2];
        for (var index = 0; index < keys.Length; index++)
        {
            var source = 2 * index;
            var target = source + 1;
            var output = (uint)index;
            displays[index] = new DisplayInfo
            {
                Key = keys[index],
                Name = keys[index],
                Path = new DisplayPath
                {
                    SourceId = output,
                    TargetId = output,
                    SourceIndex = (uint)source,
                    TargetIndex = (uint)target,
                    Rotation = 1,
                    Frequency = 60,
                    Divisor = 1,
                    Flags = 1
                }
            };
            modes[source] = new DisplayMode { Kind = 1, Id = output, X = 1_920 * index, Width = 1_920, Height = 1_080 };
            modes[target] = new DisplayMode { Kind = 2, Id = output };
        }

        return new DisplayLayout(displays, modes);
    }
}
