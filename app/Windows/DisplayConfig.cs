using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;

namespace DisPreset.Windows;

// wingdi.h の LUID は 32 ビット境界。仮想モード対応パスではインデックスが上下 16 ビットに分かれる。
[DataContract, StructLayout(LayoutKind.Sequential, Pack = 4)]
internal struct DisplayPath
{
    [DataMember] internal long SourceAdapter;
    [DataMember] internal uint SourceId;
    [DataMember] internal uint SourceIndex;
    [DataMember] internal uint SourceStatus;
    [DataMember] internal long TargetAdapter;
    [DataMember] internal uint TargetId;
    [DataMember] internal uint TargetIndex;
    [DataMember] internal uint Output;
    [DataMember] internal uint Rotation;
    [DataMember] internal uint Scaling;
    [DataMember] internal uint Frequency;
    [DataMember] internal uint Divisor;
    [DataMember] internal uint ScanLine;
    [DataMember] internal int Available;
    [DataMember] internal uint TargetStatus;
    [DataMember] internal uint Flags;

    private const uint SupportsVirtualMode = 8;
    private const uint BoostRefreshRate = 0x10;
    private const int IndexBits = 16;
    private readonly bool IsVirtual => (Flags & SupportsVirtualMode) != 0;
    internal readonly bool DynamicRefresh => (Flags & BoostRefreshRate) != 0;
    internal readonly int SourceMode => (int)(IsVirtual ? SourceIndex >> IndexBits : SourceIndex);
    internal readonly int TargetMode => (int)(IsVirtual ? TargetIndex >> IndexBits : TargetIndex);
    internal readonly int DesktopMode => IsVirtual && (ushort)TargetIndex != ushort.MaxValue ? (ushort)TargetIndex : -1;

    internal void Reindex(int source, int target, int desktop)
    {
        if (IsVirtual)
        {
            // SourceIndex の下位ビットは複製グループ。デスクトップ画像なしは 0xffff。
            SourceIndex = ((uint)source << IndexBits) | (ushort)SourceIndex;
            TargetIndex = ((uint)target << IndexBits) | (desktop < 0 ? ushort.MaxValue : (uint)desktop);
        }
        else
        {
            SourceIndex = (uint)source;
            TargetIndex = (uint)target;
        }
    }
}

// DISPLAYCONFIG_MODE_INFO の共用体は信号タイミングと仮想デスクトップ領域も含めて保存する。
[DataContract, StructLayout(LayoutKind.Explicit, Size = 64)]
internal struct DisplayMode
{
    [DataMember, FieldOffset(0)] internal uint Kind;
    [DataMember, FieldOffset(4)] internal uint Id;
    [DataMember, FieldOffset(8)] internal long Adapter;
    [DataMember, FieldOffset(16)] internal int Width;
    [DataMember, FieldOffset(20)] internal int Height;
    [DataMember, FieldOffset(24)] internal uint PixelFormat;
    [DataMember, FieldOffset(28)] internal int X;
    [DataMember, FieldOffset(32)] internal int Y;
    // ターゲットモードの vSyncFreq 分子はソースモードの Y と同じ位置。
    [FieldOffset(32)] internal uint VerticalNumerator;
    [DataMember, FieldOffset(36)] internal uint VerticalDenominator;
    [DataMember, FieldOffset(40)] internal long ActiveSize;
    [DataMember, FieldOffset(48)] internal long TotalSize;
    [DataMember, FieldOffset(56)] internal long SignalFlags;
}

internal static class DisplayConfig
{
    private const uint VirtualModes = 0x10 | 0x40;
    private const uint ActivePaths = 2;
    private const uint AllPaths = 1;
    private const uint SuppliedConfiguration = 0x20 | 0x8000 | 0x20000;
    private const int InsufficientBuffer = 122;

    internal const uint Validate = 0x40;
    internal const uint Apply = 0x80;
    internal const uint Save = 0x200;

    internal static (DisplayPath[] Paths, DisplayMode[] Modes) Query(bool includeInactive)
    {
        var flags = VirtualModes | (includeInactive ? AllPaths : ActivePaths);
        int result;
        do
        {
            Check(GetDisplayConfigBufferSizes(flags, out var pathCount, out var modeCount), "画面構成の照会");
            var paths = new DisplayPath[pathCount];
            var modes = new DisplayMode[modeCount];
            result = QueryDisplayConfig(flags, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
            if (result == 0)
            {
                Array.Resize(ref paths, pathCount);
                Array.Resize(ref modes, modeCount);
                return (paths, modes);
            }
        }
        while (result == InsufficientBuffer); // サイズ照会後に画面構成が変わった。

        throw Failure(result, "画面構成の取得");
    }

    internal static (string Key, string Name) Identify(DisplayPath path)
    {
        var target = new TargetName
        {
            Type = 2,
            Size = Marshal.SizeOf<TargetName>(),
            Adapter = path.TargetAdapter,
            Id = path.TargetId
        };
        Check(DisplayConfigGetDeviceInfo(ref target), "ディスプレイ名の取得");
        if (string.IsNullOrWhiteSpace(target.DevicePath))
        {
            throw new InvalidOperationException("ディスプレイを一意に識別できません。接続を確認してください。");
        }

        return (target.DevicePath, target.Name);
    }

    internal static int? ReadNumber(DisplayPath path)
    {
        var source = new SourceName
        {
            Type = 1,
            Size = Marshal.SizeOf<SourceName>(),
            Adapter = path.SourceAdapter,
            Id = path.SourceId
        };
        return DisplayConfigGetDeviceInfo(ref source) == 0 ? ParseNumber(source.Name) : null;
    }

    internal static int? ParseNumber(string name)
    {
        const string prefix = @"\\.\DISPLAY";
        return name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(name.Substring(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var number) &&
            number > 0 ? number : null;
    }

    internal static void Set(DisplayPath[] paths, DisplayMode[] modes, uint operation)
    {
        var result = SetDisplayConfig(paths.Length, paths, modes.Length, modes, SuppliedConfiguration | operation);
        Check(result, operation == Validate ? "画面構成の事前検証" : "画面構成の適用");
    }

    private static void Check(int code, string action)
    {
        if (code != 0)
        {
            throw Failure(code, action);
        }
    }

    private static InvalidOperationException Failure(int code, string action) =>
        new($"{action}に失敗しました。{new Win32Exception(code).Message} (Windows エラー {code})");

    [StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
    private struct SourceName
    {
        internal int Type;
        internal int Size;
        internal long Adapter;
        internal uint Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string Name;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
    private struct TargetName
    {
        internal int Type;
        internal int Size;
        internal long Adapter;
        internal uint Id;
        internal uint Flags;
        internal uint Output;
        internal ushort Manufacturer;
        internal ushort Product;
        internal uint Connector;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] internal string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string DevicePath;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetDisplayConfigBufferSizes(uint flags, out int paths, out int modes);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int QueryDisplayConfig(uint flags, ref int count, [Out] DisplayPath[] paths,
        ref int modeCount, [Out] DisplayMode[] modes, IntPtr topology);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int DisplayConfigGetDeviceInfo(ref TargetName target);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int DisplayConfigGetDeviceInfo(ref SourceName source);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int SetDisplayConfig(int count, [In] DisplayPath[] paths,
        int modeCount, [In] DisplayMode[] modes, uint flags);
}
