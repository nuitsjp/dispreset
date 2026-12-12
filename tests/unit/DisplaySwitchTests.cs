using System;
using System.Collections.Generic;
using Xunit;

namespace DisPreset.UnitTests;

public sealed class DisplaySwitchTests
{
    private readonly DisplayLayout _requested = TestLayout.Single(2_560);
    private readonly TestDisplays _displays = new(TestLayout.Single(1_920), TestLayout.Single(2_560));

    [Fact]
    public void AppliesTemporarilyAndPersistsAfterSettingEffects()
    {
        _displays.OnApply = (_, persist) =>
        {
            if (persist)
            {
                Assert.Same(_displays.Prepared, Assert.Single(_displays.Effects));
            }
        };

        new DisplaySwitch(_displays).Run(_requested);

        Assert.Equal([(_displays.Prepared, false), (_displays.Prepared, true)], _displays.Applications);
        Assert.Equal([_displays.Prepared, _displays.Prepared], _displays.Effects);
    }

    [Fact]
    public void FailedPreparationLeavesDisplaySettingsUntouched()
    {
        var failure = new InvalidOperationException("要求されたディスプレイが未接続");
        _displays.PreparationFailure = failure;

        var error = Assert.Throws<InvalidOperationException>(() => new DisplaySwitch(_displays).Run(_requested));

        Assert.Same(failure, error);
        Assert.Empty(_displays.Applications);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedApplicationRestoresThePreviousLayoutAndPersistsItIfCommitStarted(bool committing)
    {
        var failure = new InvalidOperationException("構成の適用に失敗");
        _displays.OnApply = (layout, persist) =>
        {
            if (layout == _displays.Prepared && persist == committing)
            {
                throw failure;
            }
        };

        var error = Assert.Throws<InvalidOperationException>(() => new DisplaySwitch(_displays).Run(_requested));

        Assert.Same(failure, error.InnerException);
        Assert.Contains("直前の構成に戻しました", error.Message, StringComparison.Ordinal);
        Assert.Equal((_displays.Previous, committing), _displays.Applications[_displays.Applications.Count - 1]);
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

            throw new InvalidOperationException("構成の適用に失敗");
        };

        var error = Assert.Throws<InvalidOperationException>(() => new DisplaySwitch(_displays).Run(_requested));

        Assert.Same(failure, error.InnerException);
        Assert.Contains("直前の構成を復元できませんでした", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FailedEffectsRestoreTemporaryMonitorSettingsBeforeRestoringPreviousEffects()
    {
        var failure = new InvalidOperationException("HDR を適用できませんでした");
        _displays.OnEffects = layout =>
        {
            if (layout == _displays.Prepared)
            {
                throw failure;
            }
        };

        var error = Assert.Throws<InvalidOperationException>(() => new DisplaySwitch(_displays).Run(_requested));

        Assert.Same(failure, error.InnerException);
        Assert.Equal([_displays.Prepared, _displays.BeforeEffects, _displays.Previous], _displays.Effects);
        Assert.Equal([(_displays.Prepared, false), (_displays.Previous, false)], _displays.Applications);
    }

    [Fact]
    public void RestoresOriginalTopologyEvenWhenTemporaryMonitorSettingCannotBeUndone()
    {
        _displays.OnEffects = layout =>
        {
            if (layout != _displays.Previous)
            {
                throw new InvalidOperationException("出力が切断されました");
            }
        };

        var error = Assert.Throws<InvalidOperationException>(() => new DisplaySwitch(_displays).Run(_requested));

        Assert.Contains("復元できません", error.Message, StringComparison.Ordinal);
        Assert.Equal((_displays.Previous, false), _displays.Applications[1]);
        Assert.Same(_displays.Previous, _displays.Effects[2]);
    }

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
