using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using static TrayHider.Services.Updates.UpdateInstaller;

namespace TrayHider.Services.Updates;

// 进程交接分为准备、授权、启动确认。只有原实例能判断此刻是否可以放弃窗口所有权。
internal static class UpdateHandoff
{
    private const string Applying = @"Global\TrayHider.Updating.v1";
    private const string Worker = "--apply-update";
    private const string Restart = "--update-start";
    private const string Reverted = "--update-rollback";
    private static string Signal(string id, string kind) => $@"Local\TrayHider.{id}.{kind}";

    internal static async Task<bool> BeginAsync(string stage, UpdateOffer offer, Func<bool> tryFreeze, Action unfreeze)
    {
        var build = UpdateBuild.Current;
        string id = VerifyDirectory(stage);
        if (!build.SupportsUpdates || !SamePath(Path.Combine(stage, "..", AppName), build.Executable))
            throw new InvalidDataException();
        using var ready = NewSignal(Signal(id, "ready"));
        using var commit = NewSignal(Signal(id, "commit"));
        using var abort = NewSignal(Signal(id, "abort"));
        using var received = NewSignal(Signal(id, "received"));
        string copy = Path.Combine(stage, AppName);
        using var worker = await Task.Run(() =>
        {
            File.Copy(build.Executable, copy);
            using var locked = File.OpenRead(copy);
            MatchCopy(build.Executable, locked);
            return Launch(copy, Worker, Environment.ProcessId.ToString(), offer.Version);
        });
        bool armed = false;
        try
        {
            bool prepared = await Task.Run(() =>
            {
                var timeout = Stopwatch.StartNew();
                while (!ready.WaitOne(100))
                    if (worker.HasExited || timeout.Elapsed.TotalSeconds > 60) return false;
                return !worker.HasExited;
            });
            if (!prepared) throw new IOException("Update preparation failed.");
            // 下面在原 UI 线程同步执行，禁止在检查到授权之间 await 或泵消息。
            if (!tryFreeze()) return false;
            try
            {
                commit.Set();
                if (!received.WaitOne(2000) || worker.HasExited)
                    throw new IOException("Update helper did not acknowledge.");
                return armed = true;
            }
            catch { unfreeze(); throw; }
        }
        finally
        {
            if (!armed)
            {
                abort.Set();
                await Task.Run(() => worker.WaitForExit(5000));
                File.Delete(copy);
                File.Delete(Path.Combine(stage, NextName));
            }
        }
    }

