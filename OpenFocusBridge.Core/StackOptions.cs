namespace OpenFocusBridge.Core;

/// <summary>合成方式。CLIの -m の値と対応する。</summary>
public sealed record StackMethod(string Id, string LabelJa, string LabelEn, string CliValue)
{
    public string Label => Lang.T(LabelJa, LabelEn);
    public override string ToString() => Label;
}

/// <summary>位置合わせ。CLIの -a の値と対応する。</summary>
public sealed record StackAlignment(string Id, string LabelJa, string LabelEn, string CliValue)
{
    public string Label => Lang.T(LabelJa, LabelEn);
    public override string ToString() => Label;
}

/// <summary>保存形式。OpenFocus CLIは出力ファイルの拡張子で形式を決める。</summary>
public sealed record OutputFormat(string Id, string LabelJa, string LabelEn, string Extension)
{
    public string Label => Lang.T(LabelJa, LabelEn);
    public override string ToString() => Label;
}

public static class StackOptions
{
    public static readonly IReadOnlyList<StackMethod> Methods =
    [
        new("A", "OpenFocus A", "OpenFocus A", "openfocus_a"),
        new("B", "OpenFocus B（深度マップ）", "OpenFocus B (depth map)", "openfocus_b"),
        new("C", "OpenFocus C（ピラミッド）", "OpenFocus C (pyramid)", "openfocus_c"),
    ];

    // OpenFocus 2.1.7の --align, -a の選択肢。既定はECC（2026-12-14 ユーザー決定。OpenFocus自体の既定は none）。
    public static readonly IReadOnlyList<StackAlignment> Alignments =
    [
        new("none", "なし", "None", "none"),
        new("ecc", "ECC", "ECC", "ecc"),
        new("homography", "ホモグラフィ", "Homography", "homography"),
        new("both", "ECC＋ホモグラフィ", "ECC + homography", "both"),
        new("openfocus", "OpenFocus", "OpenFocus", "openfocus"),
    ];

    // OpenFocus 2.1.7のマニュアル「Supported Output Formats」の単一画像の形式（JPG, PNG, BMP, TIFF, WebP）。
    public static readonly IReadOnlyList<OutputFormat> Formats =
    [
        new("TIFF", "TIFF（.tif）", "TIFF (.tif)", ".tif"),
        new("PNG", "PNG（.png）", "PNG (.png)", ".png"),
        new("JPEG", "JPEG（.jpg）", "JPEG (.jpg)", ".jpg"),
        new("BMP", "BMP（.bmp）", "BMP (.bmp)", ".bmp"),
        new("WEBP", "WebP（.webp）", "WebP (.webp)", ".webp"),
    ];

    /// <summary>
    /// Capture Oneが取り込める保存形式（設計.md §3「保存形式とCapture One」）。
    /// Capture One 16.9.2はBMP・WebPを「サポートしていません」として取り込まない（2026-12-15 実機で確認）。
    /// </summary>
    public static readonly IReadOnlyList<OutputFormat> C1Formats = [.. Formats.Where(f => f.Id is "TIFF" or "PNG" or "JPEG")];

    /// <summary>Capture Oneから開いたときはCapture Oneが取り込める形式だけ、それ以外は全部。</summary>
    public static IReadOnlyList<OutputFormat> FormatsFor(bool forC1) => forC1 ? C1Formats : Formats;

    /// <summary>Capture Oneが取り込める画像の拡張子（入力されたファイル名の確認用）。</summary>
    public static readonly IReadOnlyList<string> C1ImportableExtensions = [".tif", ".tiff", ".png", ".jpg", ".jpeg"];

    public const string DefaultMethodId = "A";
    public const string DefaultFormatId = "TIFF";
    public const string DefaultAlignmentId = "ecc";

    public static StackAlignment AlignmentOrDefault(string? id) =>
        Alignments.FirstOrDefault(a => a.Id == id) ?? Alignments.First(a => a.Id == DefaultAlignmentId);

    public static StackMethod MethodOrDefault(string? id) =>
        Methods.FirstOrDefault(m => m.Id == id) ?? Methods.First(m => m.Id == DefaultMethodId);

    public static OutputFormat FormatOrDefault(string? id, bool forC1 = false) =>
        FormatsFor(forC1).FirstOrDefault(f => f.Id == id) ?? Formats.First(f => f.Id == DefaultFormatId);

