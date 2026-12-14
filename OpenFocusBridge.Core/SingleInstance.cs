using System.IO.Pipes;
using System.Text;

namespace OpenFocusBridge.Core;

/// <summary>
/// 単一インスタンス。最初に起動したプロセス（一次）がミューテックスと名前付きパイプを持ち、
/// 後から起動したプロセス（二次）はファイルパスをパイプで一次へ送って終了する。
/// Capture Oneの「Open With」が1ファイルずつ・数枚ずつ別プロセスで起動しても、一次の一覧へ集約される。
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly string _pipeName;
    private readonly Mutex _mutex;
    private readonly CancellationTokenSource _cts = new();
    private Task? _serverTask;

    /// <summary>一次インスタンスが受け取ったファイルパス（完全なパス）。スレッドプールから呼ばれる。</summary>
    public event Action<IReadOnlyList<string>>? FilesReceived;

    public bool IsPrimary { get; }

    /// <param name="name">ミューテックスとパイプ名の基になる名前。検証では別名を使う。</param>
    public SingleInstance(string name = "OpenFocusBridge")
    {
        // パイプ名はマシン全体で共有されるため、ユーザーとセッションで区別する。
        string scope = $"{Environment.UserName}-{System.Diagnostics.Process.GetCurrentProcess().SessionId}";
        _pipeName = $"{name}-{scope}";
        _mutex = new Mutex(true, $@"Local\{name}-SingleInstance", out bool createdNew);
        IsPrimary = createdNew;
    }

    /// <summary>一次インスタンスでパイプの待ち受けを始める。</summary>
    public void StartServer()
    {
        if (!IsPrimary) throw new InvalidOperationException("一次インスタンスではない");
        _serverTask = Task.Run(() => ServeAsync(_cts.Token));
    }

    private async Task ServeAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(_pipeName, PipeDirection.In,
                    NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                using var reader = new StreamReader(server, Encoding.UTF8);
                var text = await reader.ReadToEndAsync(ct).ConfigureAwait(false);
                var paths = Decode(text);
                if (paths.Count > 0) FilesReceived?.Invoke(paths);
            }
            catch (OperationCanceledException) { break; }
            catch (IOException) { /* 送信側の切断等。次の接続を待つ */ }
        }
    }

    /// <summary>二次インスタンスから一次へパスを送る。一次の起動直後でパイプがまだない場合に備えて再試行する。</summary>
    public bool SendToPrimary(IReadOnlyList<string> fullPaths, int timeoutMs = 10000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        var payload = Encoding.UTF8.GetBytes(Encode(fullPaths));
        while (true)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out);
                int remain = (int)Math.Max(1, deadline - Environment.TickCount64);
                client.Connect(Math.Min(remain, 2000));
                client.Write(payload, 0, payload.Length);
                client.Flush();
                return true;
            }
            catch (Exception) when (Environment.TickCount64 < deadline)
            {
                Thread.Sleep(100);
            }
            catch (Exception) { return false; }
        }
    }

    public static string Encode(IEnumerable<string> paths) => string.Join("\n", paths) + "\n";

    public static List<string> Decode(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    public void Dispose()
    {
        _cts.Cancel();
        try { _serverTask?.Wait(1000); } catch { }
        if (IsPrimary) { try { _mutex.ReleaseMutex(); } catch { } }
        _mutex.Dispose();
        _cts.Dispose();
    }
}
