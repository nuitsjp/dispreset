using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace DisPreset;

internal sealed class GitHubUpdates : IUpdates
{
    private const string Releases = "https://api.github.com/repos/nuitsjp/dispreset/releases/";
    private const int CheckTimeout = 20000;
    private const int DownloadTimeout = 120000;
    private const int MaxResponseBytes = 32 * 1024 * 1024;
    private static readonly HttpClient _client = new()
    {
        Timeout = TimeSpan.FromMilliseconds(DownloadTimeout),
        MaxResponseContentBufferSize = MaxResponseBytes
    };

    public async Task<ReleaseAsset?> LatestAsync()
    {
        using var data = new MemoryStream();
        await ReadAsync("latest", "application/vnd.github+json", data, CheckTimeout).ConfigureAwait(false);
        data.Position = 0;
        return ReleaseAsset.Read(data, typeof(App).Assembly.GetName().Version);
    }

    public async Task InstallAsync(ReleaseAsset asset)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DisPreset", "Updates");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, ReleaseAsset.FileName);
        using (var output = File.Create(file))
        {
            await ReadAsync("assets/" + asset.Id.ToString(CultureInfo.InvariantCulture),
                "application/octet-stream", output, DownloadTimeout).ConfigureAwait(false);
        }

        StartInstaller(file, asset);
    }

    [SuppressMessage("Security Hotspot", "S4036", Justification = "固定配布先のサイズと SHA-256 を照合したインストーラーだけを絶対パスで起動する。")]
    private static void StartInstaller(string file, ReleaseAsset asset)
    {
        using var guard = File.OpenRead(file);
        asset.Verify(file);
        using var setup = Process.Start(new ProcessStartInfo(file, "/SP- /SILENT /NORESTART /UPDATE")
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(file)
        });
    }

    private static async Task ReadAsync(string path, string accept, Stream output, int timeout)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Releases + path);
        request.Headers.UserAgent.ParseAdd("DisPreset/" + typeof(App).Assembly.GetName().Version);
        request.Headers.Accept.ParseAdd(accept);
        using var deadline = new CancellationTokenSource(timeout);
        using var response = await _client.SendAsync(request, deadline.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await response.Content.CopyToAsync(output).ConfigureAwait(false);
    }
}
