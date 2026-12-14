using System.ComponentModel;
using System.Runtime.CompilerServices;
using OpenFocusBridge.Core;

namespace OpenFocusBridge;

/// <summary>一覧の1行。情報はバックグラウンドで読んでから反映する。</summary>
public sealed class FileItem : INotifyPropertyChanged
{
    public FileItem(string path) { FullPath = path; }

    public string FullPath { get; }
    public string FileName => Path.GetFileName(FullPath);
    public string Folder => Path.GetDirectoryName(FullPath) ?? "";
    public string Extension => Path.GetExtension(FullPath).TrimStart('.').ToUpperInvariant();

    private int _index;
    public int Index { get => _index; set => Set(ref _index, value); }

    private ImageProbeResult? _probe;
    public ImageProbeResult? Probe
    {
        get => _probe;
        set
        {
            _probe = value;
            OnChanged(nameof(Resolution)); OnChanged(nameof(PixelFormat)); OnChanged(nameof(SizeText));
            OnChanged(nameof(ModifiedText)); OnChanged(nameof(Status)); OnChanged(nameof(IsOk));
        }
    }

    public bool IsOk => _probe?.Info != null;
    public string Resolution => _probe?.Info?.Resolution ?? "";
    public string PixelFormat => _probe?.Info?.PixelFormat ?? "";
    public string SizeText => _probe == null || _probe.FileSize <= 0 ? "" : FormatSize(_probe.FileSize);
    public string ModifiedText => _probe?.Modified?.ToString("yyyy-MM-dd HH:mm:ss") ?? "";
    public string Status => _probe == null ? Lang.T("読込中", "Loading") : _probe.Error ?? (InputFiles.IsImageExtension(FullPath) ? "OK" : Lang.T("対象外の拡張子", "Unsupported extension"));

    /// <summary>言語を切り替えたときに、言語で変わる表示を更新させる。</summary>
    public void RefreshTexts() { OnChanged(nameof(PixelFormat)); OnChanged(nameof(Status)); }

    public static string FormatSize(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.00} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.0} MB",
        >= 1L << 10 => $"{bytes / (double)(1L << 10):0} KB",
        _ => $"{bytes} B",
    };

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    private void Set<T>(ref T field, T value, [CallerMemberName] string? n = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value; OnChanged(n);
    }
}
