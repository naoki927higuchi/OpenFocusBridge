namespace OpenFocusBridge.Core;

/// <summary>
/// Capture One連携の一時ファイル（タスク・結果ファイル）の整理（設計.md §5「ログと一時ファイルの整理」）。
/// 通常はプラグインが消すが、プラグインホストやCapture Oneが途中で終了すると残るため、起動時に古いものを消す。
/// </summary>
public static class TempFiles
{
    /// <summary>残しておく期間（2026-12-15 ユーザー決定）。</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    /// <summary>プラグインがタスク・結果ファイルを置くフォルダー（プラグインの OpenFocusBridgePlugin.cs と同じ）。</summary>
    public static string C1WorkFolder => Path.Combine(Path.GetTempPath(), "OpenFocusBridge");

    private static readonly string[] Patterns = ["c1-*.task", "c1-*.result", "c1-*.task.tmp", "c1-*.result.tmp"];

    /// <summary>
    /// フォルダーの直下にある、タスク・結果ファイル（と書き込み途中の .tmp）のうち、更新日時が maxAge より古いものを消す。
    /// ほかのファイル・フォルダーには触れない。消せないものは飛ばす。消した件数を返す。
    /// </summary>
    public static int DeleteOld(string folder, TimeSpan maxAge, DateTime nowUtc)
    {
        if (!Directory.Exists(folder)) return 0;
        int deleted = 0;
        foreach (var pattern in Patterns)
        {
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(folder, pattern, SearchOption.TopDirectoryOnly).ToList(); }
            catch (Exception) { continue; }
            foreach (var f in files)
            {
                try
                {
                    // "c1-*.task" は Windows では "c1-x.task.tmp" にも当たりうるので、拡張子を確かめる。
                    var name = Path.GetFileName(f);
                    if (!IsTarget(name)) continue;
                    if (nowUtc - File.GetLastWriteTimeUtc(f) <= maxAge) continue;
                    var attrs = File.GetAttributes(f);
                    if ((attrs & FileAttributes.ReadOnly) != 0) File.SetAttributes(f, attrs & ~FileAttributes.ReadOnly);
                    File.Delete(f);
                    deleted++;
                }
                catch (Exception) { /* 使用中などは飛ばす */ }
            }
        }
        return deleted;
    }

    /// <summary>対象の名前か（c1- で始まり、.task・.result・.task.tmp・.result.tmp で終わる）。</summary>
    public static bool IsTarget(string fileName) =>
        fileName.StartsWith("c1-", StringComparison.OrdinalIgnoreCase)
        && (fileName.EndsWith(".task", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".result", StringComparison.OrdinalIgnoreCase)
            || fileName.EndsWith(".task.tmp", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".result.tmp", StringComparison.OrdinalIgnoreCase));
}
