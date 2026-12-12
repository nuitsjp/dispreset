using System;
using System.Collections.Generic;

namespace DisPreset;

internal sealed class AutoRestore
{
    private readonly HashSet<string> _connected = new(StringComparer.OrdinalIgnoreCase);
    private DisplayLayout? _lastActive;
    private bool _pending;

    internal Preset? Tracked { get; private set; }

    internal void Track(Preset preset, DisplayLayout active, string[] connected)
    {
        Tracked = preset;
        _lastActive = active;
        _pending = false;
        _connected.Clear();
        _connected.UnionWith(connected);
    }

    internal void Forget()
    {
        Tracked = null;
        _lastActive = null;
        _pending = false;
        _connected.Clear();
    }

    internal void Forget(Preset preset)
    {
        if (ReferenceEquals(preset, Tracked))
        {
            Forget();
        }
    }

    internal void Rename(Preset previous, Preset updated)
    {
        if (ReferenceEquals(previous, Tracked))
        {
            Tracked = updated;
        }
    }

    internal Preset? Check(DisplayLayout? active, string[] connected, bool monitorChanged)
    {
        if (Tracked is not { } preset)
        {
            return null;
        }

        if (_lastActive == null || !_connected.SetEquals(connected))
        {
            return ConnectionChanged(preset, active, connected);
        }

        if (!monitorChanged && active != null && !SameLayout(_lastActive, active))
        {
            Forget();
        }

        return null;
    }

    private Preset? ConnectionChanged(Preset preset, DisplayLayout? active, string[] connected)
    {
        var current = new HashSet<string>(connected, StringComparer.OrdinalIgnoreCase);
        var targets = preset.Layout.Displays;
        _pending |= Array.Exists(targets, d => _connected.Contains(d.Key) != current.Contains(d.Key));
        _connected.Clear();
        _connected.UnionWith(current);
        _lastActive = active;

        // 対象が全て外れた場合や、対象外の画面が有効な間は接続が変わるまで待つ。
        if (!_pending || active == null || Array.Exists(active.Displays, d => preset.Layout.Find(d.Key) == null) ||
            !Array.Exists(targets, d => current.Contains(d.Key)))
        {
            return null;
        }

        _pending = false;
        return preset;
    }

    private static bool SameLayout(DisplayLayout previous, DisplayLayout active) =>
        previous.Matches(active) && Array.TrueForAll(previous.Displays, d => d.MatchesEffects(active.Find(d.Key)!));
}
