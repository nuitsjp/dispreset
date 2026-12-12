using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

namespace DisPreset.Windows;

internal static class DisplayEffects
{
    // Windows の設定アプリがディスプレイごとの拡大率に使う非公開の要求。
    private const int GetDpiScale = -3;
    private const int SetDpiScale = -4;
    private static readonly int[] _scalePercentages = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };

    private const int GetAdvancedColorInfo2 = 15;
    private const int SetHdrState = 16;
    private const uint AdvancedColorLimitedByPolicy = 1u << 3;
    private const uint HdrSupported = 1u << 4;
    private const uint HdrUserEnabled = 1u << 5;

    internal static int? ReadScale(long adapter, uint sourceId)
    {
        if (!UsesPerDisplayScaling())
        {
            return null;
        }

        return GetScaleInfo(adapter, sourceId, out var info) == 0 && HasValidScaleRange(info)
            ? _scalePercentages[info.Current - info.Minimum]
            : null;
    }

    internal static void SetScale(long adapter, uint sourceId, int percent)
    {
        if (!UsesPerDisplayScaling())
        {
            throw new InvalidOperationException("Windows がディスプレイごとの拡大率を使用していることを確認できません。カスタム拡大率が有効な場合は変更できません。");
        }

        var result = GetScaleInfo(adapter, sourceId, out var info);
        CheckResult(result, "ディスプレイの拡大率を取得できません");
        if (!HasValidScaleRange(info))
        {
            throw new InvalidOperationException("Windows が返した拡大率の範囲を確認できません。");
        }

        var index = Array.IndexOf(_scalePercentages, percent);
        if (index < 0 || index > info.Maximum - info.Minimum)
        {
            throw new InvalidOperationException($"このディスプレイでは拡大率 {percent}% を選択できません。");
        }

        var relativeScale = index + info.Minimum;
        if (relativeScale == info.Current)
        {
            return;
        }

        var request = new ScaleSetting
        {
            Header = new DeviceInfoHeader(SetDpiScale, Marshal.SizeOf<ScaleSetting>(), adapter, sourceId),
            RelativeScale = relativeScale
        };
        CheckResult(WriteScale(ref request), $"ディスプレイの拡大率を {percent}% に変更できません");
        if (ReadScale(adapter, sourceId) != percent)
        {
            throw new InvalidOperationException($"ディスプレイの拡大率を {percent}% に変更したことを確認できません。");
        }
    }

    internal static bool? ReadHdr(long adapter, uint targetId)
    {
        return GetColorInfo(adapter, targetId, out var info) == 0 && (info.Flags & HdrSupported) != 0
            ? (info.Flags & HdrUserEnabled) != 0
            : null;
    }

    internal static void SetHdr(long adapter, uint targetId, bool enabled)
    {
        var result = GetColorInfo(adapter, targetId, out var info);
        CheckResult(result, "HDR 設定を取得できません。Windows 11 24H2 以降の対応環境が必要です");
        if ((info.Flags & HdrSupported) == 0)
        {
            throw new InvalidOperationException("このディスプレイは現在の構成で HDR に対応していません。");
        }

        if (((info.Flags & HdrUserEnabled) != 0) == enabled)
        {
            return;
        }

        if ((info.Flags & AdvancedColorLimitedByPolicy) != 0)
        {
            throw new InvalidOperationException("Windows のポリシーにより、このディスプレイの HDR 設定を変更できません。");
        }

        var request = new HdrSetting
        {
            Header = new DeviceInfoHeader(SetHdrState, Marshal.SizeOf<HdrSetting>(), adapter, targetId),
            EnableHdr = enabled ? 1u : 0u
        };
        var state = enabled ? "オン" : "オフ";
        CheckResult(WriteHdr(ref request), $"HDR を{state}に変更できません");
        if (ReadHdr(adapter, targetId) != enabled)
        {
            throw new InvalidOperationException($"HDR を{state}に変更したことを確認できません。");
        }
    }

    private static bool UsesPerDisplayScaling()
    {
        try
        {
            using var desktop = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
            if (desktop == null)
            {
                return false;
            }

            // Win8DpiScaling が 0 または未設定なら、ディスプレイごとの拡大率を使う。
            return desktop.GetValue("Win8DpiScaling") is null or 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            return false;
        }
    }

    private static int GetScaleInfo(long adapter, uint sourceId, out ScaleInfo info)
    {
        info = new ScaleInfo
        {
            Header = new DeviceInfoHeader(GetDpiScale, Marshal.SizeOf<ScaleInfo>(), adapter, sourceId)
        };
        return ReadScaleInfo(ref info);
    }

    private static bool HasValidScaleRange(ScaleInfo info)
    {
        // 相対値の基準は推奨倍率（0）で、最小倍率は 100% に対応する。
        if (info.Minimum > 0 || info.Minimum <= -_scalePercentages.Length)
        {
            return false;
        }

        return info.Maximum >= 0 && info.Maximum < _scalePercentages.Length + info.Minimum
            && info.Current >= info.Minimum && info.Current <= info.Maximum;
    }

    private static int GetColorInfo(long adapter, uint targetId, out ColorInfo info)
    {
        info = new ColorInfo
        {
            Header = new DeviceInfoHeader(GetAdvancedColorInfo2, Marshal.SizeOf<ColorInfo>(), adapter, targetId)
        };
        return ReadColorInfo(ref info);
    }

    private static void CheckResult(int result, string message)
    {
        if (result != 0)
        {
            throw new InvalidOperationException($"{message} (Windows エラー {result})。");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct DeviceInfoHeader
    {
        private const int LuidPartBitCount = 32;
        private readonly int _type;
        private readonly int _size;
        private readonly uint _adapterLow;
        private readonly int _adapterHigh;
        private readonly uint _id;

        internal DeviceInfoHeader(int type, int size, long adapter, uint id)
        {
            _type = type;
            _size = size;
            // LUID は 32 ビットのフィールド 2 つで構成され、4 バイト境界に配置される。
            _adapterLow = unchecked((uint)adapter);
            _adapterHigh = (int)(adapter >> LuidPartBitCount);
            _id = id;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ScaleInfo
    {
        internal DeviceInfoHeader Header;
        internal int Minimum;
        internal int Current;
        internal int Maximum;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ScaleSetting
    {
        internal DeviceInfoHeader Header;
        internal int RelativeScale;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ColorInfo
    {
        internal DeviceInfoHeader Header;
        internal uint Flags;
        internal int ColorEncoding;
        internal uint BitsPerColorChannel;
        internal int ActiveColorMode;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HdrSetting
    {
        internal DeviceInfoHeader Header;
        internal uint EnableHdr;
    }

    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo", ExactSpelling = true)]
    private static extern int ReadScaleInfo(ref ScaleInfo request);

    [DllImport("user32.dll", EntryPoint = "DisplayConfigSetDeviceInfo", ExactSpelling = true)]
    private static extern int WriteScale(ref ScaleSetting request);

    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo", ExactSpelling = true)]
    private static extern int ReadColorInfo(ref ColorInfo request);

    [DllImport("user32.dll", EntryPoint = "DisplayConfigSetDeviceInfo", ExactSpelling = true)]
    private static extern int WriteHdr(ref HdrSetting request);
}
