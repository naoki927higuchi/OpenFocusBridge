namespace OpenFocusBridge.Core;

/// <summary>合成方式。CLIの -m の値と対応する。</summary>
public sealed record StackMethod(string Id, string Label, string CliValue);

/// <summary>位置合わせ。CLIの -a の値と対応する。</summary>
public sealed record StackAlignment(string Id, string Label, string CliValue);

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

    // OpenFocus 2.1.7の --align, -a の選択肢。既定はECC（2026-12-14 ユーザー決定。OpenFocus自体の既定は none）。
    public static readonly IReadOnlyList<StackAlignment> Alignments =
    [
        new("none", "なし", "none"),
        new("ecc", "ECC", "ecc"),
        new("homography", "ホモグラフィ", "homography"),
        new("both", "ECC＋ホモグラフィ", "both"),
        new("openfocus", "OpenFocus", "openfocus"),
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
    public const string DefaultAlignmentId = "ecc";

    public static StackAlignment AlignmentOrDefault(string? id) =>
        Alignments.FirstOrDefault(a => a.Id == id) ?? Alignments.First(a => a.Id == DefaultAlignmentId);

    public static StackMethod MethodOrDefault(string? id) =>
        Methods.FirstOrDefault(m => m.Id == id) ?? Methods.First(m => m.Id == DefaultMethodId);

    public static OutputFormat FormatOrDefault(string? id) =>
        Formats.FirstOrDefault(f => f.Id == id) ?? Formats.First(f => f.Id == DefaultFormatId);

    /// <summary>
    /// 出力ファイルのパス：保存先フォルダーに「先頭のファイル名-末尾のファイル名_stack-年月日-時分秒.拡張子」。
    /// 同名があれば「 (2)」のように番号を付ける（設計.md §4）。
    /// </summary>
    public static string ProposeOutputPath(string folder, string firstInput, string lastInput, OutputFormat format, DateTime now,
        Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;
        var stem = Path.GetFileNameWithoutExtension(firstInput) + "-" + Path.GetFileNameWithoutExtension(lastInput)
                   + "_stack-" + now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var path = Path.Combine(folder, stem + format.Extension);
        for (int n = 2; exists(path); n++)
            path = Path.Combine(folder, $"{stem} ({n}){format.Extension}");
        return path;
    }

    /// <summary>OpenFocus CLIの引数（表示・実行用）。入力は作業フォルダー（ハードリンクを名前順に並べたもの）。</summary>
    public static IReadOnlyList<string> CliArguments(string inputFolder, string outputPath, StackMethod method, StackAlignment alignment) =>
        ["-i", inputFolder, "-o", outputPath, "-m", method.CliValue, "-a", alignment.CliValue, "--frame-order", "name", "--json-progress"];

    /// <summary>実行予定のコマンド行（表示用）。</summary>
    public static string CommandLineForDisplay(string exePath, IEnumerable<string> args) =>
        QuoteForDisplay([exePath, .. args]);

    public static string QuoteForDisplay(IEnumerable<string> args) =>
        string.Join(" ", args.Select(a => a.Contains(' ') || a.Length == 0 ? $"\"{a}\"" : a));
}
