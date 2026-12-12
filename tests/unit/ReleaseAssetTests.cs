using System;
using System.IO;
using System.Runtime.Serialization;
using System.Text;
using Xunit;

namespace DisPreset.UnitTests;

public sealed class ReleaseAssetTests
{
    private const string Sha256OfAbc = "sha256:ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
    private const string AssetId = "3000000001";
    private const string OfficialAsset = $$"""
        {"id": {{AssetId}}, "size": 3, "name": "{{ReleaseAsset.FileName}}", "state": "uploaded", "digest": "{{Sha256OfAbc}}"}
        """;
    private const string LatestRelease = $$"""
        {"tag_name": "v1.2.3", "draft": false, "prerelease": false, "published_at": "2026-12-12T12:00:00Z", "assets": [{{OfficialAsset}}]}
        """;

    [Fact]
    public void ReadsNewerPublishedReleaseWithExactlyNamedInstaller()
    {
        var json = LatestRelease.Replace(OfficialAsset, OfficialAsset.Replace(ReleaseAsset.FileName, "notes.txt") + "," + OfficialAsset);

        var release = Read(json, new Version(1, 2, 2, 0));

        Assert.NotNull(release);
        Assert.Equal(new Version(1, 2, 3), release.Version);
        Assert.Equal(3_000_000_001L, release.Id);
    }

    [Theory]
    [InlineData("1.2.3")]
    [InlineData("1.2.3.0")]
    [InlineData("1.2.3.9")]
    [InlineData("1.3.0")]
    public void IgnoresSameAndOlderReleases(string currentVersion)
    {
        Assert.Null(Read(LatestRelease, new Version(currentVersion)));
    }

    [Theory]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData("v1.2.3", "v1.2")]
    [InlineData("v1.2.3", "v1.2.3.0")]
    [InlineData("v1.2.3", "v1.2.3-rc.1")]
    [InlineData("v1.2.3", "v01.2.3")]
    [InlineData("v1.2.3", "v2147483648.2.3")]
    [InlineData("\"draft\": false", "\"draft\": true")]
    [InlineData("\"draft\": false, ", "")]
    [InlineData("\"draft\": false", "\"draft\": \"false\"")]
    [InlineData("\"prerelease\": false", "\"prerelease\": true")]
    [InlineData("\"2026-12-12T12:00:00Z\"", "null")]
    [InlineData("2026-12-12T12:00:00Z", "2026-13-12T12:00:00Z")]
    [InlineData(ReleaseAsset.FileName, "dispreset-setup-x64.exe")]
    [InlineData(AssetId, "0")]
    [InlineData(AssetId, "\"3000000001\"")]
    [InlineData("\"size\": 3", "\"size\": -3")]
    [InlineData("\"size\": 3", "\"size\": 3.0")]
    [InlineData("\"size\": 3", "\"size\": \"3\"")]
    [InlineData("uploaded", "new")]
    [InlineData(Sha256OfAbc, "sha256:0")]
    [InlineData("sha256:", "SHA256:")]
    [InlineData("\"digest\": \"" + Sha256OfAbc + "\"", "\"digest\": null")]
    [InlineData(OfficialAsset, "")]
    [InlineData(OfficialAsset, OfficialAsset + "," + OfficialAsset)]
    public void IgnoresInvalidReleaseOrInstallerMetadata(string original, string replacement)
    {
        Assert.Null(Read(LatestRelease.Replace(original, replacement), new Version(1, 0, 0)));
    }

    [Theory]
    [InlineData("{")]
    [InlineData(LatestRelease + "{")]
    public void MalformedJsonRaisesSerializationException(string json)
    {
        Assert.Throws<SerializationException>(() => Read(json, new Version(1, 0, 0)));
    }

    [Fact]
    public void VerifiesDownloadedFileAgainstReleaseMetadata()
    {
        var release = Read(LatestRelease, new Version(1, 0, 0));
        Assert.NotNull(release);
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, Encoding.ASCII.GetBytes("abc"));

            release.Verify(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("ab", "サイズ")]
    [InlineData("abd", "SHA-256")]
    public void RejectsDownloadWithMismatchedSizeOrDigest(string contents, string mismatch)
    {
        var release = Read(LatestRelease, new Version(1, 0, 0));
        Assert.NotNull(release);
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, Encoding.ASCII.GetBytes(contents));

            var error = Assert.Throws<InvalidDataException>(() => release.Verify(path));
            Assert.Contains(mismatch, error.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static ReleaseAsset? Read(string json, Version current)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return ReleaseAsset.Read(stream, current);
    }
}
