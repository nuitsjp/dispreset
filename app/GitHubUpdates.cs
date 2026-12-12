using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;

namespace DisPreset;

internal sealed class GitHubUpdates : IUpdates
{
    private const string Releases = "repos/nuitsjp/dispreset/releases/";
    private const int CheckTimeout = 20000;
    private const int DownloadTimeout = 120000;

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

    // 非公開の Releases に接続する。アプリは利用者の GitHub トークンを取得・保存しない。
    [SuppressMessage("Security Hotspot", "S4036", Justification = "標準インストール先の GitHub CLI と固定リポジトリに限定している。")]
    private static async Task ReadAsync(string path, string accept, Stream output, int timeout)
    {
        var gh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GitHub CLI", "gh.exe");
        var start = new ProcessStartInfo(gh, $"api --hostname github.com {Releases}{path} -H \"Accept: {accept}\"")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(gh)
        };
        start.EnvironmentVariables["GH_PROMPT_DISABLED"] = "1";
        start.EnvironmentVariables["GH_NO_UPDATE_NOTIFIER"] = "1";
        using var process = Process.Start(start);
        var copy = process.StandardOutput.BaseStream.CopyToAsync(output);
        var errors = process.StandardError.ReadToEndAsync();
        var exited = await Task.Run(() => process.WaitForExit(timeout)).ConfigureAwait(false);
        if (!exited)
        {
            process.Kill();
        }

        await Task.WhenAll(copy, errors).ConfigureAwait(false);
        if (!exited || process.ExitCode != 0)
        {
            throw new InvalidOperationException("GitHub Releases に接続できません。通信状態と GitHub CLI の認証を確認してください。");
        }
    }
}
