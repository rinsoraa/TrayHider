using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TrayHider.Services.Updates;

internal sealed record UpdateOffer(string Version, string Notes, string Flavor, string FileName,
    long Size, string Sha256, byte[] Manifest, byte[] Signature);

internal static class UpdateManifest
{
    internal const int MaxManifestBytes = 64 * 1024;
    internal const int MaxSignatureBytes = 256;
    private const long MaxPackageBytes = 256 * 1024 * 1024;

    // 检查更新、下载和安装前复用同一验证逻辑。签名覆盖原始 UTF-8 字节，不能重新序列化后验签。
    public static UpdateOffer Verify(byte[] manifest, byte[] signature, string publicKey, string flavor,
        string currentVersion, bool includePrerelease)
    {
        if (manifest.Length is 0 or > MaxManifestBytes || signature.Length is 0 or > MaxSignatureBytes ||
            flavor is not ("Lite" or "Portable") || !ReleaseVersion.TryParse(currentVersion, out var current))
            throw new InvalidDataException("Invalid update parameters.");

        try
        {
            byte[] key = Convert.FromBase64String(publicKey);
            byte[] sig = Convert.FromBase64String(Encoding.ASCII.GetString(signature));
            using var signer = ECDsa.Create();
            signer.ImportSubjectPublicKeyInfo(key, out int read);
            if (read != key.Length || signer.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value ||
                sig.Length != 64 || !signer.VerifyData(manifest, sig, HashAlgorithmName.SHA256,
                    DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
                throw new CryptographicException("Update signature verification failed.");

            using var document = JsonDocument.Parse(manifest, new JsonDocumentOptions { MaxDepth = 4 });
            var root = document.RootElement;
            RequireFields(root, "version", "channel", "notes", "assets");
            var version = Text(root, "version");
            if (!ReleaseVersion.TryParse(version, out var candidate) || candidate.CompareTo(current) <= 0 ||
                (candidate.IsBeta && !includePrerelease) || Text(root, "channel") != (candidate.IsBeta ? "beta" : "stable"))
                throw new InvalidDataException("Unexpected update version or channel.");

            var assets = root.GetProperty("assets");
            RequireFields(assets, "lite", "portable");
            var lite = ReadAsset(assets.GetProperty("lite"), version, "Lite");
            var portable = ReadAsset(assets.GetProperty("portable"), version, "Portable");
            var asset = flavor == "Lite" ? lite : portable;
            return new(version, Text(root, "notes"), flavor, asset.File, asset.Size, asset.Hash, manifest, signature);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException("Malformed update metadata.", ex);
        }
    }

    private static (string File, long Size, string Hash) ReadAsset(JsonElement asset, string version, string flavor)
    {
        RequireFields(asset, "file", "size", "sha256");
        var file = Text(asset, "file");
        var hash = Text(asset, "sha256");
        if (file != $"TrayHider-{version}-{flavor}-win-x64.zip" ||
            !asset.GetProperty("size").TryGetInt64(out long size) || size is <= 0 or > MaxPackageBytes ||
            hash.Length != 64 || !hash.All(char.IsAsciiHexDigitLower))
            throw new InvalidDataException("Invalid update asset.");
        return (file, size, hash);
    }

    private static string Text(JsonElement obj, string field) =>
        obj.GetProperty(field).GetString() ?? throw new InvalidDataException($"Missing {field}.");

    private static void RequireFields(JsonElement obj, params string[] fields)
    {
        // 必需字段全部存在且个数一致，同时拒绝重复字段。
        if (obj.ValueKind != JsonValueKind.Object || obj.EnumerateObject().Count() != fields.Length ||
            fields.Any(name => !obj.TryGetProperty(name, out _)))
            throw new InvalidDataException("Unexpected update manifest fields.");
    }
}
