namespace OpenFocusBridge.Core;

/// <summary>
/// Capture Oneが「Open With」のときに書き出して渡す中間ファイル（16bit TIFFなど）の削除。
/// 終了時に「終了時に中間ファイルを削除」がONなら、合成・キャンセルにかかわらず呼ぶ。
/// </summary>
public static class IntermediateFiles
{
    public sealed record Result(IReadOnlyList<string> Deleted, IReadOnlyList<(string Path, string Reason)> Failed);

    /// <summary>
    /// 受け取ったファイルを削除する（ごみ箱を経由しない）。
    /// 安全のため、画像の拡張子（<see cref="InputFiles.ImageExtensions"/>）のファイルだけを対象にし、
    /// RAWなどの元ファイルは消さない。存在しないファイルは対象外。
    /// </summary>
    public static Result Delete(IEnumerable<string> paths)
    {
        var deleted = new List<string>();
        var failed = new List<(string, string)>();
        foreach (var p in Targets(paths))
        {
            try
            {
                File.Delete(p);
                deleted.Add(p);
            }
            catch (Exception ex) { failed.Add((p, ex.Message)); }
        }
        return new Result(deleted, failed);
    }

    /// <summary>削除の対象になるファイル（存在する・画像の拡張子）。</summary>
    public static List<string> Targets(IEnumerable<string> paths) =>
        paths.Where(p => InputFiles.IsImageExtension(p) && File.Exists(p))
             .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}
