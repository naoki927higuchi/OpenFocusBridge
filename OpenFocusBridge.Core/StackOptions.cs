namespace OpenFocusBridge.Core;

/// <summary>合成方式。CLIの -m の値と対応する。</summary>
public sealed record StackMethod(string Id, string Label, string CliValue);

/// <summary>保存形式。OpenFocus CLIは出力ファイルの拡張子で形式を決める。</summary>
public sealed record OutputFormat(string Id, string Label, string Extension);

public static class StackOptions
{
    public static readonly IReadOnlyList<StackMethod> Methods =
    [
        new("A", "OpenFocus A", "openfocus_a"),
        new("B", "OpenFocus B（深度マップ）", "openfocus_b"),
        new("C", "OpenFocus C（ピラミッド）", "openfocus_c"),
    ];

    // OpenFocus 2.1.7のマニュアル「Supported Output Formats」の単一画像の形式（JPG, PNG, BMP, TIFF, WebP）。
    public static readonly IReadOnlyList<OutputFormat> Formats =
    [
        new("TIFF", "TIFF（.tif）", ".tif"),
        new("PNG", "PNG（.png）", ".png"),
        new("JPEG", "JPEG（.jpg）", ".jpg"),
        new("BMP", "BMP（.bmp）", ".bmp"),
        new("WEBP", "WebP（.webp）", ".webp"),
    ];

    public const string DefaultMethodId = "A";
    public const string DefaultFormatId = "TIFF";

    public static StackMethod MethodOrDefault(string? id) =>
        Methods.FirstOrDefault(m => m.Id == id) ?? Methods.First(m => m.Id == DefaultMethodId);

    public static OutputFormat FormatOrDefault(string? id) =>
        Formats.FirstOrDefault(f => f.Id == id) ?? Formats.First(f => f.Id == DefaultFormatId);

    /// <summary>
    /// 出力ファイルのパス案：先頭の画像と同じフォルダーに「先頭のファイル名_stack.拡張子」。
    /// 同名があれば「_stack (2)」のように番号を付ける。（命名は仮。設計.md §3）
    /// </summary>
    public static string ProposeOutputPath(string firstInput, OutputFormat format, Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;
        var dir = Path.GetDirectoryName(firstInput) ?? "";
        var stem = Path.GetFileNameWithoutExtension(firstInput) + "_stack";
        var path = Path.Combine(dir, stem + format.Extension);
        for (int n = 2; exists(path); n++)
            path = Path.Combine(dir, $"{stem} ({n}){format.Extension}");
        return path;
    }

    /// <summary>OpenFocus CLIの引数（表示・実行用）。</summary>
    public static IReadOnlyList<string> CliArguments(string inputFolder, string outputPath, StackMethod method) =>
        ["-i", inputFolder, "-o", outputPath, "-m", method.CliValue];

    /// <summary>実行予定のコマンド行（表示用）。</summary>
    public static string CommandLineForDisplay(string exePath, IEnumerable<string> args) =>
        QuoteForDisplay([exePath, .. args]);

    public static string QuoteForDisplay(IEnumerable<string> args) =>
        string.Join(" ", args.Select(a => a.Contains(' ') || a.Length == 0 ? $"\"{a}\"" : a));
}
