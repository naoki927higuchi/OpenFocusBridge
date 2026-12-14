using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace OpenFocusBridge.Core;

/// <summary>
/// OpenFocus.exe をCLIとして実行する。標準入出力をリダイレクトしないと、ウィンドウ版のEXEはGUIを開いたり
/// エラーダイアログを出したりするため、必ずパイプでつなぐ。OpenFocusはジョブオブジェクトに入れ、
/// ブリッジが終了・強制終了されたら一緒に終了させる（Capture One側のキャンセルでブリッジが止められた場合も）。
/// </summary>
public sealed class OpenFocusRunner
{
    public sealed record Progress(string Event, string Text);

    public sealed class Result
    {
        public int ExitCode { get; set; } = -1;
        public bool Cancelled { get; set; }
        /// <summary>進捗の done イベントの ok。done が来なければ null。</summary>
        public bool? DoneOk { get; set; }
        public List<string> Outputs { get; } = [];
        public List<string> StdErrTail { get; } = [];
        public string? StartError { get; set; }
        public TimeSpan Elapsed { get; set; }
    }

    private const int TailLines = 12;

    /// <summary>実行して終了を待つ。キャンセルされたら OpenFocus（子プロセスを含む）を止める。</summary>
    public static async Task<Result> RunAsync(string exe, IReadOnlyList<string> args, IProgress<Progress>? progress,
        CancellationToken cancel)
    {
        var result = new Result();
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? "",
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        // Python側の標準入出力をUTF-8にする（日本語のパスを含む進捗・エラーを正しく受け取る）。
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        psi.Environment["PYTHONUTF8"] = "1";

        var sw = Stopwatch.StartNew();
        using var job = new KillOnCloseJob();
        Process p;
        try
        {
            p = Process.Start(psi) ?? throw new InvalidOperationException(Lang.T("プロセスを開始できませんでした。", "Could not start the process."));
        }
        catch (Exception ex)
        {
            result.StartError = ex.Message;
            return result;
        }

        using (p)
        {
            job.TryAssign(p);
            try { p.StandardInput.Close(); } catch (Exception) { }

            var tail = new Queue<string>();
            var gate = new object();
            p.ErrorDataReceived += (_, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data)) return;
                lock (gate) { tail.Enqueue(e.Data); while (tail.Count > TailLines) tail.Dequeue(); }
            };
            p.OutputDataReceived += (_, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data)) return;
                var ev = ParseEvent(e.Data, result);
                if (ev != null) progress?.Report(ev);
            };
            p.BeginErrorReadLine();
            p.BeginOutputReadLine();

            try
            {
                await p.WaitForExitAsync(cancel);
            }
            catch (OperationCanceledException)
            {
                result.Cancelled = true;
                job.Terminate();
                try { p.Kill(entireProcessTree: true); } catch (Exception) { }
                try { await p.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10)); } catch (Exception) { }
            }
            // 非同期読み取りを最後まで受け取る。
            try { p.WaitForExit(); } catch (Exception) { }
            try { result.ExitCode = p.ExitCode; } catch (Exception) { }
            lock (gate) result.StdErrTail.AddRange(tail);
        }
        result.Elapsed = sw.Elapsed;
        return result;
    }

    /// <summary>--json-progress の1行（NDJSON）を読む。表示用の文に直して返す。</summary>
    public static Progress? ParseEvent(string line, Result? result = null)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("event", out var evProp)) return null;
            var ev = evProp.GetString() ?? "";
            switch (ev)
            {
                case "start":
                    return new(ev, Lang.T("開始しました", "Started"));
                case "load":
                    var frames = root.TryGetProperty("frames", out var f) && f.ValueKind == JsonValueKind.Number ? Lang.T($"（{f.GetInt32()}枚）", $" ({f.GetInt32()} images)") : "";
                    return new(ev, Lang.T("画像を読み込みました" + frames + "。位置合わせと合成を行っています", "Loaded the images" + frames + ". Aligning and stacking"));
                case "save":
                    return new(ev, Lang.T("結果を保存しています", "Saving the result"));
                case "done":
                    if (result != null)
                    {
                        if (root.TryGetProperty("ok", out var ok) && (ok.ValueKind == JsonValueKind.True || ok.ValueKind == JsonValueKind.False))
                            result.DoneOk = ok.GetBoolean();
                        if (root.TryGetProperty("outputs", out var outs) && outs.ValueKind == JsonValueKind.Array)
                            foreach (var o in outs.EnumerateArray())
                                if (o.GetString() is { } s) result.Outputs.Add(s);
                    }
                    return new(ev, Lang.T("完了しました", "Done"));
                default:
                    return new(ev, ev);
            }
        }
        catch (JsonException) { return null; }
    }

    /// <summary>ジョブを閉じる（ブリッジの終了を含む）と、入れたプロセスを子ごと終了させるジョブオブジェクト。</summary>
    private sealed class KillOnCloseJob : IDisposable
    {
        private IntPtr _handle;

        public KillOnCloseJob()
        {
            _handle = CreateJobObject(IntPtr.Zero, null);
            if (_handle == IntPtr.Zero) return;
            var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
            info.BasicLimitInformation.LimitFlags = 0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            int size = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
            var ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(info, ptr, false);
                if (!SetInformationJobObject(_handle, 9 /* ExtendedLimitInformation */, ptr, (uint)size))
                {
                    CloseHandle(_handle);
                    _handle = IntPtr.Zero;
                }
            }
            finally { Marshal.FreeHGlobal(ptr); }
        }

        public void TryAssign(Process p)
        {
            if (_handle == IntPtr.Zero) return;
            try { AssignProcessToJobObject(_handle, p.Handle); } catch (Exception) { }
        }

        public void Terminate()
        {
            if (_handle != IntPtr.Zero) TerminateJobObject(_handle, 1);
        }

        public void Dispose()
        {
            if (_handle != IntPtr.Zero) { CloseHandle(_handle); _handle = IntPtr.Zero; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS
        {
            public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string? lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetInformationJobObject(IntPtr hJob, int infoClass, IntPtr lpInfo, uint cbInfo);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool TerminateJobObject(IntPtr hJob, uint exitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);
    }
}
