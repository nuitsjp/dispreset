using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DisPreset.Windows;

internal interface ISignInStartup
{
    bool Enabled { get; set; }
}

internal sealed class SignInStartup : ISignInStartup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DisPreset";
    private const int MaximumCommandLength = 260;
    private readonly string _keyPath;
    private readonly string _command;

    internal SignInStartup() : this(RunKey, Application.ExecutablePath)
    {
    }

    internal SignInStartup(string keyPath, string executablePath)
    {
        _keyPath = keyPath;
        _command = $"\"{executablePath}\" --tray";
    }

    public bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
            return IsOwnCommand(ReadCommand(key));
        }

        set
        {
            if (value && _command.Length > MaximumCommandLength)
            {
                throw new InvalidOperationException("DisPreset のパスが長すぎるため、自動起動を登録できません。");
            }

            using var key = value ? Registry.CurrentUser.CreateSubKey(_keyPath) : Registry.CurrentUser.OpenSubKey(_keyPath, writable: true);
            var command = ReadCommand(key);
            if (value)
            {
                if (command != null && !IsOwnCommand(command))
                {
                    throw new InvalidOperationException("DisPreset と同じ名前の自動起動設定が既に登録されています。");
                }

                key.SetValue(ValueName, _command, RegistryValueKind.String);
                return;
            }

            if (IsOwnCommand(command))
            {
                key?.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
    }

    private static object? ReadCommand(RegistryKey? key) => key?.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);

    private bool IsOwnCommand(object? value) => value is string command && string.Equals(command, _command, StringComparison.OrdinalIgnoreCase);
}
