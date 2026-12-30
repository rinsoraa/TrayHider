using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TrayHider.Services;
using TrayHider.Services.Updates;
using TrayHider.ViewModels;

internal static class UpdateViewModelChecks
{
    public static void Run()
    {
        var directory = Directory.CreateTempSubdirectory("TrayHider-UpdateModel-");
        try { RunAsync(directory.FullName).GetAwaiter().GetResult(); }
        finally { directory.Delete(true); }
    }

    // 仅在临时目录保存配置和下载包。网络、隐藏窗口计数和安装进程均由测试控制。
    private static async Task RunAsync(string root)
    {
        const string version = "1.3.4";
        var path = Path.Combine(root, "config.json");
        var config = AppConfig.Load(path);
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var build = new UpdateBuild("1.3.3", "Lite", Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()),
            Path.Combine(root, "TrayHider.exe"));
        byte[] package = "offline package"u8.ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(package)).ToLowerInvariant();
        object Asset(string flavor) => new { file = $"TrayHider-{version}-{flavor}-win-x64.zip", size = package.Length, sha256 = hash };
        var manifest = JsonSerializer.SerializeToUtf8Bytes(new
        {
            version, channel = "stable", notes = "local test",
            assets = new { lite = Asset("Lite"), portable = Asset("Portable") }
        });
        var signature = Encoding.ASCII.GetBytes(Convert.ToBase64String(key.SignData(manifest,
            HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)));
        int requests = 0, downloads = 0, installs = 0;
        bool hidden = false, pauseDownload = false;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<HttpResponseMessage> Respond(string file, CancellationToken token)
        {
            requests++;
            if (file.EndsWith(".zip", StringComparison.Ordinal))
            {
                downloads++;
                if (pauseDownload)
                {
                    started.SetResult();
                    await Task.Delay(Timeout.Infinite, token);
                }
                return new() { Content = new ByteArrayContent(package) };
            }
            return file switch
            {
                "latest" => new() { Content = new StringContent("""{"tag_name":"v1.3.4","draft":false,"prerelease":false}""") },
                "update.json" => new() { Content = new ByteArrayContent(manifest) },
                "update.sig" => new() { Content = new ByteArrayContent(signature) },
                _ => throw new Exception("Unexpected request " + file)
            };
        }

        string? handedOff = null;
        Task<bool> Install(string directory, UpdateOffer offer)
        {
            installs++;
            if (!hidden && offer.Version == version &&
                File.ReadAllBytes(Path.Combine(directory, "payload.zip")).SequenceEqual(package))
                handedOff = directory;
            return Task.FromResult(handedOff != null);
        }
        UpdateViewModel Create(UpdateBuild? target = null) => new(config, () => hidden, Install, target ?? build,
            () => new HttpClient(new Handler(Respond)));

        const long now = 1_700_000_000;
        using (var unsigned = Create(build with { PublicKey = "" }))
        {
            await unsigned.CheckAsync();
            Check(!unsigned.CheckDue(now) && !unsigned.HasUpdate && requests == 0 &&
                config.LastUpdateCheckUtc == 0, "no checks or downloads without an embedded public key");
        }
        using (var startup = Create())
        {
            Check(startup.AutoCheck && !startup.IncludePrerelease && startup.CheckDue(now),
                "first launch defaults to stable checks");
            config.LastUpdateCheckUtc = now;
            Check(!startup.CheckDue(now + 86399) && startup.CheckDue(now + 86400) && startup.CheckDue(now - 1),
                "24-hour boundary and clock rollback");
            config.LastUpdateCheckUtc = 0;
            await startup.StartAsync(rolledBack: true);
            Check(startup.Status == Loc.T("UpdateStatus.Rollback") && requests == 0, "no automatic check after rollback");
            var delayed = startup.StartAsync(rolledBack: false);
            startup.Dispose();
            await delayed.WaitAsync(TimeSpan.FromSeconds(3));
            Check(requests == 0, "closing before startup delay cancels the check");
        }

        using (var first = Create())
        {
            first.AutoCheck = false;
            Check(!first.CheckDue(now) && !AppConfig.Load(path).AutoCheckUpdates, "persist automatic check opt-out");
            await first.CheckAsync();
            Check(first.HasUpdate && first.ShowBadge && !first.IsReady && !first.IsBusy && first.Notes == "local test" &&
                first.AvailableVersion == "v" + version && downloads == 0 && AppConfig.Load(path).LastUpdateCheckUtc > 0,
                "manual check works when opted out and only fetches metadata");
            first.Later();
            Check(!first.ShowBadge && first.HasUpdate && config.SkippedUpdateVersion == null,
                "later dismisses only the current badge");
            first.AutoCheck = true;
            first.Skip();
            Check(!first.HasUpdate && !first.ShowBadge && AppConfig.Load(path).SkippedUpdateVersion == version,
                "skip persists the exact version");
        }

        using var vm = Create();
        var before = requests;
        await vm.CheckAsync(automatic: true);
        Check(!vm.HasUpdate && !vm.ShowBadge && requests > before, "automatic check suppresses skipped version");
        await vm.CheckAsync();
        Check(vm.HasUpdate && !vm.IsReady && downloads == 0, "manual check can recover a skipped version");
        pauseDownload = true;
        var downloading = vm.DownloadAsync();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Check(vm.IsBusy && vm.IsDownloading && !vm.IsReady, "download exposes busy state");
        vm.Skip();
        await vm.DownloadAsync();
        await vm.InstallAsync();
        Check(vm.HasUpdate && downloads == 1 && installs == 0, "prevent duplicate download and premature install");
        vm.Cancel();
        await downloading.WaitAsync(TimeSpan.FromSeconds(3));
        Check(!vm.IsBusy && !vm.IsReady && vm.HasUpdate && vm.Status == Loc.T("UpdateStatus.Cancelled") &&
            !Directory.EnumerateDirectories(root).Any(), "cancellation cleans staging and allows retry");

        pauseDownload = false;
        await vm.DownloadAsync();
        Check(vm.IsReady && vm.Progress == 100 && !vm.HasHiddenWindows && installs == 0,
            "verified download waits for explicit install");
        vm.Later();
        Check(!vm.ShowBadge && vm.IsReady && installs == 0, "later retains verified download");
        hidden = true;
        vm.HiddenWindowsChanged();
        await vm.InstallAsync();
        Check(vm.HasHiddenWindows && vm.IsReady && hidden && installs == 0, "newly hidden windows block installation");
        hidden = false;
        vm.HiddenWindowsChanged();
        Check(!vm.HasHiddenWindows && installs == 0 && vm.IsReady, "restoring windows does not force an update");
        await vm.InstallAsync();
        Check(installs == 1 && !vm.IsReady && !vm.IsBusy && handedOff != null, "explicit install hands off verified files");
        vm.Dispose();
        Check(Directory.Exists(handedOff), "successful handoff leaves staging for the updater");
    }

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
        Console.WriteLine("PASS update model: " + name);
    }

    private sealed class Handler(Func<string, CancellationToken, Task<HttpResponseMessage>> serve) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            serve(request.RequestUri!.Segments[^1], token);
    }
}
