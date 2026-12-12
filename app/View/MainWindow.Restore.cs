using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using DisPreset.Windows;

namespace DisPreset.View;

public partial class MainWindow
{
    private const int SettleSeconds = 2;
    private readonly DispatcherTimer _changes = new() { Interval = TimeSpan.FromSeconds(SettleSeconds) };
    private readonly AutoRestore _restore = new();
    private readonly Func<string[]> _connectedKeys;
    private MonitorNotifications? _notifications;
    private bool _monitorChanged;

    private void StartRestore()
    {
        _changes.Tick += ChangesSettled;
        Run(() =>
        {
            _notifications = new MonitorNotifications((HwndSource)PresentationSource.FromVisual(this), QueueChange);
            RestoreEnabled.IsChecked = _store.AutoRestoreEnabled;
        });
        RestoreEnabled.IsEnabled = _notifications != null;
        RenderRestore();
    }

    private void RestoreClick(object sender, RoutedEventArgs e)
    {
        var enabled = RestoreEnabled.IsChecked == true;
        RestoreEnabled.IsChecked = !enabled;
        Run(() =>
        {
            _store.AutoRestoreEnabled = enabled;
            RestoreEnabled.IsChecked = enabled;
            if (!enabled)
            {
                _restore.Forget();
            }

            RenderRestore();
        });
    }

    private void RenderRestore()
    {
        RestoreTarget.Text = RestoreEnabled.IsChecked != true ? "オフ" :
            _restore.Tracked?.Name ?? "プリセット適用後に有効";
        RestoreTarget.ToolTip = RestoreTarget.Text;
    }

    private void QueueChange(bool monitorChanged)
    {
        if (_exit || (!IsVisible && _restore.Tracked == null))
        {
            return;
        }

        _monitorChanged |= monitorChanged;
        _changes.Stop();
        _changes.Start();
    }

    private void ChangesSettled(object? sender, EventArgs e)
    {
        if (!_busy)
        {
            _changes.Stop();
            var changed = _monitorChanged;
            _monitorChanged = false;
            RefreshConnections(changed);
        }
    }

    internal void RefreshConnections(bool monitorChanged)
    {
        if (_restore.Tracked == null)
        {
            if (IsVisible)
            {
                RefreshCurrent();
            }

            return;
        }

        Run(() =>
        {
            var keys = _connectedKeys();
            _current = keys.Length == 0 ? null : _displays.Capture();
            var preset = _restore.Check(_current, keys, monitorChanged);
            if (preset != null)
            {
                ApplyPreset(preset, automatic: true);
                return;
            }

            Render();
            RenderRestore();
            if (_restore.Tracked == null)
            {
                Status.Text = "表示設定が変更されたため、自動復元の対象を解除しました。";
            }
        });
    }
}
