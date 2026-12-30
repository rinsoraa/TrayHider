using System.Globalization;

namespace TrayHider.Services.Updates;

/// <summary>仅接受发布脚本支持的 X.Y.Z 和 X.Y.Z-beta.N，正式版高于同版本的所有测试版。</summary>
internal readonly record struct ReleaseVersion(int Major, int Minor, int Patch, int? Beta)
    : IComparable<ReleaseVersion>
{
    public bool IsBeta => Beta.HasValue;

    public static bool TryParse(string? text, out ReleaseVersion version)
    {
        version = default;
        if (string.IsNullOrEmpty(text) || text.Length > 48) return false;
        var parts = text.Split("-beta.", StringSplitOptions.None);
        var core = parts[0].Split('.');
        if (parts.Length > 2 || core.Length != 3 || !Number(core[0], out int major) ||
            !Number(core[1], out int minor) || !Number(core[2], out int patch)) return false;
        int? beta = null;
        if (parts.Length == 2)
        {
            if (!Number(parts[1], out int n)) return false;
            beta = n;
        }
        version = new(major, minor, patch, beta);
        return true;

        static bool Number(string value, out int number) =>
            int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number) &&
            (value.Length == 1 || value[0] != '0') && value.All(char.IsAsciiDigit);
    }

    public int CompareTo(ReleaseVersion other) =>
        (Major, Minor, Patch, !IsBeta, Beta).CompareTo(
            (other.Major, other.Minor, other.Patch, !other.IsBeta, other.Beta));
}
