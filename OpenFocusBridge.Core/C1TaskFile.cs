using System.Text;

namespace OpenFocusBridge.Core;

/// <summary>
/// Capture Oneプラグインとブリッジのあいだで受け渡すファイル（UTF-8、1行1項目の「キー=値」）。
/// プラグインは .NET Framework 4.7.2 なので、JSONライブラリに頼らない単純な形式にする。
/// 同じ形式の読み書きをプラグイン側（OpenFocusBridge.C1Plugin/TaskFiles.cs）にも持つ。
/// <code>
/// タスク：version=1 / dest=結果フォルダー / result=結果ファイルのパス / doctype=session|catalog / file=入力（複数行）
/// 結果  ：status=ok|cancelled|error / message=… / image=取り込ませる画像（複数行）
/// </code>
/// </summary>
public static class C1TaskFile
{
    public const string ArgName = "--c1-task";

    public sealed class Task
    {
        public string DestinationFolder { get; set; } = "";
        public string ResultPath { get; set; } = "";
        public string DocumentType { get; set; } = "";
        public List<string> Files { get; } = [];
    }

    public sealed class Result
    {
        public string Status { get; set; } = StatusCancelled;
        public string Message { get; set; } = "";
        public List<string> Images { get; } = [];
    }

    public const string StatusOk = "ok";
    public const string StatusCancelled = "cancelled";
    public const string StatusError = "error";

    public static Task ReadTask(string path)
    {
        var t = new Task();
        foreach (var (k, v) in ReadPairs(path))
        {
            switch (k)
            {
                case "dest": t.DestinationFolder = v; break;
                case "result": t.ResultPath = v; break;
                case "doctype": t.DocumentType = v; break;
                case "file": t.Files.Add(v); break;
            }
        }
        if (t.ResultPath.Length == 0) throw new InvalidDataException(Lang.T("タスクファイルに result がありません", "The task file has no result entry"));
        return t;
    }

    public static void WriteTask(string path, Task t)
    {
        var sb = new StringBuilder();
        sb.Append("version=1\n").Append("dest=").Append(t.DestinationFolder).Append('\n')
          .Append("result=").Append(t.ResultPath).Append('\n').Append("doctype=").Append(t.DocumentType).Append('\n');
        foreach (var f in t.Files) sb.Append("file=").Append(f).Append('\n');
        WriteAtomic(path, sb.ToString());
    }

    public static Result ReadResult(string path)
    {
        var r = new Result();
        foreach (var (k, v) in ReadPairs(path))
        {
            switch (k)
            {
                case "status": r.Status = v; break;
                case "message": r.Message = v; break;
                case "image": r.Images.Add(v); break;
            }
        }
        return r;
    }

    public static void WriteResult(string path, Result r)
    {
        var sb = new StringBuilder();
        sb.Append("status=").Append(r.Status).Append('\n')
          .Append("message=").Append(r.Message.Replace('\r', ' ').Replace('\n', ' ')).Append('\n');
        foreach (var i in r.Images) sb.Append("image=").Append(i).Append('\n');
        WriteAtomic(path, sb.ToString());
    }

    private static IEnumerable<(string, string)> ReadPairs(string path)
    {
        foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
        {
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            yield return (line[..eq].Trim(), line[(eq + 1)..]);
        }
    }

    /// <summary>一時ファイルに書いてから置き換える（読む側が書きかけを読まないように）。</summary>
    private static void WriteAtomic(string path, string text)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text, new UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>
    /// 「中間ファイルを残す」とき（削除のチェックOFF）に、Capture Oneの一時フォルダーにある入力を結果フォルダーへ写す。
    /// 写した先のパスを返す（結果として返すとCapture Oneに取り込まれる）。
    /// 名前は「元の名前_ofb-年月日-時分秒.拡張子」（1回の操作で同じ日時）。同名があれば「 (2)」を付ける。
    /// Capture Oneは、カタログに同じパスのレコード（ゴミ箱に入れたものを含む）が残っていると、
    /// 新しく取り込まずにそのレコードへ結び付けてしまう。元の名前のままだと「バリアントを編集」で
    /// 作られた過去のTIFFと重なりやすいため、操作ごとに異なる名前にする。
    /// </summary>
    public static List<string> CopyInputsForKeeping(IEnumerable<string> files, string destinationFolder, DateTime? now = null)
    {
        var tag = "_ofb-" + (now ?? DateTime.Now).ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        Directory.CreateDirectory(destinationFolder);
        var copied = new List<string>();
        foreach (var f in files)
        {
            if (!File.Exists(f)) continue;
            var stem = Path.GetFileNameWithoutExtension(f) + tag;
            var ext = Path.GetExtension(f);
            var dst = Path.Combine(destinationFolder, stem + ext);
            for (int n = 2; File.Exists(dst); n++) dst = Path.Combine(destinationFolder, $"{stem} ({n}){ext}");
            File.Copy(f, dst);
            copied.Add(dst);
        }
        return copied;
    }
}
