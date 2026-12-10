using System.IO;
using Microsoft.Win32;

namespace TrayHider.Interop;

/// <summary>
/// Windows 11 托盘图标读取器。
///
/// 背景（经本机实测确认）：
///   Windows 11 的任务栏已改为 XAML 实现，承载托盘图标的
///   ToolbarWindow32 窗口被微软移除。传统 TB_GETBUTTON 方案已失效。
///
/// 数据源：
///   HKCU\Control Panel\NotifyIconSettings
///   每个子键代表一个注册过的托盘图标，含 ExecutablePath / UID / IconGuid /
///   InitialTooltip / IconSnapshot / IsPromoted。
///
/// 说明：本类只负责"读取"枚举数据。真正的隐藏/显示由 TrayIconController
/// 通过 Shell_NotifyIcon 的 NIF_STATE/NIS_HIDDEN 完成（跨进程、立即生效，且保留程序自己的回调）。
/// </summary>
internal sealed class TrayIconReader(string registryPath = TrayIconReader.RegistryPath)
{
    internal const string RegistryPath = @"Control Panel\NotifyIconSettings";

    /// <summary>读取全部注册过的托盘图标条目。默认不读取 IconSnapshot，避免高频大对象分配。</summary>
    public bool TryReadAll(out IReadOnlyList<TrayIconEntry> entries, out string error, bool requireIdentity = false)
    {
        var results = new List<TrayIconEntry>();
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(registryPath) ?? throw new IOException(registryPath);
            var subKeys = root.GetSubKeyNames();

            foreach (var subKeyName in subKeys)
            {
                using var key = root.OpenSubKey(subKeyName) ?? throw new IOException(root.Name + @"\" + subKeyName);

                var rawPath = key.GetValue("ExecutablePath") as string;
                var resolved = ResolveExecutablePath(rawPath ?? string.Empty);
                if (string.IsNullOrEmpty(resolved))
                {
                    if (requireIdentity) throw new InvalidDataException(key.Name + @"\ExecutablePath");
                    continue;
                }

                var entry = new TrayIconEntry
                {
                    SubKeyName = subKeyName,
                    ExecutablePath = resolved,
                    Uid = ReadUid(key),
                    ToolTip = key.GetValue("InitialTooltip") as string ?? string.Empty,
                    Publisher = key.GetValue("Publisher") as string ?? string.Empty,
                    IconGuid = key.GetValue("IconGuid") as string ?? string.Empty
                };
                if (requireIdentity && !TrayIconController.TryCreateIdentity(entry.Uid, entry.IconGuid, out _))
                    throw new InvalidDataException(key.Name + @"\UID / IconGuid");

                var promoted = key.GetValue("IsPromoted");
                entry.IsPromoted = promoted == null ? null : Convert.ToInt32(promoted) != 0;

                results.Add(entry);
            }
            if (requireIdentity && !subKeys.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(root.GetSubKeyNames()))
                throw new IOException(root.Name);
            entries = results;
            error = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            entries = Array.Empty<TrayIconEntry>();
            error = ex.Message;
            return false;
        }
    }

    internal bool MatchesCurrentRegistration(TrayIconEntry backup, TrayIconIdentity expected, bool requireUniqueUidName = false)
    {
        using var root = Registry.CurrentUser.OpenSubKey(registryPath);
        using var key = root?.OpenSubKey(backup.SubKeyName);
        if (key == null) return false;
        var path = ResolveExecutablePath(key.GetValue("ExecutablePath") as string ?? string.Empty);
        if (!string.Equals(path, backup.ExecutablePath, StringComparison.OrdinalIgnoreCase)) return false;
        if (!TrayIconController.TryCreateIdentity(ReadUid(key), key.GetValue("IconGuid") as string, out var current)
            || current != expected) return false;

        // Multiple rows may describe one live icon. Permit only aliases of the same executable;
        // a competing executable with the same identifier is still ambiguous.
        if (expected.Guid.HasValue || requireUniqueUidName)
        {
            var stem = Path.GetFileNameWithoutExtension(path);
            foreach (var name in root!.GetSubKeyNames())
            {
                if (string.Equals(name, backup.SubKeyName, StringComparison.OrdinalIgnoreCase)) continue;
                using var other = root.OpenSubKey(name);
                if (other is null) return false;
                var otherGuid = other.GetValue("IconGuid") as string;
                if (expected.Guid is { } guid)
                {
                    if (Guid.TryParse(otherGuid, out var parsed) && parsed == guid &&
                        !ExecutableFileIdentity.Matches(path, ResolveExecutablePath(other.GetValue("ExecutablePath") as string ?? "")))
                        return false;
                }
                else if (string.Equals(stem, Path.GetFileNameWithoutExtension(other.GetValue("ExecutablePath") as string),
                    StringComparison.OrdinalIgnoreCase) &&
                    TrayIconController.TryCreateIdentity(ReadUid(other), otherGuid, out var otherIdentity) &&
                    otherIdentity == expected &&
                    !ExecutableFileIdentity.Matches(path, ResolveExecutablePath(other.GetValue("ExecutablePath") as string ?? "")))
                    return false;
            }
        }
        return true;
    }

