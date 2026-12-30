using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TrayHider.Services.Updates;

// 全程离线，密钥只存在于本次测试内。任何未预期的请求都会使测试失败。
internal static class UpdateFeedChecks
{
    public static void Run()
    {
        const string api = "https://api.github.com/repos/rinsoraa/TrayHider/releases";
        const string releases = "https://github.com/rinsoraa/TrayHider/releases/download/v";
        const string cdn = "https://release-assets.githubusercontent.com/example?token=test";
        const string stable = "1.3.4";
        const string beta = "1.3.5-beta.10";
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var publicKey = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        var package = RandomNumberGenerator.GetBytes(200_001);
        var hash = Convert.ToHexString(SHA256.HashData(package)).ToLowerInvariant();
        byte[] Manifest(string version, string channel) => JsonSerializer.SerializeToUtf8Bytes(new
        {
            version, channel, notes = "修复问题",
            assets = new { lite = Asset(version, "Lite"), portable = Asset(version, "Portable") }
        });
        object Asset(string version, string flavor) => new
        {
            file = $"TrayHider-{version}-{flavor}-win-x64.zip", size = package.Length, sha256 = hash
        };
        byte[] Sign(byte[] bytes) => Encoding.ASCII.GetBytes(Convert.ToBase64String(key.SignData(bytes,
            HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) + "\r\n");

        var stableManifest = Manifest(stable, "stable");
        var betaManifest = Manifest(beta, "beta");
        UpdateOffer Verify(byte[] data, bool includeBeta = false, string current = "1.3.3", byte[]? signature = null) =>
            UpdateManifest.Verify(data, signature ?? Sign(data), publicKey, "Lite", current, includeBeta);
        Check(Verify(stableManifest, current: stable + "-beta.10").Version == stable &&
            Verify(betaManifest, true, "1.3.5-beta.9").Version == beta, "numeric beta ordering and stable promotion");
        Check(new[] { "v1.3.4", "01.3.4", "1.3.4.0", "1.3.4-beta", "1.3.4-beta.01", "1.3.4-beta.-2",
            "1.3.4+build", "1.3.4/..", "1.3.4\n", "1.3.4\0", "1.3.4294967296" }
            .All(text => !ReleaseVersion.TryParse(text, out _)), "reject ambiguous release versions");
        Reject(() => Verify(betaManifest), "stable channel rejects beta");
        Reject(() => Verify(betaManifest, true, "1.3.5"), "reject downgrade from stable to beta");
        Reject(() => Verify(stableManifest, current: stable), "reject signed replay");
        Reject(() => Verify(Manifest(stable, "beta"), true), "reject mismatched channel");
        Reject(() => Verify(stableManifest, signature: Sign(betaManifest)), "reject substituted manifest");
        Reject(() => Verify(stableManifest, signature: "!!!"u8.ToArray()), "reject malformed signature");
        Reject(() => Verify("{"u8.ToArray()), "reject signed invalid JSON");
        var text = Encoding.UTF8.GetString(stableManifest);
        foreach (var (before, after, failure) in new[]
        {
            ("TrayHider-", "../TrayHider-", "relative path"), ("Lite-win", "Portable-win", "wrong flavor"),
            (hash, "0", "invalid hash"), ("200001", "268435457", "oversized package"),
            ("200001", "0", "empty package"), ("\"notes\":", "\"notes\":\"a\",\"notes\":", "duplicate field")
        })
            Reject(() => Verify(Encoding.UTF8.GetBytes(text.Replace(before, after))), "reject " + failure);

        string latest = """{"tag_name":"v1.3.2","draft":false,"prerelease":false}""";
        const string list = """
            [{"tag_name":"v1.3.5-beta.2","draft":false,"prerelease":true},
             {"tag_name":"v1.3.5-beta.10","draft":false,"prerelease":true},
             {"tag_name":"v2.0.0","draft":true,"prerelease":false},
             {"tag_name":"v2.0.1-beta.1","draft":false,"prerelease":false},
             {"tag_name":"v1.3.4","draft":false,"prerelease":false}]
            """;
        string redirect = cdn;
        byte[] manifest = stableManifest;
        byte[] payload = package;
        var requests = new List<string>();
        using var client = new HttpClient(new FakeHandler(url =>
        {
            requests.Add(url);
            return url switch
            {
                api + "/latest" => new() { Content = new StringContent(latest) },
                api + "?per_page=30" => new() { Content = new StringContent(list) },
                releases + stable + "/update.json" => new(HttpStatusCode.Found) { Headers = { Location = new Uri(redirect) } },
                cdn or releases + beta + "/update.json" => new() { Content = new ByteArrayContent(manifest) },
                releases + stable + "/update.sig" or releases + beta + "/update.sig" =>
                    new() { Content = new ByteArrayContent(Sign(manifest)) },
                releases + stable + "/TrayHider-" + stable + "-Portable-win-x64.zip" =>
                    new() { Content = new StreamContent(new ChunkedStream(payload)) },
                _ => throw new Exception("Unexpected request " + url)
            };
        }));
        var feed = new UpdateFeed(client, publicKey, "Portable", "1.3.3");
        UpdateOffer? Find(bool includeBeta = false) => feed.CheckAsync(includeBeta, default).GetAwaiter().GetResult();
        Check(Find() == null && requests.Count == 1, "skip old releases without manifests");
        latest = latest.Replace("1.3.2", stable);
        var offer = Find()!;
        Check(offer is { Flavor: "Portable", Version: stable, Notes: "修复问题" } && requests.Count == 5,
            "check follows GitHub asset redirect without downloading package");
        manifest = betaManifest;
        Check(Find(true)?.Version == beta, "select newest eligible release and skip drafts");
        Reject(() => Find(), "tag must match signed manifest");
        manifest = stableManifest;
        redirect = "https://release-assets.githubusercontent.com.invalid/fake";
        Reject(() => Find(), "block external asset redirects");
        redirect = "http://release-assets.githubusercontent.com/fake";
        Reject(() => Find(), "block HTTPS downgrade");
        latest = new string('x', 2 * 1024 * 1024 + 1);
        Reject(() => Find(), "reject oversized release metadata");

        var dir = Directory.CreateTempSubdirectory("TrayHider-FeedCheck-");
        string path = Path.Combine(dir.FullName, "payload.zip");
        var progress = new List<int>();
        void Download(UpdateOffer target, CancellationToken token = default, Action<int>? report = null) =>
            feed.DownloadAsync(target, path, new InlineProgress(report ?? progress.Add), token).GetAwaiter().GetResult();
        try
        {
            Reject(() => Download(offer with { FileName = "../foo" }), "reject changed offer before requesting package");
            payload = package[..^1];
            Reject(() => Download(offer), "reject truncated stream");
            payload = [.. package, 0];
            Reject(() => Download(offer), "enforce stream size without Content-Length");
            payload = (byte[])package.Clone();
            payload[7] ^= 1;
            Reject(() => Download(offer), "reject package SHA-256 mismatch");
            Check(!progress.Contains(100) && !File.Exists(path), "discard partial and corrupt files");
            payload = package;
            using var cts = new CancellationTokenSource();
            try
            {
                Download(offer, cts.Token, p => { if (p > 0) cts.Cancel(); });
                throw new Exception("Download did not honor cancellation.");
            }
            catch (OperationCanceledException) { Check(!File.Exists(path), "cancellation removes partial download"); }
            progress.Clear();
            Download(offer);
            Check(File.ReadAllBytes(path).SequenceEqual(package) && progress.First() == 0 && progress.Last() == 100 &&
                progress.Count is > 2 and <= 101 && progress.SequenceEqual(progress.Distinct().Order()),
                "stream and verify before reporting 100 percent");
            try
            {
                Download(offer);
                throw new Exception("Download overwrote another file.");
            }
            catch (IOException) { Check(File.ReadAllBytes(path).SequenceEqual(package), "preserve existing destination"); }
        }
        finally { dir.Delete(true); }
    }

    private static void Check(bool passed, string name)
    {
        if (!passed) throw new Exception(name);
        Console.WriteLine("PASS update feed: " + name);
    }

    private static void Reject(Action action, string name)
    {
        try { action(); }
        catch (Exception e) when (e is InvalidDataException or CryptographicException)
        {
            Check(true, name);
            return;
        }
        throw new Exception(name);
    }

    private sealed class FakeHandler(Func<string, HttpResponseMessage> serve) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(serve(request.RequestUri!.AbsoluteUri));
    }

    private sealed class ChunkedStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
        public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken) =>
            throw new Exception("Package must not be buffered.");
    }

    private sealed class InlineProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }
}
