using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace DisPreset;

internal sealed class ReleaseAsset(Version version, long id, long size, string digest)
{
    internal const string FileName = "DisPreset-Setup-x64.exe";
    private const string DigestPrefix = "sha256:";
    private static readonly TimeSpan _matchTimeout = TimeSpan.FromSeconds(1);
    internal Version Version { get; } = version;
    internal long Id { get; } = id;

    internal static ReleaseAsset? Read(Stream json, Version current)
    {
        var serializer = new DataContractJsonSerializer(typeof(ReleaseMetadata));
        var release = (ReleaseMetadata?)serializer.ReadObject(json);
        if (release is not { Draft: false, Prerelease: false, PublishedAt: string publishedAt })
        {
            return null;
        }

        const string githubTimestampFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";
        if (!DateTimeOffset.TryParseExact(
            publishedAt, githubTimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _))
        {
            return null;
        }

        var latest = ReadVersion(release.Tag);
        var installedVersion = new Version(current.Major, current.Minor, Math.Max(0, current.Build));
        if (latest == null || latest <= installedVersion)
        {
            return null;
        }

        return FindInstaller(latest, release.Assets);
    }

    internal void Verify(string file)
    {
        using var input = File.OpenRead(file);
        if (input.Length != size)
        {
            throw new InvalidDataException("ダウンロードしたインストーラーのサイズが一致しません。");
        }

        using var sha256 = SHA256.Create();
        var actualDigest = DigestPrefix + BitConverter.ToString(sha256.ComputeHash(input)).Replace("-", string.Empty);
        if (!string.Equals(digest, actualDigest, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("ダウンロードしたインストーラーの SHA-256 が一致しません。");
        }
    }

    private static Version? ReadVersion(object? value)
    {
        const string tagPattern = @"\Av(?:0|[1-9][0-9]*)(?:\.(?:0|[1-9][0-9]*)){2}\z";
        if (value is not string tag || !Regex.IsMatch(tag, tagPattern, RegexOptions.None, _matchTimeout))
        {
            return null;
        }

        return Version.TryParse(tag.Substring(1), out var version) ? version : null;
    }

    private static ReleaseAsset? FindInstaller(Version version, AssetMetadata?[]? assets)
    {
        var matches = assets?.Where(asset => string.Equals(asset?.Name, FileName, StringComparison.Ordinal)).ToArray();
        if (matches?.Length != 1 || matches[0] is not { State: "uploaded", Digest: string sha256 } installer ||
            !Regex.IsMatch(sha256, @"\A" + DigestPrefix + @"[0-9a-fA-F]{64}\z", RegexOptions.None, _matchTimeout))
        {
            return null;
        }

        var assetId = ReadInteger(installer.Id);
        var assetSize = ReadInteger(installer.Size);
        return assetId > 0 && assetSize > 0 ? new ReleaseAsset(version, assetId, assetSize, sha256) : null;
    }

    private static long ReadInteger(object? value) => value switch
    {
        int number => number,
        long number => number,
        _ => 0,
    };

    [DataContract]
    private sealed class ReleaseMetadata
    {
        [DataMember(Name = "tag_name")] internal object? Tag { get; set; }
        [DataMember(Name = "draft")] internal object? Draft { get; set; }
        [DataMember(Name = "prerelease")] internal object? Prerelease { get; set; }
        [DataMember(Name = "published_at")] internal object? PublishedAt { get; set; }
        [DataMember(Name = "assets")] internal AssetMetadata?[]? Assets { get; set; }
    }

    [DataContract]
    private sealed class AssetMetadata
    {
        [DataMember(Name = "name")] internal string? Name { get; set; }
        [DataMember(Name = "state")] internal object? State { get; set; }
        [DataMember(Name = "id")] internal object? Id { get; set; }
        [DataMember(Name = "size")] internal object? Size { get; set; }
        [DataMember(Name = "digest")] internal object? Digest { get; set; }
    }
}