    /// <summary>
    /// 出力ファイルのパス：保存先フォルダーに「先頭のファイル名-末尾のファイル名_stack-年月日-時分秒.拡張子」。
    /// 同名があれば「 (2)」のように番号を付ける（設計.md §4）。
    /// </summary>
    public static string ProposeOutputPath(string folder, string firstInput, string lastInput, OutputFormat format, DateTime now,
        Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;
        var stem = DefaultStem(firstInput, lastInput, now);
        var path = Path.Combine(folder, stem + format.Extension);
        for (int n = 2; exists(path); n++)
            path = Path.Combine(folder, $"{stem} ({n}){format.Extension}");
        return path;
    }

    /// <summary>既定のファイル名（拡張子なし）：「先頭のファイル名-末尾のファイル名_stack-年月日-時分秒」。</summary>
    public static string DefaultStem(string firstInput, string lastInput, DateTime now) =>
        Path.GetFileNameWithoutExtension(firstInput) + "-" + Path.GetFileNameWithoutExtension(lastInput)
        + "_stack-" + now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>OpenFocusが出力できる画像の拡張子（入力されたらその形式で保存する）。</summary>
    public static readonly IReadOnlyList<string> OutputImageExtensions = [".tif", ".tiff", ".png", ".jpg", ".jpeg", ".bmp", ".webp"];

    public static bool HasOutputImageExtension(string name) =>
        OutputImageExtensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 入力されたファイル名を保存するファイル名にする（設計.md §3「保存先」）。
    /// 画像の拡張子があればそのまま（OpenFocusはその形式で保存する）、なければ保存形式の拡張子を付ける。
    /// 使えない名前なら null と理由を返す。forC1 のときは、Capture Oneが取り込めない画像の拡張子（.bmp・.webp）を拒む。
    /// </summary>
    public static string? ResolveFileName(string? typed, OutputFormat format, out string? error, bool forC1 = false)
    {
        error = null;
        var name = (typed ?? "").Trim().TrimEnd('.', ' ');
        if (name.Length == 0) { error = Lang.T("ファイル名を入力してください", "Enter a file name"); return null; }
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Contains('/') || name.Contains('\\'))
        {
            error = Lang.T("ファイル名に使えない文字があります（\\ / : * ? \" < > |）", "The file name contains characters that are not allowed (\\ / : * ? \" < > |)");
            return null;
        }
        if (!HasOutputImageExtension(name)) name += format.Extension;
        else if (forC1 && !C1ImportableExtensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase))
        {
            error = Lang.T($"Capture Oneに取り込めない形式です（{Path.GetExtension(name)}）。TIFF・PNG・JPEGにしてください",
                $"Capture One cannot import this format ({Path.GetExtension(name)}). Use TIFF, PNG or JPEG");
            return null;
        }
        var stem = Path.GetFileNameWithoutExtension(name).TrimEnd('.', ' ').ToUpperInvariant();
        if (stem.Length == 0) { error = Lang.T("ファイル名を入力してください", "Enter a file name"); return null; }
        if (stem is "CON" or "PRN" or "AUX" or "NUL" || (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && char.IsDigit(stem[3])))
        {
            error = Lang.T("Windowsで使えないファイル名です", "This file name is reserved by Windows");
            return null;
        }
        return name;
    }

    /// <summary>保存形式を切り替えたとき：画像の拡張子が付いていれば新しい形式の拡張子に置き換える。</summary>
    public static string ReplaceImageExtension(string name, OutputFormat format) =>
        HasOutputImageExtension(name.Trim()) ? Path.ChangeExtension(name.Trim(), format.Extension) : name;

    /// <summary>OpenFocus CLIの引数（表示・実行用）。入力は作業フォルダー（ハードリンクを名前順に並べたもの）。</summary>
    public static IReadOnlyList<string> CliArguments(string inputFolder, string outputPath, StackMethod method, StackAlignment alignment) =>
        ["-i", inputFolder, "-o", outputPath, "-m", method.CliValue, "-a", alignment.CliValue, "--frame-order", "name", "--json-progress"];

    /// <summary>実行予定のコマンド行（表示用）。</summary>
    public static string CommandLineForDisplay(string exePath, IEnumerable<string> args) =>
        QuoteForDisplay([exePath, .. args]);

    public static string QuoteForDisplay(IEnumerable<string> args) =>
        string.Join(" ", args.Select(a => a.Contains(' ') || a.Length == 0 ? $"\"{a}\"" : a));
}
