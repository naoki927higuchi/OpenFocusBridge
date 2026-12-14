using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace OpenFocusBridgePlugin
{
    /// <summary>
    /// ブリッジEXEの場所を決める（設計.md §7）。
    /// 1. 配布（.coplugin）：プラグインと同じフォルダー。
    /// 2. 開発：プラグインは C:\usr\OpenFocusBridge\CaptureOnePlugin\ に置き、Capture One のプラグインフォルダーから
    ///    ジャンクションで参照させる。ジャンクション経由だとアセンブリの場所が %LOCALAPPDATA%\CaptureOne\Plugins\... になるため、
    ///    実体のパスに解決してから一つ上を見る。
    /// 3. C:\usr\OpenFocusBridge\OpenFocusBridge.exe
    /// </summary>
    internal static class BridgeLocator
    {
        public const string ExeName = "OpenFocusBridge.exe";
        public const string DefaultExe = @"C:\usr\OpenFocusBridge\" + ExeName;

        public static string Find(out string tried)
        {
            var sb = new StringBuilder();
            var pluginDir = Path.GetDirectoryName(typeof(BridgeLocator).Assembly.Location) ?? "";
            var sameDir = Path.Combine(pluginDir, ExeName);
            sb.Append(sameDir).Append("; ");
            if (File.Exists(sameDir)) { tried = sb.ToString(); return sameDir; }
            foreach (var dir in new[] { ResolveFinalPath(pluginDir), pluginDir })
            {
                if (string.IsNullOrEmpty(dir)) continue;
                var parent = Directory.GetParent(dir)?.FullName;
                if (parent == null) continue;
                var exe = Path.Combine(parent, ExeName);
                sb.Append(exe).Append("; ");
                if (File.Exists(exe)) { tried = sb.ToString(); return exe; }
            }
            sb.Append(DefaultExe);
            tried = sb.ToString();
            return File.Exists(DefaultExe) ? DefaultExe : null;
        }

        /// <summary>ジャンクション・シンボリックリンクをたどった実体のフォルダー。解決できなければ null。</summary>
        public static string ResolveFinalPath(string directory)
        {
            try
            {
                using (var h = CreateFile(directory, 0, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero,
                           FileMode.Open, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero))
                {
                    if (h.IsInvalid) return null;
                    var buf = new StringBuilder(1024);
                    uint n = GetFinalPathNameByHandle(h, buf, (uint)buf.Capacity, 0);
                    if (n == 0 || n >= buf.Capacity) return null;
                    var s = buf.ToString();
                    if (s.StartsWith(@"\\?\UNC\", StringComparison.Ordinal)) return @"\\" + s.Substring(8);
                    if (s.StartsWith(@"\\?\", StringComparison.Ordinal)) return s.Substring(4);
                    return s;
                }
            }
            catch (Exception) { return null; }
        }

        private const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, FileShare share, IntPtr security,
            FileMode mode, uint flags, IntPtr template);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle h, StringBuilder path, uint size, uint flags);
    }
}
