using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DisPreset.Windows;

namespace DisPreset.View;

public partial class MainWindow
{
    private const int DigitCount = 10;
    private PresetHotKeys? _hotKeys;

    private void RegisterShortcuts()
    {
        if (_hotKeys == null)
        {
            return;
        }

        for (var digit = 0; digit < DigitCount; digit++)
        {
            var preset = _store.Items.FirstOrDefault(p => p.ShortcutDigit == digit);
            if (preset == null)
            {
                _hotKeys.Unregister(digit);
            }
            else
            {
                preset.ShortcutRegistered = _hotKeys.TryRegister(digit);
            }
        }
    }

    private void ApplyShortcut(int digit)
    {
        var preset = _store.Items.FirstOrDefault(p => p.ShortcutRegistered && p.ShortcutDigit == digit);
        if (preset != null)
        {
            Apply(preset);
        }
    }

    private void ShortcutClick(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } preset)
        {
            return;
        }

        var menu = new ContextMenu { PlacementTarget = Shortcut, Placement = PlacementMode.Bottom };
        var clear = new MenuItem { Header = "割り当てなし", IsChecked = preset.ShortcutDigit == null };
        clear.Click += (_, _) => SetShortcut(preset, null);
        menu.Items.Add(clear);
        menu.Items.Add(new Separator());
        for (var index = 1; index <= DigitCount; index++)
        {
            var digit = index % DigitCount;
            var owner = _store.Items.FirstOrDefault(p => p != preset && p.ShortcutDigit == digit);
            var label = Preset.FormatShortcut(digit);
            var item = new MenuItem
            {
                Header = owner == null ? label : $"{label}  （{owner.Name}）",
                IsEnabled = owner == null,
                IsChecked = preset.ShortcutDigit == digit,
                Tag = digit
            };
            item.Click += (_, _) => SetShortcut(preset, digit);
            menu.Items.Add(item);
        }

        Shortcut.ContextMenu = menu;
        menu.IsOpen = true;
    }

    private void SetShortcut(Preset preset, int? digit)
    {
        var unchanged = preset.ShortcutDigit == digit && (digit == null || preset.ShortcutRegistered);
        if (preset != Selected || _hotKeys == null || unchanged)
        {
            return;
        }

        Run(() =>
        {
            if (digit is int key && !_hotKeys.TryRegister(key))
            {
                Status.Text = $"{Preset.FormatShortcut(key)} は使用できません。別の数字を選んでください。";
                return;
            }

            var updated = new Preset(preset.Name, preset.Layout) { ShortcutDigit = digit };
            try
            {
                _store.Put(updated, preset);
            }
            catch (Exception error) when (IsUserError(error))
            {
                // 保存失敗時は元の一覧に合わせて、仮に確保したキーを解放する。
                RegisterShortcuts();
                throw;
            }

            _restore.Rename(preset, updated);
            UpdateList(updated);
            Status.Text = digit == null ? "ショートカットを解除しました。" : "タスクトレイ常駐中もこのキーで切り替えられます。";
        });
    }
}
