using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace DisPreset.View;

internal sealed class TrayIcon : IDisposable
{
    private readonly Icon _image = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
    internal ContextMenuStrip Menu { get; } = new();
    private readonly NotifyIcon _icon;
    private readonly Action _open;
    private readonly Action<Preset> _apply;
    private readonly Action _exit;

    internal TrayIcon(Action open, Action<Preset> apply, Action exit)
    {
        _open = open;
        _apply = apply;
        _exit = exit;
        _icon = new NotifyIcon { Text = "DisPreset", Icon = _image, ContextMenuStrip = Menu, Visible = true };
        _icon.BalloonTipClicked += (_, _) => _open();
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                open();
            }
        };
    }

    internal void NotifyUpdate(string message)
    {
        const int timeoutMilliseconds = 10000;
        _icon.ShowBalloonTip(timeoutMilliseconds, "DisPreset の更新", message + " クリックして更新を確認します。", ToolTipIcon.Info);
    }

    internal void Update(IReadOnlyList<Preset> presets)
    {
        while (Menu.Items.Count > 0)
        {
            Menu.Items[0].Dispose();
        }

        Menu.Items.Add("DisPreset を開く", null, (_, _) => _open());
        Menu.Items.Add(new ToolStripSeparator());
        foreach (var preset in presets)
        {
            var item = new ToolStripMenuItem(preset.Name.Replace("&", "&&"), null, (_, _) => _apply(preset))
            {
                ShortcutKeyDisplayString = preset.ShortcutLabel
            };
            Menu.Items.Add(item);
        }

        if (presets.Count > 0)
        {
            Menu.Items.Add(new ToolStripSeparator());
        }

        Menu.Items.Add("終了", null, (_, _) => _exit());
    }

    public void Dispose()
    {
        _icon.Dispose();
        Menu.Dispose();
        _image.Dispose();
    }
}
