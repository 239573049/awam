using System;
using System.Globalization;

namespace Awam.Core;

/// <summary>
/// Persistent per-executable startup rule (priority and/or efficiency mode). Matching is by lowercase executable name,
/// so it remains valid when the executable moves or the process restarts. Serialized in preferences.txt as
/// <c>rule=chrome.exe|128|1</c>.
/// </summary>
public sealed record ProcessRule(string ImageName, uint? PriorityClass, bool? EfficiencyMode)
{
    public string NormalizedImage => NormalizeImage(ImageName);
    public bool IsEmpty => PriorityClass is null && EfficiencyMode is null && string.IsNullOrEmpty(NormalizedImage);

    public static string NormalizeImage(string? imageName)
    {
        if (string.IsNullOrWhiteSpace(imageName)) return string.Empty;
        string name = imageName.Trim().Trim('"');
        int slash = Math.Max(name.LastIndexOf('\\'), name.LastIndexOf('/'));
        if (slash >= 0 && slash + 1 < name.Length) name = name[(slash + 1)..];
        name = name.ToLowerInvariant();
        if (name.Length == 0) return string.Empty;
        if (!name.EndsWith(".exe", StringComparison.Ordinal)) name += ".exe";
        return name;
    }

    public static string ImageKey(in ProcessInfo process)
    {
        string exe = string.IsNullOrWhiteSpace(process.Meta.ExeName) ? process.Name : process.Meta.ExeName;
        return NormalizeImage(exe);
    }

    public bool Matches(in ProcessInfo process) =>
        !string.IsNullOrEmpty(NormalizedImage) &&
        string.Equals(NormalizedImage, ImageKey(process), StringComparison.Ordinal);

    public string Serialize() =>
        NormalizedImage + "|" +
        (PriorityClass is uint p ? p.ToString(CultureInfo.InvariantCulture) : "") + "|" +
        (EfficiencyMode is bool e ? (e ? "1" : "0") : "");

    public static bool TryParse(string? text, out ProcessRule? rule)
    {
        rule = null;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string[] parts = text.Split('|');
        if (parts.Length != 3) return false;
        string image = NormalizeImage(parts[0]);
        if (image.Length == 0) return false;
        uint? priority = uint.TryParse(parts[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out uint p) && p != 0 ? p : null;
        bool? eco = parts[2].Trim() switch { "1" => true, "0" => false, _ => null };
        if (priority is null && eco is null) return false;
        rule = new ProcessRule(image, priority, eco);
        return true;
    }
}
