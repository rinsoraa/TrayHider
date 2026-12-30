using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace TrayHider.Services.Updates;

// 更新目录与主程序同卷，只处理此次创建的固定文件，绝不递归删除用户目录。
internal static class UpdateInstaller
{
    internal const string Prefix = ".TrayHider-update-";
    internal const string AppName = "TrayHider.exe";
    internal const string BackupName = "previous.bak";
    internal const string NextName = "app.new";

    internal static string CreateStage(UpdateBuild build, UpdateOffer offer)
    {
        string stage = Path.Combine(Path.GetDirectoryName(build.Executable)!, Prefix + Guid.NewGuid().ToString("N"));
        if (Directory.Exists(stage)) throw new IOException();
        Directory.CreateDirectory(stage);
        try
        {
            VerifyDirectory(stage);
            Write("update.json", offer.Manifest);
            Write("update.sig", offer.Signature);
            return stage;
        }
        catch { Cleanup(stage); throw; }

        void Write(string name, byte[] data)
        {
            using var file = new FileStream(Path.Combine(stage, name), FileMode.CreateNew, FileAccess.Write);
            file.Write(data);
        }
    }

    internal static string VerifyDirectory(string stage)
    {
        var directory = new DirectoryInfo(stage);
        if (!directory.Name.StartsWith(Prefix, StringComparison.Ordinal) ||
            !Guid.TryParseExact(directory.Name[Prefix.Length..], "N", out var id) ||
            directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Invalid staging directory.");
        return id.ToString("N");
    }

    internal static void Cleanup(string stage, bool removeBackup = false)
    {
        try
        {
            VerifyDirectory(stage);
            foreach (var name in new[] { "payload.zip", "update.json", "update.sig", NextName, AppName })
                File.Delete(Path.Combine(stage, name));
            if (removeBackup) File.Delete(Path.Combine(stage, BackupName));
            Directory.Delete(stage, recursive: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { }
    }

    internal static byte[] VerifyAndExtract(string stage, UpdateBuild build, string expectedVersion)
    {
        VerifyDirectory(stage);
        var manifest = ReadBounded("update.json", UpdateManifest.MaxManifestBytes);
        var sig = ReadBounded("update.sig", UpdateManifest.MaxSignatureBytes);
        var offer = UpdateManifest.Verify(manifest, sig, build.PublicKey, build.Flavor, build.Version,
            includePrerelease: expectedVersion.Contains("-beta.", StringComparison.Ordinal));
        if (offer.Version != expectedVersion) throw new InvalidDataException();

        // 使用同一个只读句柄验包和解压，绝不采用 ZIP 中的路径作为输出路径。
        using var package = File.OpenRead(Path.Combine(stage, "payload.zip"));
        if (package.Length != offer.Size ||
            !Convert.ToHexString(SHA256.HashData(package)).Equals(offer.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid package.");
        package.Position = 0;
        using var zip = new ZipArchive(package, ZipArchiveMode.Read);
        if (zip.Entries.Count != 1 || zip.Entries[0].FullName != AppName ||
            zip.Entries[0].Length is <= 0 or > 256L * 1024 * 1024) throw new InvalidDataException();
        var entry = zip.Entries[0];
        string path = Path.Combine(stage, NextName);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
        using (var input = entry.Open())
        {
            var buffer = new byte[64 * 1024];
            int count;
            while ((count = input.Read(buffer)) > 0)
            {
                if (output.Length + count > entry.Length) throw new InvalidDataException();
                hash.AppendData(buffer, 0, count);
                output.Write(buffer, 0, count);
            }
            if (output.Length != entry.Length) throw new InvalidDataException();
            output.Flush(flushToDisk: true);
        }
        var version = FileVersionInfo.GetVersionInfo(path);
        if (version.OriginalFilename != "TrayHider.dll" || version.ProductVersion?.Split('+')[0] != expectedVersion)
            throw new InvalidDataException("Invalid TrayHider executable.");

        return hash.GetHashAndReset();

        byte[] ReadBounded(string name, int limit)
        {
            using var file = File.OpenRead(Path.Combine(stage, name));
            if (file.Length > limit) throw new InvalidDataException();
            var bytes = new byte[file.Length];
            file.ReadExactly(bytes);
            return bytes;
        }
    }

    internal static Process Launch(string exe, params string[] args)
    {
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(exe)!
        };
        foreach (string arg in args) start.ArgumentList.Add(arg);
        return Process.Start(start) ?? throw new IOException("Could not start TrayHider.");
    }

    internal static void MatchCopy(string sourcePath, FileStream copy)
    {
        using var original = File.OpenRead(sourcePath);
        if (copy.Length != original.Length || !SHA256.HashData(copy).SequenceEqual(SHA256.HashData(original)))
            throw new InvalidDataException("Unexpected update helper.");
    }
}
