using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Xml;
using DisPreset.Windows;
using Microsoft.Win32;

namespace DisPreset.View;

[SuppressMessage("Design", "CA1001", Justification = "WPF が呼ぶ OnClosed でトレイを破棄する。")]
[SuppressMessage("Major Code Smell", "S2931", Justification = "WPF が呼ぶ OnClosed でトレイを破棄する。")]
public partial class MainWindow : Window
{
    private readonly PresetStore _store;
    private readonly IDisplays _displays;
    private readonly ISignInStartup _startup;
    internal TrayIcon Tray { get; }
    private DisplayLayout? _current;
    private bool _loaded;
    private bool _busy;
    private bool _exit;

    internal MainWindow(PresetStore store, IDisplays displays) : this(store, displays, WindowsDisplays.ConnectedKeys)
    {
    }

    internal MainWindow(PresetStore store, IDisplays displays, Func<string[]> connectedKeys)
        : this(store, displays, connectedKeys, new SignInStartup())
    {
    }

    internal MainWindow(PresetStore store, IDisplays displays, Func<string[]> connectedKeys, ISignInStartup startup)
    {
        InitializeComponent();
        _store = store;
        _displays = displays;
        _startup = startup;
        _connectedKeys = connectedKeys;
        Tray = new TrayIcon(Open, Apply, Exit);
        SystemEvents.DisplaySettingsChanged += DisplayChanged;
    }

    private Preset? Selected => Presets.SelectedItem as Preset;

