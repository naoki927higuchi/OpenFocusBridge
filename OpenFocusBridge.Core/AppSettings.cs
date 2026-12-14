using System.Text.Json;

namespace OpenFocusBridge.Core;

/// <summary>%LOCALAPPDATA%\OpenFocusBridge\settings.json に保存する前回の選択と設定。</summary>
public sealed class AppSettings
{
    /// <summary>OpenFocusの既定の場所（PATHは通っていない）。</summary>
    public const string DefaultOpenFocusPath = @"C:\Program Files\OpenFocus\OpenFocus.exe";

    public string MethodId { get; set; } = StackOptions.DefaultMethodId;
    public string FormatId { get; set; } = StackOptions.DefaultFormatId;
    public string AlignmentId { get; set; } = StackOptions.DefaultAlignmentId;

    /// <summary>終了時に、受け取ったファイル（Capture Oneが書き出した中間ファイル）を削除する。</summary>
    public bool DeleteIntermediates { get; set; } = true;

    /// <summary>OpenFocus.exe の場所。</summary>
    public string OpenFocusPath { get; set; } = DefaultOpenFocusPath;

    /// <summary>画面の言語（"ja" / "en"）。未設定なら null（Windowsの表示言語で決める）。</summary>
    public string? Language { get; set; }

    /// <summary>画面の位置と大きさ（通常の状態のもの）。未記録なら null。</summary>
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public bool WindowMaximized { get; set; }

    /// <summary>一覧の列幅（左の列から順）。未記録なら null。</summary>
    public List<double>? ColumnWidths { get; set; }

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

    /// <summary>知らない値・空の値を既定値へ戻す。</summary>
    public void Normalize()
    {
        MethodId = StackOptions.MethodOrDefault(MethodId).Id;
        FormatId = StackOptions.FormatOrDefault(FormatId).Id;
        AlignmentId = StackOptions.AlignmentOrDefault(AlignmentId).Id;
        if (string.IsNullOrWhiteSpace(OpenFocusPath)) OpenFocusPath = DefaultOpenFocusPath;
        if (Language is not (Lang.Japanese or Lang.English)) Language = null;
        static bool Bad(double? v) => v is { } d && (double.IsNaN(d) || double.IsInfinity(d));
        if (Bad(WindowLeft) || Bad(WindowTop) || Bad(WindowWidth) || Bad(WindowHeight) || WindowWidth <= 0 || WindowHeight <= 0)
            WindowLeft = WindowTop = WindowWidth = WindowHeight = null;
        if (ColumnWidths != null && ColumnWidths.Any(w => double.IsNaN(w) || double.IsInfinity(w) || w < 0 || w > 5000)) ColumnWidths = null;
    }
}
