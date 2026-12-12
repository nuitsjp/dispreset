using System;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using Xunit;

namespace DisPreset.UnitTests;

public sealed class PresetStoreTests : IDisposable
{
    private const string Work = "仕事";
    private const int FullHd = 1_920;
    private const int QuadHd = 2_560;
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(), "DisPreset.UnitTests", Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
    private string FilePath => Path.Combine(_directory, "presets.json");

    [Fact]
    public void SavesAndReloadsCapturedDisplaySettings()
    {
        var store = new PresetStore(FilePath);
        store.Put(new Preset("  仕事  ", TestLayout.Single(FullHd)), previous: null);

        var saved = Assert.Single(Reload().Items);
        var display = Assert.Single(saved.Layout.Displays);
        Assert.Equal(Work, saved.Name);
        Assert.Equal(TestLayout.MonitorKey, display.Key);
        Assert.Equal(TestLayout.MonitorName, display.Name);
        Assert.True(display.Primary);
        Assert.Equal(FullHd, display.Width);
        Assert.Equal(1_080, display.Height);
        Assert.Equal(60u, display.Path.Frequency);
        Assert.Equal(1u, display.Path.Divisor);
        Assert.Equal(125, display.Scale);
        Assert.True(display.Hdr);
        Assert.Null(saved.ShortcutDigit);
        Assert.Null(saved.ShortcutLabel);
        Assert.DoesNotContain("\"ShortcutDigit\"", File.ReadAllText(FilePath), StringComparison.Ordinal);
    }

    [Fact]
    public void RenameReplacesOnlyTheNameOfTheSavedPreset()
    {
        var store = new PresetStore(FilePath);
        var saved = new Preset(Work, TestLayout.Single(FullHd)) { ShortcutDigit = 1 };
        store.Put(saved, previous: null);
        store.Put(new Preset("会議", saved.Layout) { ShortcutDigit = saved.ShortcutDigit }, saved);

        var renamed = Assert.Single(Reload().Items);
        Assert.Equal("会議", renamed.Name);
        Assert.True(saved.Layout.Matches(renamed.Layout));
        Assert.Equal(1, renamed.ShortcutDigit);
    }

    [Fact]
    public void OverwriteReplacesTheSavedLayoutUnderTheSameName()
    {
        var store = new PresetStore(FilePath);
        var saved = new Preset(Work, TestLayout.Single(FullHd)) { ShortcutDigit = 1 };
        store.Put(saved, previous: null);
        store.Put(new Preset(saved.Name, TestLayout.Single(QuadHd)) { ShortcutDigit = saved.ShortcutDigit }, saved);

        var replaced = Assert.Single(Reload().Items);
        Assert.Equal(Work, replaced.Name);
        Assert.Equal(QuadHd, Assert.Single(replaced.Layout.Displays).Width);
        Assert.Equal(1, replaced.ShortcutDigit);
    }

    [Theory]
    [InlineData("desk", "DESK", "同じ名前")]
    [InlineData("desk", " ", "名前を")]
    [InlineData("desk", "desk\nclient", "名前を")]
    public void InvalidNameLeavesSavedPresetsUntouched(string existing, string name, string message)
    {
        var store = new PresetStore(FilePath);
        var saved = new Preset(existing, TestLayout.Single(FullHd));
        store.Put(saved, previous: null);
        var before = File.ReadAllBytes(FilePath);

        var error = Assert.Throws<InvalidOperationException>(() =>
            store.Put(new Preset(name, TestLayout.Single(QuadHd)), previous: null));

        Assert.Contains(message, error.Message, StringComparison.Ordinal);
        Assert.Same(saved, Assert.Single(store.Items));
        Assert.Equal(before, File.ReadAllBytes(FilePath));
    }

    [Theory]
    [InlineData(0, "Ctrl + Alt + Shift + 0")]
    [InlineData(9, "Ctrl + Alt + Shift + 9")]
    public void SavesShortcutDigitWithoutSavingRegistrationStatus(int digit, string registeredLabel)
    {
        var store = new PresetStore(FilePath);
        var preset = new Preset(Work, TestLayout.Single(FullHd)) { ShortcutDigit = digit, ShortcutRegistered = true };
        store.Put(preset, previous: null);

        var reloaded = Assert.Single(Reload().Items);
        Assert.Equal(digit, reloaded.ShortcutDigit);
        Assert.Equal(registeredLabel, preset.ShortcutLabel);
        Assert.Equal(registeredLabel, preset.ShortcutListLabel);
        Assert.Equal($"数字 {digit} は使用不可", reloaded.ShortcutListLabel);
        Assert.Equal(registeredLabel + "（使用不可）", reloaded.ShortcutLabel);
        Assert.DoesNotContain("\"ShortcutRegistered\"", File.ReadAllText(FilePath), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10)]
    [InlineData(3)]
    public void RejectsOutOfRangeAndDuplicateShortcutsWithoutSaving(int digit)
    {
        var store = new PresetStore(FilePath);
        var saved = new Preset(Work, TestLayout.Single(FullHd)) { ShortcutDigit = 3 };
        store.Put(saved, previous: null);
        var before = File.ReadAllBytes(FilePath);
        var invalid = new Preset("会議", TestLayout.Single(QuadHd)) { ShortcutDigit = digit };

        Assert.Throws<InvalidOperationException>(() => store.Put(invalid, previous: null));

        Assert.Same(saved, Assert.Single(store.Items));
        Assert.Equal(before, File.ReadAllBytes(FilePath));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("10")]
    [InlineData("3")]
    public void RejectsOutOfRangeAndDuplicateShortcutsWhenLoading(string replaceDigit)
    {
        var store = new PresetStore(FilePath);
        store.Put(new Preset(Work, TestLayout.Single(FullHd)) { ShortcutDigit = 3 }, previous: null);
        store.Put(new Preset("会議", TestLayout.Single(QuadHd)) { ShortcutDigit = 6 }, previous: null);
        var before = store.Items;
        var invalid = File.ReadAllText(FilePath).Replace("\"ShortcutDigit\":6", "\"ShortcutDigit\":" + replaceDigit);
        File.WriteAllText(FilePath, invalid);

        Assert.Throws<InvalidDataException>(store.Load);

        Assert.Same(before, store.Items);
        Assert.Equal(invalid, File.ReadAllText(FilePath));
    }

    [Fact]
    public void DeletingOnePresetKeepsTheOthersInTheFile()
    {
        var store = new PresetStore(FilePath);
        var removed = new Preset(Work, TestLayout.Single(FullHd));
        var remaining = new Preset("会議", TestLayout.Single(QuadHd));
        store.Put(removed, previous: null);
        store.Put(remaining, previous: null);

        store.Remove(removed);

        Assert.Equal(remaining.Name, Assert.Single(Reload().Items).Name);
    }

    [Fact]
    public void MalformedFileFailsWithoutReplacingTheLoadedPresetsOrTheFile()
    {
        var store = new PresetStore(FilePath);
        var saved = new Preset(Work, TestLayout.Single(FullHd));
        store.Put(saved, previous: null);
        const string malformed = "[{";
        File.WriteAllText(FilePath, malformed);

        Assert.Throws<SerializationException>(store.Load);

        Assert.Same(saved, Assert.Single(store.Items));
        Assert.Equal(malformed, File.ReadAllText(FilePath));
    }

    private PresetStore Reload()
    {
        var reader = new PresetStore(FilePath);
        reader.Load();
        return reader;
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