    internal void StartInTray() => new WindowInteropHelper(this).EnsureHandle();

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        _hotKeys = new PresetHotKeys(source, ApplyShortcut);
        Run(() =>
        {
            _store.Load();
            _loaded = true;
        });
        Run(() => SignInEnabled.IsChecked = _startup.Enabled);
        UpdateList(null);
        StartRestore(source);
        Loaded += FirstDisplay;
    }

    private void FirstDisplay(object sender, RoutedEventArgs e)
    {
        Loaded -= FirstDisplay;
        RefreshCurrent();
    }

    private void DisplayChanged(object? sender, EventArgs e)
    {
        Dispatcher.InvokeAsync(() => QueueChange(false));
    }

    private void Open()
    {
        if (_busy)
        {
            return;
        }

        var alreadyLoaded = IsLoaded;
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        if (alreadyLoaded)
        {
            RefreshCurrent();
        }
    }

    private void Exit()
    {
        if (!_busy)
        {
            _exit = true;
            Close();
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_exit)
        {
            e.Cancel = true;
            if (!_busy)
            {
                Hide();
            }
        }

        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= DisplayChanged;
        _changes.Stop();
        _notifications?.Dispose();
        _hotKeys?.Dispose();
        _updates.Stop();
        Tray.Dispose();
        base.OnClosed(e);
    }

    private void UpdateList(Preset? selected)
    {
        RegisterShortcuts();
        Presets.ItemsSource = _store.Items;
        Presets.SelectedItem = selected;
        if (selected != null)
        {
            Presets.ScrollIntoView(selected);
        }

        Empty.Visibility = _store.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CountLabel.Text = _store.Items.Count.ToString(System.Globalization.CultureInfo.CurrentCulture);
        Tray.Update(_store.Items);
        Render();
    }

    private void RefreshCurrent()
    {
        _current = null;
        Run(() => _current = _displays.Capture());
        Render();
    }

    private void Render()
    {
        var preset = Selected;
        var current = preset == null;
        RenderActions(current);
        var layout = preset == null ? _current : PreviewPreset(preset.Layout);
        Heading.Text = preset?.Name ?? "現在の構成";
        Heading.ToolTip = Heading.Text;
        Subtitle.Text = layout?.Summary ?? (current ? "構成を取得できません。再取得してください。" : "適用できる構成がありません");
        var displays = layout?.PreviewDisplays(_current) ?? Array.Empty<DisplayInfo>();
        Preview.Show(displays);
        Displays.ItemsSource = displays;
        Action.IsEnabled = layout != null && _loaded;
    }

    private DisplayLayout? PreviewPreset(DisplayLayout saved)
    {
        if (Array.TrueForAll(saved.Displays, d => _current?.Find(d.Key) != null))
        {
            return saved;
        }

        try
        {
            // 現在無効な画面も、接続されていれば適用対象に含める。
            var preview = _displays.Prepare(saved);
            if (preview.Displays.Length < saved.Displays.Length)
            {
                Status.Text = $"保存した {saved.Displays.Length} 台のうち、接続中の {preview.Displays.Length} 台で適用します。";
                if (_current != null && Array.Exists(_current.Displays, d => preview.Find(d.Key) == null))
                {
                    Status.Text += "この構成に含まれない画面は無効になります。";
                }
            }

            return preview;
        }
        catch (Exception error) when (IsUserError(error))
        {
            Status.Text = error.Message;
            return null;
        }
    }

    private void RenderActions(bool current)
    {
        CurrentButton.Background = current ? (Brush)FindResource("Selected") : Brushes.Transparent;
        CurrentButton.Foreground = (Brush)FindResource(current ? "Blue" : "Ink");
        More.Visibility = current ? Visibility.Collapsed : Visibility.Visible;
        Shortcut.ContextMenu = null;
        Shortcut.Visibility = More.Visibility;
        ShortcutCaption.Text = Selected?.ShortcutLabel ?? "ショートカットを設定";
        Refresh.Visibility = current ? Visibility.Visible : Visibility.Collapsed;
        Action.Content = current ? "現在の構成を保存" : "この構成を適用";
        Status.Text = current ? "閉じてもタスクトレイに常駐します。" : "この構成に含まれない画面は無効になります。";
        if (!_loaded)
        {
            Status.Text = "保存データを読み込めないため、保存を停止しています。";
        }
    }

    private void CurrentClick(object sender, RoutedEventArgs e)
    {
        Presets.SelectedItem = null;
        RefreshCurrent();
    }

    private void RefreshClick(object sender, RoutedEventArgs e) => RefreshCurrent();

    private void SignInClick(object sender, RoutedEventArgs e)
    {
        var enabled = SignInEnabled.IsChecked == true;
        SignInEnabled.IsChecked = !enabled;
        Run(() =>
        {
            _startup.Enabled = enabled;
            SignInEnabled.IsChecked = enabled;
            Status.Text = enabled ? "次回のサインイン時にタスクトレイで起動します。" : "自動起動をオフにしました。";
        });
    }

    private void SelectionChanged(object sender, SelectionChangedEventArgs e) => Render();

    [SuppressMessage("Security Hotspot", "S4036", Justification = "固定の Windows 設定 URI をシェルで開く。")]
    private void SettingsClick(object sender, RoutedEventArgs e) =>
        Run(() => Process.Start(new ProcessStartInfo("ms-settings:display") { UseShellExecute = true }));

    private void MoreClick(object sender, RoutedEventArgs e)
    {
        More.ContextMenu.PlacementTarget = More;
        More.ContextMenu.Placement = PlacementMode.Bottom;
        More.ContextMenu.IsOpen = true;
    }

    private void ActionClick(object sender, RoutedEventArgs e)
    {
        if (Selected is { } preset)
        {
            Apply(preset);
        }
        else
        {
            EditName(null);
        }
    }

    private void Apply(Preset preset) => Run(() => ApplyPreset(preset, automatic: false));

    private void ApplyPreset(Preset preset, bool automatic)
    {
        new DisplaySwitch(_displays).Run(preset.Layout, automatic);
        Presets.SelectedItem = null;
        _current = _displays.Capture();
        if (RestoreEnabled.IsChecked == true)
        {
            _restore.Track(preset, _current, _connectedKeys());
            RenderRestore();
        }

        Render();
        Status.Text = _current.Displays.Length < preset.Layout.Displays.Length
            ? $"「{preset.Name}」を接続中の {_current.Displays.Length} 台に適用しました。"
            : $"「{preset.Name}」を適用しました。";
    }

    private void RenameClick(object sender, RoutedEventArgs e) => EditName(Selected);

    private void EditName(Preset? previous)
    {
        Run(() =>
        {
            Preset? saved = null;
            var dialog = new NameDialog(previous?.Name, name =>
            {
                var layout = previous?.Layout ?? _displays.Capture();
                saved = new Preset(name, layout) { ShortcutDigit = previous?.ShortcutDigit };
                _store.Put(saved, previous);
                if (previous == null)
                {
                    _current = layout;
                }
            })
            { Owner = this };
            if (dialog.ShowDialog() == true)
            {
                if (previous != null && saved != null)
                {
                    _restore.Rename(previous, saved);
                    RenderRestore();
                }

                UpdateList(saved);
                Status.Text = "プリセットを保存しました。";
            }
        });
    }

    private void ReplaceClick(object sender, RoutedEventArgs e)
    {
        if (Selected is { } preset)
        {
            Run(() =>
            {
                if (Confirm($"「{preset.Name}」を現在の構成で上書きしますか？"))
                {
                    var current = _displays.Capture();
                    var saved = new Preset(preset.Name, current) { ShortcutDigit = preset.ShortcutDigit };
                    _store.Put(saved, preset);
                    _restore.Forget(preset);
                    RenderRestore();
                    _current = current;
                    UpdateList(saved);
                    Status.Text = "現在の構成で上書きしました。";
                }
            });
        }
    }

    private void DeleteClick(object sender, RoutedEventArgs e)
    {
        if (Selected is { } preset)
        {
            Run(() =>
            {
                if (Confirm($"「{preset.Name}」を削除しますか？"))
                {
                    _store.Remove(preset);
                    _restore.Forget(preset);
                    RenderRestore();
                    UpdateList(null);
                    _current = _displays.Capture();
                    Render();
                    Status.Text = "プリセットを削除しました。";
                }
            });
        }
    }

    private bool Confirm(string message) =>
        MessageBox.Show(this, message, "DisPreset", MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No) == MessageBoxResult.Yes;

    private void Run(Action action)
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        try
        {
            action();
        }
        catch (Exception error) when (IsUserError(error))
        {
            MessageBox.Show(error.Message, "DisPreset", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _busy = false;
        }
    }

    internal static bool IsUserError(Exception error) => error is InvalidOperationException or Win32Exception || IsStorageError(error);

    private static bool IsStorageError(Exception error) =>
        error switch
        {
            IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException => true,
            SerializationException or XmlException => true,
            _ => false
        };
}
