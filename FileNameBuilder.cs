using System.Text;

namespace SoloScreen;

/// <summary>按模式串生成文件名（不含扩展名）。</summary>
internal static class FileNameBuilder
{
    public const string DefaultPattern = "$YYYY-$MM-$DD-$hh-$mm-$ss-$fff";

    public static string Build(string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) pattern = DefaultPattern;

        var now = DateTime.Now;
        var name = pattern
            .Replace("$YYYY", now.ToString("yyyy"))
            .Replace("$fff", now.ToString("fff"))
            .Replace("$MM", now.ToString("MM"))
            .Replace("$DD", now.ToString("dd"))
            .Replace("$hh", now.ToString("HH"))
            .Replace("$mm", now.ToString("mm"))
            .Replace("$ss", now.ToString("ss"));

        // 非法字符替换为 '-'
        foreach (var c in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(c, '-');
        }

        return name.Length == 0 ? now.ToString("yyyy-MM-dd-HH-mm-ss-fff") : name;
    }

    /// <summary>子文件夹名允许的最大长度，避免标题过长导致完整路径超限。</summary>
    private const int MaxFolderNameLength = 80;

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>
    /// 把任意窗口标题清洗为合法的 Windows 文件夹名。
    /// 非法字符替换为 '-'，去掉首尾空白和末尾的点/空格，限制长度；
    /// 清洗后为空（或全是无法作为文件夹名的字符）时返回空字符串，调用方应回退到不建子文件夹。
    /// </summary>
    public static string BuildFolderName(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return string.Empty;

        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(title.Length);
        foreach (char c in title)
        {
            if (char.IsControl(c) || Array.IndexOf(invalid, c) >= 0) sb.Append('-');
            else sb.Append(c);
        }

        string name = sb.ToString().Trim().TrimEnd('.', ' ');
        if (name.Length > MaxFolderNameLength)
            name = name[..MaxFolderNameLength].TrimEnd('.', ' ');

        if (name.Length == 0) return string.Empty;

        // "CON"、"NUL.txt" 等保留设备名不能直接作文件夹名，加前缀规避
        int dot = name.IndexOf('.');
        string stem = (dot >= 0 ? name[..dot] : name).TrimEnd(' ');
        if (ReservedDeviceNames.Contains(stem)) name = "_" + name;

        return name;
    }
}
