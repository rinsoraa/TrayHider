using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace TrayHider.Services.Updates;

// 生产环境的 HttpClient 必须关闭 AllowAutoRedirect，按下方白名单逐跳检查 GitHub 资源重定向。
internal sealed class UpdateFeed(HttpClient client, string publicKey, string flavor, string currentVersion)
{
    private const string Releases = "https://api.github.com/repos/rinsoraa/TrayHider/releases";
    private const string Downloads = "https://github.com/rinsoraa/TrayHider/releases/download/v";
    private const int MaxReleaseBytes = 2 * 1024 * 1024;

    public async Task<UpdateOffer?> CheckAsync(bool includePrerelease, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        token = timeout.Token;
        var url = Releases + (includePrerelease ? "?per_page=30" : "/latest");
        var releases = await ReadAsync(url, MaxReleaseBytes, asset: false, token).ConfigureAwait(false);
        var version = SelectVersion(releases, includePrerelease);
        if (version is null) return null;

        // GitHub 的 tag 只用于定位清单。下载地址从固定仓库构造，不采用 API 中的任意链接。
        var prefix = Downloads + version + "/";
        var manifest = await ReadAsync(prefix + "update.json", UpdateManifest.MaxManifestBytes, true, token)
            .ConfigureAwait(false);
        var signature = await ReadAsync(prefix + "update.sig", UpdateManifest.MaxSignatureBytes, true, token)
            .ConfigureAwait(false);
        var offer = UpdateManifest.Verify(manifest, signature, publicKey, flavor, currentVersion, includePrerelease);
        if (offer.Version != version) throw new InvalidDataException("Manifest version differs from release tag.");
        return offer;
    }

    private string? SelectVersion(byte[] releases, bool includePrerelease)
    {
        if (!ReleaseVersion.TryParse(currentVersion, out var newest))
            throw new InvalidDataException("Invalid local version.");
        string? result = null;
        try
        {
            using var doc = JsonDocument.Parse(releases);
            if (includePrerelease)
            {
                foreach (var release in doc.RootElement.EnumerateArray()) Consider(release);
            }
            else Consider(doc.RootElement);
            return result;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            throw new InvalidDataException("Invalid GitHub release metadata.", ex);
        }

        void Consider(JsonElement release)
        {
            if (!release.TryGetProperty("draft", out var draft) || draft.GetBoolean() ||
                !release.TryGetProperty("tag_name", out var tag) || tag.GetString() is not { Length: > 1 } name ||
                name[0] != 'v' || !ReleaseVersion.TryParse(name[1..], out var version) ||
                !release.TryGetProperty("prerelease", out var prerelease) || prerelease.GetBoolean() != version.IsBeta ||
                (version.IsBeta && !includePrerelease) || version.CompareTo(newest) <= 0) return;
            newest = version;
            result = name[1..];
        }
    }

    public async Task DownloadAsync(UpdateOffer offer, string zipPath, IProgress<int> progress, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        token = timeout.Token;
        if (offer != UpdateManifest.Verify(offer.Manifest, offer.Signature, publicKey, flavor, currentVersion, true))
            throw new InvalidDataException("Update offer was modified.");
        using var response = await GetAsync(Downloads + offer.Version + "/" + offer.FileName, true, token)
            .ConfigureAwait(false);
        if (response.Content.Headers.ContentLength is long length && length != offer.Size)
            throw new InvalidDataException("Unexpected package size.");

        bool created = false;
        try
        {
            await using var file = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write, FileShare.Delete,
                bufferSize: 4096, useAsync: true);
            created = true;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            progress.Report(0);
            await CopyAsync(response.Content, file, offer.Size, token, hash, progress).ConfigureAwait(false);
            if (file.Length != offer.Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(offer.Sha256,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Package checksum verification failed.");
            await file.FlushAsync(token).ConfigureAwait(false);
            progress.Report(100);
        }
        catch
        {
            if (created) File.Delete(zipPath);
            throw;
        }
    }

    private async Task<byte[]> ReadAsync(string url, int limit, bool asset, CancellationToken token)
    {
        using var response = await GetAsync(url, asset, token).ConfigureAwait(false);
        var length = response.Content.Headers.ContentLength;
        if (length > limit) throw new InvalidDataException("Metadata is too large.");
        using var stream = new MemoryStream((int)(length ?? 0));
        await CopyAsync(response.Content, stream, limit, token).ConfigureAwait(false);
        if (length.HasValue && stream.Length != length) throw new InvalidDataException("Incomplete metadata.");
        return stream.ToArray();
    }

    private static async Task CopyAsync(HttpContent content, Stream destination, long limit, CancellationToken token,
        IncrementalHash? hash = null, IProgress<int>? progress = null)
    {
        await using var source = await content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var buffer = new byte[Math.Min(limit, 64 * 1024)];
        long total = 0;
        int last = 0;
        int count;
        while ((count = await source.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            total += count;
            if (total > limit) throw new InvalidDataException("Update exceeds expected size.");
            hash?.AppendData(buffer, 0, count);
            await destination.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
            int percent = (int)Math.Min(99, total * 100 / limit);
            if (progress != null && percent > last) progress.Report(last = percent);
        }
    }

    private async Task<HttpResponseMessage> GetAsync(string url, bool asset, CancellationToken token)
    {
        var uri = new Uri(url);
        for (int redirects = 0; ; redirects++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("TrayHider");
            request.Headers.Accept.ParseAdd(asset ? "application/octet-stream" : "application/vnd.github+json");
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
                .ConfigureAwait(false);
            try
            {
                if (response.RequestMessage?.RequestUri is Uri actual && actual != uri)
                    throw new InvalidDataException("Unexpected automatic redirect.");
                if (response.StatusCode == HttpStatusCode.OK) return response;
                if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or
                    HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
                {
                    if (!asset || redirects >= 3 || response.Headers.Location is not { IsAbsoluteUri: true } next ||
                        next.Scheme != Uri.UriSchemeHttps || !next.IsDefaultPort || next.UserInfo.Length != 0 ||
                        next.IdnHost is not ("release-assets.githubusercontent.com" or
                            "objects.githubusercontent.com" or "github-releases.githubusercontent.com"))
                        throw new InvalidDataException("Unexpected GitHub redirect.");
                    uri = next;
                }
                else
                {
                    response.EnsureSuccessStatusCode();
                    throw new InvalidDataException("Unexpected GitHub response.");
                }
            }
            catch
            {
                response.Dispose();
                throw;
            }
            response.Dispose();
        }
    }
}
