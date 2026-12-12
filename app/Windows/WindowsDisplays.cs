using System;
using System.Collections.Generic;
using System.Linq;

namespace DisPreset.Windows;

internal sealed class WindowsDisplays : IDisplays
{
    public DisplayLayout Capture()
    {
        var (paths, modes) = DisplayConfig.Query(includeInactive: false);
        return new DisplayLayout(Array.ConvertAll(paths, ReadDisplay), modes);
    }

    private static DisplayInfo ReadDisplay(DisplayPath path)
    {
        var (key, name) = DisplayConfig.Identify(path);
        return new DisplayInfo
        {
            Key = key,
            Number = DisplayConfig.ReadNumber(path),
            Name = string.IsNullOrWhiteSpace(name) ? "ディスプレイ" : name,
            Path = path,
            Scale = DisplayEffects.ReadScale(path.SourceAdapter, path.SourceId),
            Hdr = DisplayEffects.ReadHdr(path.TargetAdapter, path.TargetId)
        };
    }

    public DisplayLayout Prepare(DisplayLayout layout)
    {
        var resolved = Resolve(layout, AvailablePaths());
        SetLayout(resolved, DisplayConfig.Validate);
        return resolved;
    }

    private static Dictionary<string, DisplayPath[]> AvailablePaths()
    {
        var (paths, _) = DisplayConfig.Query(includeInactive: true);
        return paths.Where(p => p.Available != 0)
            .GroupBy(p => (p.TargetAdapter, p.TargetId))
            .ToDictionary(g => DisplayConfig.Identify(g.First()).Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
    }

    internal static string[] ConnectedKeys() => AvailablePaths().Keys.ToArray();

    // 再起動で変わるアダプター ID を、接続中のモニターのデバイスパスを基に引き直す。
    internal static DisplayLayout Resolve(DisplayLayout layout, IReadOnlyDictionary<string, DisplayPath[]> available)
    {
        var retained = Array.FindAll(layout.Displays, d => available.ContainsKey(d.Key));
        if (retained.Length == 0)
        {
            throw new InvalidOperationException("このプリセットのディスプレイが1台も接続されていません。");
        }

        // 複製で共有するモードは1回だけ残し、配列の順番は変えない。
        var used = retained.SelectMany(d => new[] { d.Path.SourceMode, d.Path.TargetMode, d.Path.DesktopMode })
            .Where(i => i >= 0).Distinct().OrderBy(i => i).ToArray();
        var modes = Array.ConvertAll(used, i => layout.Modes[i]);
        var displays = new List<DisplayInfo>();
        foreach (var display in retained)
        {
            var path = display.Path;
            path.Reindex(Array.IndexOf(used, path.SourceMode), Array.IndexOf(used, path.TargetMode),
                Array.IndexOf(used, path.DesktopMode));
            var candidates = available[display.Key];
            var index = Array.FindIndex(candidates, p => p.SourceId == path.SourceId);
            if (index < 0)
            {
                throw new InvalidOperationException($"「{display.Name}」への保存時の出力経路が見つかりません。");
            }

            var current = candidates[index];
            path.SourceAdapter = current.SourceAdapter;
            path.TargetAdapter = current.TargetAdapter;
            path.TargetId = current.TargetId;
            modes[path.SourceMode].Adapter = current.SourceAdapter;
            modes[path.TargetMode].Adapter = current.TargetAdapter;
            modes[path.TargetMode].Id = current.TargetId;
            if (path.DesktopMode >= 0)
            {
                modes[path.DesktopMode].Adapter = current.TargetAdapter;
                modes[path.DesktopMode].Id = current.TargetId;
            }

            displays.Add(new DisplayInfo
            {
                Path = path,
                Key = display.Key,
                Name = display.Name,
                Scale = display.Scale,
                Hdr = display.Hdr
            });
        }

        if (retained.Length < layout.Displays.Length)
        {
            LayoutPlacement.CloseGaps(modes, displays);
        }

        return new DisplayLayout(displays.ToArray(), modes);
    }

    private static void SetLayout(DisplayLayout layout, uint operation) =>
        DisplayConfig.Set(Array.ConvertAll(layout.Displays, d => d.Path), layout.Modes, operation);

    public DisplayLayout Apply(DisplayLayout layout, bool persist)
    {
        SetLayout(layout, persist ? DisplayConfig.Apply | DisplayConfig.Save : DisplayConfig.Apply);
        var active = Capture();
        if (!layout.Matches(active))
        {
            throw new InvalidOperationException("Windows が指定の画面構成を再現できませんでした。");
        }

        return active;
    }

    public void SetEffects(DisplayLayout desired, DisplayLayout active)
    {
        var changed = false;
        foreach (var display in desired.Displays)
        {
            var actual = active.Find(display.Key) ??
                throw new InvalidOperationException($"「{display.Name}」が切断されました。");
            var path = actual.Path;
            if (display.Hdr is bool hdr && actual.Hdr != hdr)
            {
                DisplayEffects.SetHdr(path.TargetAdapter, path.TargetId, hdr);
                changed = true;
            }

            if (display.Scale is int scale && actual.Scale != scale)
            {
                DisplayEffects.SetScale(path.SourceAdapter, path.SourceId, scale);
                changed = true;
            }
        }

        if (changed)
        {
            VerifyEffects(desired);
        }
    }

    private void VerifyEffects(DisplayLayout desired)
    {
        var current = Capture();
        if (!desired.Matches(current) ||
            !Array.TrueForAll(desired.Displays, d => d.MatchesEffects(current.Find(d.Key)!)))
        {
            throw new InvalidOperationException("拡大率・HDR の変更後の画面構成が指定と一致しません。");
        }
    }
}
