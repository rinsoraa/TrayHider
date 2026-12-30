using System.IO;
using System.Reflection;

namespace TrayHider.Services.Updates;

internal sealed record UpdateBuild(string Version, string Flavor, string PublicKey, string Executable)
{
    internal static UpdateBuild Current { get; } = Read();

    internal bool SupportsUpdates => Flavor is "Lite" or "Portable" && PublicKey.Length > 0
        && Path.GetFileName(Executable).Equals("TrayHider.exe", StringComparison.OrdinalIgnoreCase);

    private static UpdateBuild Read()
    {
        var assembly = typeof(UpdateBuild).Assembly;
        string Metadata(string key) => assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(x => x.Key == key)?.Value ?? "";
        string version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion.Split('+')[0] ?? "0.0.0";
        var flavor = Metadata("UpdateFlavor");
        // 只启用随发布配置生成的单文件，不替换开发目录里的 apphost。
#pragma warning disable IL3000 // 单文件发布的程序集 Location 为空，正是这里要判断的条件。
        if (assembly.Location.Length != 0) flavor = "";
#pragma warning restore IL3000
        return new(version, flavor is "Lite" or "Portable" ? flavor : "Dev", Metadata("UpdatePublicKey"),
            Environment.ProcessPath ?? "");
    }
}
