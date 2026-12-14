using System.Text.Json;

namespace OpenFocusBridge.Core;

/// <summary>%LOCALAPPDATA%\OpenFocusBridge\settings.json に保存する前回の選択。</summary>
public sealed class AppSettings
{
    public string MethodId { get; set; } = StackOptions.DefaultMethodId;
    public string FormatId { get; set; } = StackOptions.DefaultFormatId;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenFocusBridge", "settings.json");

    public static AppSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (File.Exists(path))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Json);
                if (s != null) { s.Normalize(); return s; }
            }
        }
        catch { }
        return new AppSettings();
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>知らない値を既定値へ戻す。</summary>
    public void Normalize()
    {
        MethodId = StackOptions.MethodOrDefault(MethodId).Id;
        FormatId = StackOptions.FormatOrDefault(FormatId).Id;
    }
}
