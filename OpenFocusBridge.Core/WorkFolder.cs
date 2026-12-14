using System.Globalization;
using System.Runtime.InteropServices;

namespace OpenFocusBridge.Core;

/// <summary>
/// OpenFocusに渡す作業フォルダー。先頭の画像と同じフォルダー（＝同じドライブ）に隠しフォルダーを作り、
/// 受け取った画像を一覧の順に「0001_元の名前」でハードリンクする。使い終わったらフォルダーごと削除する
/// （中身はハードリンクなので元の画像は消えない）。設計.md §4。
/// </summary>
public sealed class WorkFolder : IDisposable
{
    public const string Prefix = ".OpenFocusBridge-";

    /// <summary>異常終了で残った作業フォルダーを消す目安。</summary>
    public static readonly TimeSpan StaleAge = TimeSpan.FromHours(6);

    public string Path { get; }
    public IReadOnlyList<string> Links { get; }

    private WorkFolder(string path, IReadOnlyList<string> links) { Path = path; Links = links; }

    /// <summary>作業フォルダーを作ってハードリンクを並べる。作れなければ、作りかけを消して IOException を投げる。</summary>
    public static WorkFolder Create(IReadOnlyList<string> inputs, DateTime? now = null)
    {
        if (inputs.Count == 0) throw new ArgumentException(Lang.T("画像がありません。", "No images."), nameof(inputs));
        var parent = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(inputs[0]))
                     ?? throw new IOException(Lang.T("先頭の画像のフォルダーが分かりません。", "Could not determine the folder of the first image."));
        RemoveStale(parent, now ?? DateTime.Now);

        var name = Prefix + (now ?? DateTime.Now).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" +
                   Guid.NewGuid().ToString("N")[..6];
        var dir = System.IO.Path.Combine(parent, name);
        var info = Directory.CreateDirectory(dir);
        try { info.Attributes |= FileAttributes.Hidden; } catch (Exception) { }

        var links = new List<string>();
        try
        {
            for (int i = 0; i < inputs.Count; i++)
            {
                var src = System.IO.Path.GetFullPath(inputs[i]);
                var link = System.IO.Path.Combine(dir, $"{i + 1:D4}_{System.IO.Path.GetFileName(src)}");
                if (!CreateHardLink(link, src, IntPtr.Zero))
                {
                    var err = Marshal.GetLastWin32Error();
                    throw new IOException(HardLinkError(err, src, parent));
                }
                links.Add(link);
            }
        }
        catch
        {
            TryDeleteDirectory(dir);
            throw;
        }
        return new WorkFolder(dir, links);
    }

    private static string HardLinkError(int err, string src, string parent)
    {
        var reason = err switch
        {
            17 => Lang.T("別のドライブにある画像はハードリンクできません", "images on a different drive cannot be hard-linked"), // ERROR_NOT_SAME_DEVICE
            1 or 50 => Lang.T("このドライブはハードリンクに対応していません（exFAT・FAT32など）", "this drive does not support hard links (exFAT, FAT32, etc.)"), // ERROR_INVALID_FUNCTION / NOT_SUPPORTED
            2 or 3 => Lang.T("画像が見つかりません", "image not found"),
            5 => Lang.T("アクセスが拒否されました", "access denied"),
            1142 => Lang.T("1つのファイルに作れるハードリンクの数を超えました", "too many hard links to one file"),
            _ => new System.ComponentModel.Win32Exception(err).Message,
        };
        var nl = Environment.NewLine;
        return Lang.T($"作業フォルダーにハードリンクを作れませんでした（{reason}）。{nl}画像：{src}{nl}作業フォルダーの場所：{parent}",
            $"Could not create hard links in the work folder ({reason}).{nl}Image: {src}{nl}Work folder location: {parent}");
    }

    /// <summary>同じフォルダーに残った古い作業フォルダー（6時間より前）を消す。</summary>
    public static int RemoveStale(string parent, DateTime now)
    {
        int removed = 0;
        try
        {
            foreach (var d in Directory.EnumerateDirectories(parent, Prefix + "*"))
            {
                try
                {
                    if (now - Directory.GetCreationTime(d) < StaleAge) continue;
                    if (TryDeleteDirectory(d)) removed++;
                }
                catch (Exception) { }
            }
        }
        catch (Exception) { }
        return removed;
    }

    /// <summary>作業フォルダーを中身ごと削除する。名前が作業フォルダーの形でなければ何もしない。</summary>
    public static bool TryDeleteDirectory(string dir)
    {
        if (!System.IO.Path.GetFileName(dir.TrimEnd('\\', '/')).StartsWith(Prefix, StringComparison.Ordinal)) return false;
        try
        {
            if (!Directory.Exists(dir)) return true;
            var info = new DirectoryInfo(dir);
            info.Attributes &= ~(FileAttributes.Hidden | FileAttributes.ReadOnly);
            // 属性はハードリンクと元の画像で共有される。読み取り専用のときだけ一時的に外し、消したあと元の画像へ戻す。
            foreach (var f in info.EnumerateFiles())
            {
                var attrs = f.Attributes;
                if ((attrs & FileAttributes.ReadOnly) == 0) { f.Delete(); continue; }
                var others = OtherLinkPath(f.FullName);
                f.Attributes = attrs & ~FileAttributes.ReadOnly;
                f.Delete();
                if (others != null) try { File.SetAttributes(others, attrs); } catch (Exception) { }
            }
            info.Delete(recursive: true);
            return true;
        }
        catch (Exception) { return false; }
    }

    /// <summary>同じファイルを指す、このリンク以外のパス（元の画像）を1つ返す。</summary>
    private static string? OtherLinkPath(string link)
    {
        var sb = new System.Text.StringBuilder(32768);
        uint len = (uint)sb.Capacity;
        var h = FindFirstFileNameW(link, 0, ref len, sb);
        if (h == new IntPtr(-1)) return null;
        try
        {
            var root = System.IO.Path.GetPathRoot(link)!.TrimEnd('\\');
            do
            {
                var p = root + sb.ToString();
                if (!string.Equals(p, link, StringComparison.OrdinalIgnoreCase)) return p;
                len = (uint)sb.Capacity;
            } while (FindNextFileNameW(h, ref len, sb));
            return null;
        }
        finally { FindClose(h); }
    }

    public bool Delete() => TryDeleteDirectory(Path);

    public void Dispose() => Delete();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindFirstFileNameW(string lpFileName, uint dwFlags, ref uint stringLength, System.Text.StringBuilder linkName);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool FindNextFileNameW(IntPtr hFindStream, ref uint stringLength, System.Text.StringBuilder linkName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FindClose(IntPtr hFindFile);
}
