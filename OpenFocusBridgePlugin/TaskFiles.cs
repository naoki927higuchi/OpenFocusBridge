using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace OpenFocusBridgePlugin
{
    /// <summary>
    /// ブリッジとのタスク・結果ファイル（UTF-8、1行1項目の「キー=値」）。
    /// ブリッジ側の OpenFocusBridge.Core/C1TaskFile.cs と同じ形式。変えるときは両方を合わせる。
    /// </summary>
    internal static class TaskFiles
    {
        public const string StatusOk = "ok";
        public const string StatusCancelled = "cancelled";
        public const string StatusError = "error";

        public static void WriteTask(string path, string destinationFolder, string resultPath, string documentType, IEnumerable<string> files)
        {
            var sb = new StringBuilder();
            sb.Append("version=1\n");
            sb.Append("dest=").Append(OneLine(destinationFolder)).Append('\n');
            sb.Append("result=").Append(OneLine(resultPath)).Append('\n');
            sb.Append("doctype=").Append(OneLine(documentType)).Append('\n');
            foreach (var f in files) sb.Append("file=").Append(OneLine(f)).Append('\n');
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        public sealed class Result
        {
            public string Status = StatusCancelled;
            public string Message = "";
            public readonly List<string> Images = new List<string>();
        }

        public static Result ReadResult(string path)
        {
            var r = new Result();
            foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var key = line.Substring(0, eq).Trim();
                var value = line.Substring(eq + 1);
                if (key == "status") r.Status = value;
                else if (key == "message") r.Message = value;
                else if (key == "image") r.Images.Add(value);
            }
            return r;
        }

        private static string OneLine(string s) => (s ?? "").Replace('\r', ' ').Replace('\n', ' ');
    }
}
