using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace DisPreset.View;

public partial class MainWindow
{
    private const int CheckIntervalHours = 6;
    private readonly DispatcherTimer _updates = new() { Interval = TimeSpan.FromHours(CheckIntervalHours) };
    private readonly HashSet<Version> _notified = [];
    private ReleaseAsset? _available;
    private IUpdates? _source;
    private bool _checking;

    internal Task StartUpdatesAsync(IUpdates source)
    {
        _source = source;
        _updates.Tick += CheckOnTimer;
        _updates.Start();
        return CheckForUpdatesAsync();
    }

    private async void CheckOnTimer(object? sender, EventArgs e) => await CheckForUpdatesAsync();

    internal async Task CheckForUpdatesAsync()
    {
        if (_checking || _exit || _source == null)
        {
            return;
        }

        _checking = true;
        try
        {
            var asset = await _source.LatestAsync();
            if (asset != null && !_exit && _notified.Add(asset.Version))
            {
                _available = asset;
                UpdateNotice.Text = $"DisPreset {asset.Version} を利用できます。";
                UpdateBanner.Visibility = Visibility.Visible;
                if (!IsVisible || WindowState == WindowState.Minimized)
                {
                    Tray.NotifyUpdate(UpdateNotice.Text);
                }
            }
        }
        catch (Exception error) when (IsUpdateError(error))
        {
            // 通信できないときも作業を中断せず、次の定期確認で再試行する。
            System.Diagnostics.Trace.WriteLine(error.Message);
        }
        finally
        {
            _checking = false;
        }
    }

    private async void InstallUpdateClick(object sender, RoutedEventArgs e)
    {
        if (_busy || _source == null || _available == null)
        {
            return;
        }

        _busy = true;
        IsEnabled = false;
        UpdateNotice.Text = "更新をダウンロードしています…";
        try
        {
            await _source.InstallAsync(_available);
            _exit = true;
            Close();
        }
        catch (Exception error) when (IsUpdateError(error))
        {
            UpdateNotice.Text = $"DisPreset {_available.Version} を利用できます。";
            MessageBox.Show(this, $"更新できませんでした。\n{error.Message}", "DisPreset", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _busy = false;
            IsEnabled = true;
        }
    }

    private static bool IsUpdateError(Exception error) =>
        IsUserError(error) || error is HttpRequestException or OperationCanceledException;

    private void LaterClick(object sender, RoutedEventArgs e) => UpdateBanner.Visibility = Visibility.Collapsed;
}
