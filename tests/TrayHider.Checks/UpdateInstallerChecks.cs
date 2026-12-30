using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TrayHider.Services.Updates;

internal static class UpdateInstallerChecks
{
    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("TrayHider-Install-");
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var build = new UpdateBuild("0.0.1", "Portable", Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()),
            Path.Combine(root.FullName, "TrayHider.exe"));
        // 使用应用程序集的真实 Windows 版本资源作为夹具。仅解压、验证，不启动。
        string source = typeof(UpdateInstaller).Assembly.Location;
        string version = FileVersionInfo.GetVersionInfo(source).ProductVersion!.Split('+')[0];
        try
        {
            File.WriteAllText(build.Executable, "original");
            UpdateInstaller.Cleanup(root.FullName);
            Check(File.Exists(build.Executable), "cleanup rejects an unrelated directory");
            Exercise("verified image", "TrayHider.exe", valid: true);
            Exercise("zip path", "../TrayHider.exe");
            Exercise("extra files", "TrayHider.exe", extra: true);
            Exercise("post-download mutation", "TrayHider.exe", corrupt: true);
            Exercise("mismatched version resource", "TrayHider.exe", claimedVersion: "98.0.0");
            Exercise("mismatched requested version", "TrayHider.exe", request: "98.0.1");
            Check(File.ReadAllText(build.Executable) == "original", "preparation never changes the running file");

            var stage = Path.Combine(root.FullName, UpdateInstaller.Prefix + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            var backup = Path.Combine(stage, UpdateInstaller.BackupName);
            File.WriteAllText(backup, "previous");
            File.WriteAllText(Path.Combine(stage, "unrelated"), "leave alone");
            UpdateInstaller.Cleanup(stage);
            Check(File.Exists(backup), "failed update preserves backup");
            UpdateInstaller.Cleanup(stage, removeBackup: true);
            Check(!File.Exists(backup) && File.Exists(Path.Combine(stage, "unrelated")), "cleanup is non-recursive");
        }
        finally { root.Delete(recursive: true); }

        void Exercise(string name, string entry, bool valid = false, bool extra = false, bool corrupt = false,
            string? claimedVersion = null, string? request = null)
        {
            var v = claimedVersion ?? version;
            using var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                zip.CreateEntryFromFile(source, entry);
                if (extra) zip.CreateEntry("unexpected.dll");
            }
            var data = stream.ToArray();
            var hash = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
            object Asset(string flavor) => new { file = $"TrayHider-{v}-{flavor}-win-x64.zip", size = data.Length, sha256 = hash };
            var manifest = JsonSerializer.SerializeToUtf8Bytes(new
            {
                version = v, notes = name, channel = v.Contains("-beta.") ? "beta" : "stable",
                assets = new { lite = Asset("Lite"), portable = Asset("Portable") }
            });
            var sig = Encoding.ASCII.GetBytes(Convert.ToBase64String(key.SignData(manifest, HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation)));
            var offer = UpdateManifest.Verify(manifest, sig, build.PublicKey, build.Flavor, build.Version, true);
            var stage = UpdateInstaller.CreateStage(build, offer);
            if (corrupt) data[0] ^= 1;
            File.WriteAllBytes(Path.Combine(stage, "payload.zip"), data);
            try
            {
                var digest = UpdateInstaller.VerifyAndExtract(stage, build, request ?? v);
                Check(valid && digest.SequenceEqual(SHA256.HashData(File.ReadAllBytes(source))), name);
            }
            catch (InvalidDataException) when (!valid) { Check(true, $"reject {name}"); }
            finally { UpdateInstaller.Cleanup(stage); }
        }
    }

    private static void Check(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException(name);
        Console.WriteLine("PASS installer: " + name);
    }
}
