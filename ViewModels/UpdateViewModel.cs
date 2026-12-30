using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using TrayHider.Services;
using TrayHider.Services.Updates;

namespace TrayHider.ViewModels;

internal sealed class UpdateViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly AppConfig _config;
    private readonly Func<bool> _hasHiddenWindows;
    private readonly Func<string, UpdateOffer, Task<bool>> _install;
    private readonly UpdateBuild _build;
    private readonly Func<HttpClient> _clientFactory;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _operation;
    private UpdateOffer? _offer;
    private string? _directory;
    private string? _partial;
    private bool _downloading, _installing, _later, _disposed;
    private string _message;

    internal UpdateViewModel(AppConfig config, Func<bool> hasHiddenWindows,
        Func<string, UpdateOffer, Task<bool>> install, UpdateBuild? build = null, Func<HttpClient>? clientFactory = null)
    {
        _config = config;
        _hasHiddenWindows = hasHiddenWindows;
        _install = install;
        _build = build ?? UpdateBuild.Current;
        _clientFactory = clientFactory ?? CreateClient;
        _message = _build.SupportsUpdates ? "Idle" : "Unsupported";
        Loc.LanguageChanged += LanguageChanged;
    }

    public string CurrentVersion => "v" + _build.Version;
    public string Flavor => _build.Flavor;
    public string AvailableVersion => _offer == null ? "" : "v" + _offer.Version;
    public string Notes => _offer?.Notes ?? "";
    public string Status => Loc.T("UpdateStatus." + _message);
    public string SizeText => _offer == null ? "" : $"{_offer.Size / 1048576.0:0.##} MB";
    public int Progress { get; private set; }
    public bool SupportsUpdates => _build.SupportsUpdates;
    public bool HasUpdate => _offer != null;
    public bool ShowBadge => HasUpdate && !_later;
    public bool IsBusy => _operation != null || _installing || _downloading;
    public bool IsDownloading => _downloading;
    public bool IsReady => _directory != null;
    public bool IsChecking => _operation != null && !_downloading;
    public bool HasHiddenWindows => _hasHiddenWindows();

    public bool AutoCheck
    {
        get => _config.AutoCheckUpdates;
        set
        {
            if (value == AutoCheck) return;
            _config.AutoCheckUpdates = value;
            _config.Save();
            Changed();
        }
    }

    public bool IncludePrerelease
    {
        get => _config.IncludePrereleaseUpdates;
        set
        {
            if (value == IncludePrerelease || IsBusy) return;
            _config.IncludePrereleaseUpdates = value;
            _config.Save();
            if (!value && _offer?.Version.Contains("-beta.") == true) Discard();
            if (!HasUpdate && _build.SupportsUpdates) _message = "Idle";
            Changed();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed(string? property = null) => PropertyChanged?.Invoke(this, new(property));
    private void LanguageChanged(object? sender, EventArgs args) => Changed(nameof(Status));
    internal void HiddenWindowsChanged() => Changed(nameof(HasHiddenWindows));

    private static HttpClient CreateClient() => new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    }) { Timeout = Timeout.InfiniteTimeSpan };

    private UpdateFeed Feed(HttpClient client) => new(client, _build.PublicKey, Flavor, _build.Version);

    internal bool CheckDue(long now) => _build.SupportsUpdates && AutoCheck && !IsBusy && !HasUpdate
        && (_config.LastUpdateCheckUtc <= now - 86400 || _config.LastUpdateCheckUtc > now);

    internal async Task StartAsync(bool rolledBack)
    {
        if (rolledBack)
        {
            _message = "Rollback";
            Changed();
            return;
        }
        if (!CheckDue(DateTimeOffset.UtcNow.ToUnixTimeSeconds())) return;
        try { await Task.Delay(TimeSpan.FromSeconds(45), _lifetime.Token); }
        catch (OperationCanceledException) { return; }
        if (!_disposed && CheckDue(DateTimeOffset.UtcNow.ToUnixTimeSeconds())) await CheckAsync(automatic: true);
    }

    public Task CheckAsync() => CheckAsync(automatic: false);

    internal async Task CheckAsync(bool automatic)
    {
        if (_disposed || IsBusy || HasUpdate || !_build.SupportsUpdates) return;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _operation = operation;
        _config.LastUpdateCheckUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        _config.Save();
        _message = "Checking";
        Changed();
        try
        {
            using var client = _clientFactory();
            var offer = await Feed(client).CheckAsync(IncludePrerelease, operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            bool skipped = automatic && offer != null && offer.Version == _config.SkippedUpdateVersion;
            _offer = skipped ? null : offer;
            _later = false;
            _message = offer == null ? "Current" : skipped ? "Skipped" : "Available";
        }
        catch (Exception ex) { _message = Failure(ex, "CheckFailed"); }
        finally { _operation = null; Changed(); }
    }

    public async Task DownloadAsync()
    {
        if (_disposed || IsBusy || IsReady || _offer is not { } offer) return;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _operation = operation;
        _downloading = true;
        _later = false;
        Progress = 0;
        _message = "Downloading";
        Changed();
        try
        {
            using var client = _clientFactory();
            var progress = new Progress<int>(p =>
            {
                if (_operation != operation) return;
                Progress = p;
                Changed(nameof(Progress));
            });
            _partial = UpdateInstaller.CreateStage(_build, offer);
            await Feed(client).DownloadAsync(offer, Path.Combine(_partial, "payload.zip"), progress, operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            _directory = _partial;
            Progress = 100;
            _message = "Ready";
        }
        catch (Exception ex)
        {
            if (_partial != null) UpdateInstaller.Cleanup(_partial);
            _message = operation.IsCancellationRequested ? "Cancelled" : Failure(ex, "DownloadFailed");
        }
        finally { _partial = null; _downloading = false; _operation = null; Changed(); }
    }

    public void Cancel()
    {
        if (IsDownloading) _operation?.Cancel();
    }

    public async Task InstallAsync()
    {
        if (_disposed || IsBusy || _directory is not { } directory || _offer is not { } offer) return;
        if (HasHiddenWindows) { HiddenWindowsChanged(); return; }
        _installing = true;
        _message = "Preparing";
        Changed();
        try
        {
            if (await _install(directory, offer))
                _directory = null; // 由更新进程和新实例负责清理
            else
                _message = HasHiddenWindows ? "Ready" : "Busy";
        }
        catch (Exception ex)
        {
            UpdateInstaller.Cleanup(directory);
            _directory = null;
            _message = Failure(ex, "InstallFailed");
        }
        finally { _installing = false; Changed(); }
    }

    public void Later()
    {
        if (!HasUpdate || IsBusy) return;
        _later = true;
        _message = IsReady ? "ReadyLater" : "Later";
        Changed();
    }

    public void Skip()
    {
        if (_offer == null || IsBusy) return;
        _config.SkippedUpdateVersion = _offer.Version;
        _config.Save();
        Discard();
        _message = "Skipped";
        Changed();
    }

    private static string Failure(Exception error, string fallback) => error switch
    {
        InvalidDataException or CryptographicException => "Untrusted",
        UnauthorizedAccessException => "Access",
        _ => fallback
    };

    private void Discard()
    {
        if (_directory != null) UpdateInstaller.Cleanup(_directory);
        _directory = null;
        _offer = null;
        _later = false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Loc.LanguageChanged -= LanguageChanged;
        _lifetime.Cancel();
        _lifetime.Dispose();
        if (_partial != null) UpdateInstaller.Cleanup(_partial);
        if (!_installing) Discard();
    }
}
