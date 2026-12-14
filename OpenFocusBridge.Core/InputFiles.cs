namespace OpenFocusBridge.Core;

/// <summary>受け取ったファイルパスの正規化・重複除外・並べ替え。</summary>
public static class InputFiles
{
    /// <summary>OpenFocusに渡せると想定する画像の拡張子。</summary>
    public static readonly IReadOnlyList<string> ImageExtensions =
        [".tif", ".tiff", ".jpg", ".jpeg", ".png", ".bmp", ".webp"];

    public static bool IsImageExtension(string path) =>
        ImageExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// コマンドライン引数を完全なパスにする。相対パスは baseDirectory（呼び出し元のカレントフォルダー）を基準にする。
    /// 空の引数は捨てる。存在しないパスもここでは残す（一覧で「見つからない」と表示する）。
    /// </summary>
    public static List<string> ToFullPaths(IEnumerable<string> args, string baseDirectory)
    {
        var list = new List<string>();
        foreach (var a in args)
        {
            var s = a?.Trim().Trim('"');
            if (string.IsNullOrEmpty(s)) continue;
            try { list.Add(Path.GetFullPath(s, baseDirectory)); }
            catch (Exception) { /* パスとして解釈できない引数は無視 */ }
        }
        return list;
    }

    /// <summary>既存の一覧に追加分を加え、重複（大文字・小文字を区別しない）を除いて並べ替えた結果を返す。</summary>
    public static List<string> Merge(IEnumerable<string> existing, IEnumerable<string> added)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var p in existing.Concat(added))
            if (set.Add(p)) result.Add(p);
        result.Sort(Compare);
        return result;
    }

    /// <summary>ファイル名の辞書順（大文字・小文字を区別しない序数比較）。同名なら完全なパスの順。</summary>
    public static int Compare(string a, string b)
    {
        int c = StringComparer.OrdinalIgnoreCase.Compare(Path.GetFileName(a), Path.GetFileName(b));
        return c != 0 ? c : StringComparer.OrdinalIgnoreCase.Compare(a, b);
    }
}
