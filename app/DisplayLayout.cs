using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using DisPreset.Windows;

namespace DisPreset;

[DataContract]
public sealed class DisplayInfo
{
    [DataMember(IsRequired = true)] internal string Key { get; init; } = "";
    [DataMember(IsRequired = true)] public string Name { get; init; } = "";
    [DataMember(IsRequired = true)] internal DisplayPath Path { get; init; }
    [DataMember] internal int? Scale { get; init; }
    [DataMember] internal bool? Hdr { get; init; }

    internal DisplayMode Source { get; set; }
    internal DisplayMode Target { get; set; }
    internal int? Number { get; set; }
    public string NumberLabel => Number?.ToString(CultureInfo.CurrentCulture) ?? "—";
    internal int X => Source.X;
    internal int Y => Source.Y;
    internal int Width => Source.Width;
    internal int Height => Source.Height;
    public bool Primary => X == 0 && Y == 0;
    private double Hertz => (double)Path.Frequency / Path.Divisor;

    public string Details
    {
        get
        {
            var rate = Hertz.ToString("0.###", CultureInfo.CurrentCulture) + (Path.DynamicRefresh ? " Hz (動的)" : " Hz");
            var scale = Scale.HasValue ? $"{Scale}%" : "倍率 —";
            var hdr = Hdr switch { true => "HDR オン", false => "HDR オフ", null => "HDR —" };
            var orientation = Path.Rotation switch { 2 => "縦", 3 => "横反転", 4 => "縦反転", _ => "横" };
            return $"{Width} × {Height}  ·  {orientation}  ·  {rate}  ·  {scale}  ·  {hdr}";
        }
    }

    internal bool Matches(DisplayInfo other)
    {
        const double toleranceHz = 0.001;
        var sameRate = Path.DynamicRefresh == other.Path.DynamicRefresh
            && Math.Abs(Hertz - other.Hertz) < toleranceHz
            && (ulong)Target.VerticalNumerator * other.Target.VerticalDenominator ==
               (ulong)other.Target.VerticalNumerator * Target.VerticalDenominator;
        return (X, Y, Width, Height) == (other.X, other.Y, other.Width, other.Height)
            && Path.Rotation == other.Path.Rotation && sameRate;
    }

    internal bool MatchesEffects(DisplayInfo other) =>
        (!Scale.HasValue || Scale == other.Scale) && (!Hdr.HasValue || Hdr == other.Hdr);
}

[DataContract]
public sealed class DisplayLayout
{
    [DataMember(IsRequired = true)] internal DisplayInfo[] Displays { get; private set; }
    [DataMember(IsRequired = true)] internal DisplayMode[] Modes { get; private set; }

    internal DisplayLayout(DisplayInfo[] displays, DisplayMode[] modes)
    {
        Displays = displays;
        Modes = modes;
        Initialize();
    }

    public string Summary
    {
        get
        {
            var desktops = Displays.Select(d => (d.X, d.Y)).Distinct().Count();
            var type = desktops switch
            {
                1 => "複製",
                _ when desktops == Displays.Length => "拡張",
                _ => "拡張・複製"
            };
            return Displays.Length == 1 ? "1 台  ·  単独" : $"{Displays.Length} 台  ·  {type}";
        }
    }

    [OnDeserialized]
    private void OnLoad(StreamingContext context) => Initialize();

    private void Initialize()
    {
        if (Displays == null || Displays.Length == 0 || Modes == null)
        {
            throw new InvalidDataException("画面構成のデータがありません。");
        }

        foreach (var display in Displays)
        {
            InitializeDisplay(display);
        }

        if (!Array.Exists(Displays, d => d.Primary) ||
            Displays.Select(d => d.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Displays.Length)
        {
            throw new InvalidDataException("メイン画面またはディスプレイの組み合わせが不正です。");
        }
    }

    private void InitializeDisplay(DisplayInfo display)
    {
        const uint source = 1;
        const uint target = 2;
        const uint desktop = 3;
        if (display == null || string.IsNullOrWhiteSpace(display.Key) || string.IsNullOrWhiteSpace(display.Name))
        {
            throw new InvalidDataException("ディスプレイの識別情報がありません。");
        }

        var path = display.Path;
        display.Source = Mode(path.SourceMode, source, path.SourceAdapter, path.SourceId);
        display.Target = Mode(path.TargetMode, target, path.TargetAdapter, path.TargetId);
        if (path.DesktopMode >= 0)
        {
            Mode(path.DesktopMode, desktop, path.TargetAdapter, path.TargetId);
        }

        if ((path.Flags & 1) == 0 || display.Width <= 0 || display.Height <= 0 || path.Divisor == 0)
        {
            throw new InvalidDataException("ディスプレイの表示モードが不正です。");
        }
    }

    private DisplayMode Mode(int index, uint kind, long adapter, uint id)
    {
        if ((uint)index >= Modes.Length || Modes[index].Kind != kind || Modes[index].Adapter != adapter || Modes[index].Id != id)
        {
            throw new InvalidDataException("ディスプレイと表示モードの対応が不正です。");
        }

        return Modes[index];
    }

    internal DisplayInfo? Find(string key) => Array.Find(Displays, d => string.Equals(d.Key, key, StringComparison.OrdinalIgnoreCase));

    internal DisplayInfo[] PreviewDisplays(DisplayLayout? current)
    {
        // Windows の経路順は適用時の優先順位。表示用の並び替えでは変更しない。
        foreach (var display in Displays)
        {
            display.Number = current?.Find(display.Key)?.Number;
        }

        return Displays.OrderBy(d => d.Number ?? int.MaxValue).ToArray();
    }

    internal bool Matches(DisplayLayout current) =>
        Displays.Length == current.Displays.Length && Array.TrueForAll(Displays, d => current.Find(d.Key) is { } actual && d.Matches(actual));
}
