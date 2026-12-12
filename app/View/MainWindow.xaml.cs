using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Xml;
using Microsoft.Win32;

namespace DisPreset.View;

[SuppressMessage("Design", "CA1001", Justification = "WPF が呼ぶ OnClosed でトレイを破棄する。")]
[SuppressMessage("Major Code Smell", "S2931", Justification = "WPF が呼ぶ OnClosed でトレイを破棄する。")]
public partial class MainWindow : Window
{
    private readonly PresetStore _store;
    private readonly IDisplays _displays;
    internal TrayIcon Tray { get; }
    private DisplayLayout? _current;
    private bool _loaded;
    private bool _busy;
    private bool _exit;

    internal MainWindow(PresetStore store, IDisplays displays)
    {
        InitializeComponent();
        _store = store;
        _displays = displays;
        Tray = new TrayIcon(Open, Apply, Exit);
        Loaded += Start;
        SystemEvents.DisplaySettingsChanged += DisplayChanged;
    }

    private Preset? Selected => Presets.SelectedItem as Preset;

    private void Start(object sender, RoutedEventArgs e)
    {
        Loaded -= Start;
        Run(() =>
        {
            _store.Load();
            _loaded = true;
        });
        UpdateList(null);
        RefreshCurrent();
    }

    private void DisplayChanged(object? sender, EventArgs e)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (!_busy && IsVisible && Selected == null)
            {
                RefreshCurrent();
            }
        });
    }

    private void Open()
    {
        if (_busy)
        {
            return;
        }

        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        RefreshCurrent();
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
        Tray.Dispose();
        base.OnClosed(e);
    }

    private void UpdateList(Preset? selected)
    {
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
        var layout = preset?.Layout ?? _current;
        RenderActions(current);
        Heading.Text = preset?.Name ?? "現在の構成";
        Heading.ToolTip = Heading.Text;
        Subtitle.Text = layout?.Summary ?? "構成を取得できません。再取得してください。";
        var displays = layout?.Displays ?? Array.Empty<DisplayInfo>();
        Preview.Show(displays);
        Displays.ItemsSource = displays;
        Action.IsEnabled = layout != null && _loaded;
    }

    private void RenderActions(bool current)
    {
        CurrentButton.Background = current ? (Brush)FindResource("Selected") : Brushes.Transparent;
        CurrentButton.Foreground = (Brush)FindResource(current ? "Blue" : "Ink");
        More.Visibility = current ? Visibility.Collapsed : Visibility.Visible;
        Refresh.Visibility = current ? Visibility.Visible : Visibility.Collapsed;
        Action.Content = current ? "現在の構成を保存" : "この構成を適用";
        Status.Text = current ? "閉じてもタスクトレイに常駐します。" : $"適用後 {KeepDialog.Duration} 秒以内に変更を確定してください。";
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

    private void Apply(Preset preset)
    {
        Run(() =>
        {
            var kept = new DisplaySwitch(_displays).Run(preset.Layout, () => new KeepDialog().Ask());
            Presets.SelectedItem = null;
            _current = _displays.Capture();
            Render();
            Status.Text = kept ? $"「{preset.Name}」を適用しました。" : "直前の構成に戻しました。";
        });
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
                saved = new Preset(name, layout);
                _store.Put(saved, previous);
                if (previous == null)
                {
                    _current = layout;
                }
            })
            { Owner = this };
            if (dialog.ShowDialog() == true)
            {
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
                    var saved = new Preset(preset.Name, current);
                    _store.Put(saved, preset);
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
            IOException or InvalidDataException or UnauthorizedAccessException => true,
            SerializationException or XmlException => true,
            _ => false
        };
}