    private static EventWaitHandle NewSignal(string name)
    {
        var handle = new EventWaitHandle(false, EventResetMode.ManualReset, name, out bool created);
        if (created) return handle;
        handle.Dispose();
        throw new IOException("Update already running.");
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    internal static bool HandleStartup(string[] args, out bool restarted, out bool rolledBack, out int exitCode)
    {
        restarted = rolledBack = false;
        exitCode = 0;
        try
        {
            if (args is [Worker, var pid, var version])
            {
                exitCode = Apply(int.Parse(pid), version);
                return true;
            }
            if (args is [Restart or Reverted, var token, _] && Guid.TryParseExact(token, "N", out _))
            {
                restarted = true;
                rolledBack = args[0] == Reverted;
                return false;
            }
            if (EventWaitHandle.TryOpenExisting(Applying, out var gate))
            {
                gate.Dispose();
                return true;
            }
        }
        catch (Exception)
        {
            // 异常的辅助进程参数或正在交接的跨权限实例，不能唤起主界面。
            exitCode = 1;
            return true;
        }
        return false;
    }

    private static int Apply(int parentId, string version)
    {
        var build = UpdateBuild.Current;
        if (!build.SupportsUpdates) return 1;
        string stage = Path.GetDirectoryName(build.Executable)!;
        string id = VerifyDirectory(stage);
        string target = Path.GetFullPath(Path.Combine(stage, "..", AppName));
        using var parent = Process.GetProcessById(parentId);
        if (parent.MainModule?.FileName is not { } path || !SamePath(target, path)) return 1;
        using var ready = EventWaitHandle.OpenExisting(Signal(id, "ready"));
        using var commit = EventWaitHandle.OpenExisting(Signal(id, "commit"));
        using var abort = EventWaitHandle.OpenExisting(Signal(id, "abort"));
        using var received = EventWaitHandle.OpenExisting(Signal(id, "received"));
        using var gate = NewSignal(Applying);
        using var healthy = NewSignal(Signal(id, "healthy"));
        using (var copy = File.OpenRead(build.Executable)) MatchCopy(target, copy);
        byte[] expected = VerifyAndExtract(stage, build, version);
        string backup = Path.Combine(stage, BackupName);
        if (Path.Exists(backup)) return 1;
        ready.Set();
        if (WaitHandle.WaitAny([commit, abort], 60000) != 0) return 2;
        received.Set();
        var deadline = Stopwatch.StartNew();
        while (!parent.WaitForExit(100))
            if (abort.WaitOne(0) || deadline.Elapsed.TotalSeconds > 60) return 2;
        if (abort.WaitOne(0)) return 2;

        try
        {
            RetryFileOperation(() => File.Replace(Path.Combine(stage, NextName), target, backup));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RestartPrevious();
            return 3;
        }

        // 等待原程序退出时文件可能变化，启动前锁定目标并与解压时的摘要比对。
        Process? child = null;
        try
        {
            using var locked = File.OpenRead(target);
            if (SHA256.HashData(locked).SequenceEqual(expected))
                child = Launch(target, Restart, id, Environment.ProcessId.ToString());
        }
        catch (Exception) { /* 无法启动则回退 */ }

        if (child != null)
        {
            using (child)
            {
                var timer = Stopwatch.StartNew();
                while (!healthy.WaitOne(100))
                {
                    if (child.HasExited) break;
                    // 不强杀仍在运行的应用，保留 previous.bak 供手动恢复。
                    if (timer.Elapsed.TotalSeconds > 60) return 4;
                }
                if (healthy.WaitOne(0)) return 0;
            }
        }
        RestartPrevious();
        return 5;

        void RestartPrevious()
        {
            RetryFileOperation(() =>
            {
                if (File.Exists(backup))
                {
                    using (var original = File.OpenRead(backup)) MatchCopy(build.Executable, original);
                    if (File.Exists(target)) File.Replace(backup, target, null);
                    else File.Move(backup, target);
                }
                using var locked = File.OpenRead(target);
                MatchCopy(build.Executable, locked);
                using var previous = Launch(target, Reverted, id, Environment.ProcessId.ToString());
            });
        }
    }

    private static void RetryFileOperation(Action action)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { action(); return; }
            catch (Exception ex) when (attempt < 8 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(250);
            }
        }
    }

    internal static async Task ConfirmStartupAsync(string[] args)
    {
        try
        {
            if (args is not [Restart or Reverted, var id, var pid] ||
                !Guid.TryParseExact(id, "N", out _) || !int.TryParse(pid, out int workerId)) return;
            var stage = Path.Combine(Path.GetDirectoryName(UpdateBuild.Current.Executable)!, Prefix + id);
            VerifyDirectory(stage);
            // 首帧已成功渲染，后续用户主动退出不能被误判为启动失败。
            if (args[0] == Restart)
            {
                using var healthy = EventWaitHandle.OpenExisting(Signal(id, "healthy"));
                healthy.Set();
            }
            await Task.Run(() =>
            {
                try
                {
                    using var worker = Process.GetProcessById(workerId);
                    if (!worker.HasExited && !worker.WaitForExit(10000)) return;
                }
                catch (ArgumentException) { /* 已退出 */ }
                Cleanup(stage, removeBackup: args[0] == Restart);
            });
        }
        catch (Exception) { /* 清理失败不影响新实例，保留备份。 */ }
    }
}
