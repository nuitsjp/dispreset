using System;
using System.Collections.Generic;
using Xunit;

namespace DisPreset.UnitTests;

public sealed class DisplaySwitchTests
{
    private readonly DisplayLayout _requested = TestLayout.Single(2_560);
    private readonly TestDisplays _displays = new(TestLayout.Single(1_920), TestLayout.Single(2_560));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AppliesTemporarilyAndSavesOnlyTheConfirmedLayout(bool confirmed)
    {
        var result = new DisplaySwitch(_displays).Run(_requested, () =>
        {
            Assert.Equal((_displays.Prepared, false), Assert.Single(_displays.Applications));
            return confirmed;
        });

        Assert.Equal(confirmed, result);
        Assert.Equal(
            [(_displays.Prepared, false), (confirmed ? _displays.Prepared : _displays.Previous, confirmed)],
            _displays.Applications);
    }

    [Fact]
    public void FailedPreparationLeavesDisplaySettingsUntouched()
    {
        var failure = new InvalidOperationException("要求されたディスプレイが未接続");
        _displays.PreparationFailure = failure;

        var error = Assert.Throws<InvalidOperationException>(() => new DisplaySwitch(_displays).Run(_requested, ConfirmNever));

        Assert.Same(failure, error);
        Assert.Empty(_displays.Applications);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedApplicationRestoresAndSavesThePreviousLayout(bool afterConfirmation)
    {
        var failure = new InvalidOperationException("構成の適用に失敗");
        _displays.OnApply = (layout, persist) =>
        {
            if (layout == _displays.Prepared && persist == afterConfirmation)
            {
                throw failure;
            }
        };

        var error = Assert.Throws<InvalidOperationException>(() =>
            new DisplaySwitch(_displays).Run(_requested, afterConfirmation ? () => true : ConfirmNever));

        Assert.Same(failure, error.InnerException);
        Assert.Contains("直前の構成に戻しました", error.Message, StringComparison.Ordinal);
        Assert.Equal((_displays.Previous, afterConfirmation), _displays.Applications[_displays.Applications.Count - 1]);
    }

    [Fact]
    public void FailedRestoreReportsThatThePreviousLayoutCouldNotBeRestored()
    {
        var failure = new InvalidOperationException("直前のディスプレイが未接続");
        _displays.OnApply = (layout, _) =>
        {
            if (layout == _displays.Previous)
            {
                throw failure;
            }
        };

        var error = Assert.Throws<InvalidOperationException>(() => new DisplaySwitch(_displays).Run(_requested, () => false));

        Assert.Same(failure, error.InnerException);
        Assert.Contains("直前の構成を復元できませんでした", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CancelRestoresTemporaryMonitorSettingsBeforeRestoringPreviousEffects()
    {
        new DisplaySwitch(_displays).Run(_requested, () => false);

        Assert.Equal([_displays.Prepared, _displays.BeforeEffects, _displays.Previous], _displays.Effects);
        Assert.All(_displays.Applications, call => Assert.False(call.Persist));
    }

    [Fact]
    public void RestoresOriginalTopologyEvenWhenTemporaryMonitorSettingCannotBeUndone()
    {
        _displays.OnEffects = layout =>
        {
            if (layout == _displays.BeforeEffects)
            {
                throw new InvalidOperationException("出力が切断されました");
            }
        };

        var error = Assert.Throws<InvalidOperationException>(() => new DisplaySwitch(_displays).Run(_requested, () => false));

        Assert.Contains("復元できません", error.Message, StringComparison.Ordinal);
        Assert.Equal((_displays.Previous, false), _displays.Applications[1]);
        Assert.Same(_displays.Previous, _displays.Effects[2]);
    }

    private static bool ConfirmNever() => throw new InvalidOperationException("確認が呼ばれました。");

    private sealed class TestDisplays(DisplayLayout previous, DisplayLayout prepared) : IDisplays
    {
        internal DisplayLayout Previous { get; } = previous;
        internal DisplayLayout Prepared { get; } = prepared;
        internal Exception? PreparationFailure { get; set; }
        internal Action<DisplayLayout, bool>? OnApply { get; set; }
        internal List<(DisplayLayout Layout, bool Persist)> Applications { get; } = [];

        DisplayLayout IDisplays.Capture() => Previous;

        DisplayLayout IDisplays.Prepare(DisplayLayout layout)
        {
            if (PreparationFailure != null)
            {
                throw PreparationFailure;
            }

            Assert.True(layout.Matches(Prepared));
            return Prepared;
        }

        DisplayLayout IDisplays.Apply(DisplayLayout layout, bool persist)
        {
            Applications.Add((layout, persist));
            OnApply?.Invoke(layout, persist);
            return layout == Prepared && !persist ? BeforeEffects : layout;
        }

        internal DisplayLayout BeforeEffects { get; } = TestLayout.Single(1_280);
        internal List<DisplayLayout> Effects { get; } = [];
        internal Action<DisplayLayout>? OnEffects { get; set; }

        void IDisplays.SetEffects(DisplayLayout desired, DisplayLayout active)
        {
            Effects.Add(desired);
            OnEffects?.Invoke(desired);
        }
    }
}