    /// <summary>读取 UID（NOTIFYICONDATA 的 uID 标识）。</summary>
    private static uint? ReadUid(RegistryKey key)
    {
        var value = key.GetValue("UID");
        return value switch { null => null, int dword => unchecked((uint)dword), _ => Convert.ToUInt32(value) };
    }

    /// <summary>仅在首次隐藏、恢复或需要图标兜底时读取 IconSnapshot。</summary>
    public static byte[]? ReadIconSnapshot(string subKeyName)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"{RegistryPath}\{subKeyName}");
            return key == null ? null : ReadIconSnapshot(key);
        }
        catch
        {
            return null;
        }
    }

    private static byte[]? ReadIconSnapshot(RegistryKey key)
        => key.GetValue("IconSnapshot") as byte[];

    /// <summary>
    /// 解析可执行路径。注册表中可能存的是形如
    /// {6D809377-6AF0-444B-8957-A3773F02200E}\Microsoft OneDrive\OneDrive.exe
    /// 的已知文件夹 GUID 形式，需要还原成真实路径。
    /// </summary>
    internal static string ResolveExecutablePath(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;

        var path = raw.Trim();

        if (path.StartsWith("{"))
        {
            var end = path.IndexOf('}');
            if (end > 0)
            {
                var guid = path[..(end + 1)];
                var rest = path[(end + 1)..].TrimStart('\\');

                var baseDir = KnownFolderMap.Resolve(guid);
                if (baseDir != null)
                {
                    path = Path.Combine(baseDir, rest);
                }
            }
        }

        path = Environment.ExpandEnvironmentVariables(path);

        // 无法解析的 GUID 路径直接放弃，避免产生无效条目
        if (path.StartsWith("{")) return string.Empty;

        return path;
    }
}

// 说明：TrayIconEntry / TrayHideMode 已迁到 Models\TrayIconEntry.cs
// （那里是本软件"隐藏状态模型"的唯一出处；命名空间仍是 TrayHider.Interop，
//   因此 AppConfig 等既有引用无需改动）。

/// <summary>已知文件夹 GUID → 真实路径。</summary>
internal static class KnownFolderMap
{
    private static readonly Dictionary<string, Environment.SpecialFolder> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["{6D809377-6AF0-444B-8957-A3773F02200E}"] = Environment.SpecialFolder.ProgramFiles,      // ProgramFilesX64
        ["{905E63B6-C1BF-494E-B29C-65B732D3D21A}"] = Environment.SpecialFolder.ProgramFiles,      // ProgramFiles
        ["{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}"] = Environment.SpecialFolder.ProgramFilesX86,  // ProgramFilesX86
        ["{F38BF404-1D43-42F2-9305-67DE0B28FC23}"] = Environment.SpecialFolder.Windows,
        ["{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}"] = Environment.SpecialFolder.System,           // System32
        ["{D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27}"] = Environment.SpecialFolder.SystemX86,        // SysWOW64
        ["{A77F5D77-2E2B-44C3-A6A2-ABA601054A51}"] = Environment.SpecialFolder.Programs,         // Programs（开始菜单）
        ["{DE974D24-D9C6-4D3E-BF91-F4455120B917}"] = Environment.SpecialFolder.CommonProgramFilesX86 // ProgramFilesCommonX86
    };

    private static readonly Dictionary<string, string> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static string? Resolve(string guid)
    {
        if (Cache.TryGetValue(guid, out var cached)) return cached;

        string? result = null;
        if (Map.TryGetValue(guid, out var folder))
        {
            try
            {
                var path = Environment.GetFolderPath(folder);
                if (!string.IsNullOrEmpty(path)) result = path;
            }
            catch
            {
                // 忽略
            }
        }

        if (result != null) Cache[guid] = result;
        return result;
    }
}
