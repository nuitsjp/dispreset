using System;
using System.Threading.Tasks;
using System.Windows;
using DisPreset.View;
using Xunit;

namespace DisPreset.E2eTests;

internal static class UpdateScenario
{
    internal static async Task RunAsync(string file)
    {
        // 開始条件
        var source = new SimulatedUpdates();
        var first = Open(file);

        // 手順1
        await first.StartUpdatesAsync(source);
        Assert.Equal(Visibility.Visible, first.UpdateBanner.Visibility);
        Assert.Contains("1.1.0", first.UpdateNotice.Text, StringComparison.Ordinal);

        // 手順2
        Program.Click(first.Later);
        await first.CheckForUpdatesAsync();
        Assert.Equal(Visibility.Collapsed, first.UpdateBanner.Visibility);
        Assert.Null(source.Installed);
        source.Latest = new ReleaseAsset(new Version(1, 2, 0), 2, 1, "");
        await first.CheckForUpdatesAsync();
        Assert.Contains("1.2.0", first.UpdateNotice.Text, StringComparison.Ordinal);
        Assert.Equal(Visibility.Visible, first.UpdateBanner.Visibility);
        Program.Click(first.Later);
        first.Close();

        // 手順3
        var second = Open(file);
        await second.StartUpdatesAsync(source);
        Assert.Equal(Visibility.Visible, second.UpdateBanner.Visibility);
        Assert.Contains("1.2.0", second.UpdateNotice.Text, StringComparison.Ordinal);
        Program.Click(second.InstallUpdate);

        // 受け入れ条件
        Assert.Same(source.Latest, source.Installed);
        Assert.False(second.IsVisible);
        Assert.Equal(4, source.Checks);
        Console.WriteLine("起動ごとの再通知・同じ版の重複防止・新しい版の通知・同意後の更新開始 OK");
    }

    private static MainWindow Open(string file)
    {
        var displays = new SimulatedDisplays();
        var window = new MainWindow(new PresetStore(file), displays, () => displays.Connected) { ShowActivated = false };
        window.Show();
        window.UpdateLayout();
        return window;
    }

    private sealed class SimulatedUpdates : IUpdates
    {
        internal ReleaseAsset Latest { get; set; } = new(new Version(1, 1, 0), 1, 1, "");
        internal ReleaseAsset? Installed { get; private set; }
        internal int Checks { get; private set; }

        public Task<ReleaseAsset?> LatestAsync()
        {
            Checks++;
            return Task.FromResult<ReleaseAsset?>(Latest);
        }

        public Task InstallAsync(ReleaseAsset asset)
        {
            Installed = asset;
            return Task.CompletedTask;
        }
    }
}
