using System;
using DisPreset.Windows;
using Microsoft.Win32;
using Xunit;

namespace DisPreset.UnitTests;

public sealed class SignInStartupTests : IDisposable
{
    private const string ValueName = "DisPreset";
    private const string Executable = @"C:\Program Files\DisPreset\DisPreset.exe";
    private readonly string _keyPath = $@"Software\DisPreset.UnitTests.SignInStartup.{Guid.NewGuid():N}";

    [Fact]
    public void RegistersQuotedExecutableForTrayAndRemovesOnlyItsValue()
    {
        var startup = new SignInStartup(_keyPath, Executable);
        Assert.False(startup.Enabled);
        startup.Enabled = false;
        using (var missingKey = Registry.CurrentUser.OpenSubKey(_keyPath))
        {
            Assert.Null(missingKey);
        }

        using var key = Registry.CurrentUser.CreateSubKey(_keyPath);
        key.SetValue("OtherApp", "other.exe");

        startup.Enabled = true;
        Assert.True(new SignInStartup(_keyPath, Executable).Enabled);
        Assert.Equal($"\"{Executable}\" --tray", key.GetValue(ValueName));
        Assert.Equal(RegistryValueKind.String, key.GetValueKind(ValueName));

        startup.Enabled = false;
        Assert.Null(key.GetValue(ValueName));
        Assert.Equal("other.exe", key.GetValue("OtherApp"));
    }

    [Fact]
    public void ExistingCommandForAnotherExecutableIsPreserved()
    {
        const string existing = "\"D:\\Other directory\\DisPreset.exe\" --tray";
        using var key = Registry.CurrentUser.CreateSubKey(_keyPath);
        key.SetValue(ValueName, existing);
        var startup = new SignInStartup(_keyPath, Executable);

        Assert.False(startup.Enabled);
        Assert.Throws<InvalidOperationException>(() => startup.Enabled = true);
        startup.Enabled = false;

        Assert.Equal(existing, key.GetValue(ValueName));
    }

    [Fact]
    public void CommandExceedingTheWindowsRunKeyLimitIsNotRegistered()
    {
        var startup = new SignInStartup(_keyPath, $@"C:\{new string('a', 250)}\DisPreset.exe");

        Assert.Throws<InvalidOperationException>(() => startup.Enabled = true);
        using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
        Assert.Null(key);
    }

    public void Dispose() => Registry.CurrentUser.DeleteSubKey(_keyPath, throwOnMissingSubKey: false);
}
