using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using OpenFocusBridge.Core;

namespace OpenFocusBridge;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<FileItem> _items = [];
    private readonly Dictionary<string, FileItem> _byPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _probeGate = new(4);
    private readonly AppSettings _settings = AppSettings.Load();
    private bool _loadingOptions;

    /// <summary>Capture Oneプラグインから起動されたときのタスク。null なら「プログラムから開く」経由。</summary>
    private readonly C1TaskFile.Task? _c1Task;
    private bool _c1ResultWritten;

    public MainWindow(C1TaskFile.Task? c1Task = null)
    {
        _c1Task = c1Task;
        InitializeComponent();
        var ver = typeof(MainWindow).Assembly.GetName().Version;
        Title = $"OpenFocusBridge {ver?.ToString(3)}" + (c1Task != null ? "（Capture Oneから）" : "") + "（モック：合成は未実装）";
        if (c1Task != null)
            DeleteCheck.ToolTip = "OFFにすると、Capture Oneが書き出した中間ファイルも結果と一緒にCapture Oneへ取り込みます（Keep processed variants に相当）。"
                + "ONならCapture Oneの一時フォルダーに残したままにします。";

        FileList.ItemsSource = _items;

        _loadingOptions = true;
        MethodCombo.ItemsSource = StackOptions.Methods;
        FormatCombo.ItemsSource = StackOptions.Formats;
        MethodCombo.SelectedItem = StackOptions.MethodOrDefault(_settings.MethodId);
        FormatCombo.SelectedItem = StackOptions.FormatOrDefault(_settings.FormatId);
        DeleteCheck.IsChecked = _settings.DeleteIntermediates;
        _loadingOptions = false;

        Refresh();
    }

    /// <summary>受け取ったファイルを一覧へ加える（起動時の引数・後から起動された分の両方）。UIスレッドで呼ぶ。</summary>
    public void AddFiles(IReadOnlyList<string> paths)
    {
        var merged = InputFiles.Merge(_items.Select(i => i.FullPath), paths);
        var added = new List<FileItem>();
        _items.Clear();
        foreach (var p in merged)
        {
            if (!_byPath.TryGetValue(p, out var item))
            {
                item = new FileItem(p);
                _byPath[p] = item;
                added.Add(item);
            }
            item.Index = _items.Count + 1;
            _items.Add(item);
        }
        foreach (var item in added) _ = ProbeAsync(item);
        Refresh();
    }

    private async Task ProbeAsync(FileItem item)
    {
        await _probeGate.WaitAsync();
        try
        {
            var r = await Task.Run(() => ImageProbe.Probe(item.FullPath));
            item.Probe = r;
        }
        finally { _probeGate.Release(); }
        Refresh();
    }

    /// <summary>概要・警告・保存先・ボタンの状態を更新する。</summary>
    private void Refresh()
    {
        int total = _items.Count;
        int loading = _items.Count(i => i.Probe == null);
        int bad = _items.Count(i => i.Probe != null && !i.IsOk);
        var resolutions = _items.Where(i => i.IsOk).Select(i => i.Resolution).Distinct().ToList();

        SummaryText.Text = loading > 0
            ? $"受け取ったファイル：{total}枚（情報を読込中 {loading}枚）"
            : $"受け取ったファイル：{total}枚" + (resolutions.Count == 1 ? $"　解像度 {resolutions[0]}" : "");

        var warnings = new List<string>();
        if (total < 2) warnings.Add("合成には2枚以上の画像が必要です");
        if (bad > 0) warnings.Add($"読めないファイルが{bad}件あります");
        if (resolutions.Count > 1) warnings.Add($"解像度が揃っていません（{string.Join(" / ", resolutions)}）");
        if (!File.Exists(_settings.OpenFocusPath)) warnings.Add("OpenFocusが見つかりません（［設定］→［OpenFocusの場所］）");
        WarningText.Text = string.Join("　", warnings);

        var method = MethodCombo.SelectedItem as StackMethod ?? StackOptions.MethodOrDefault(null);
        var format = FormatCombo.SelectedItem as OutputFormat ?? StackOptions.FormatOrDefault(null);
        if (total > 0)
        {
            // Capture Oneから起動されたときは、Capture Oneが指定した結果フォルダーに保存する。
            var basis = _c1Task is { DestinationFolder.Length: > 0 }
                ? Path.Combine(_c1Task.DestinationFolder, _items[0].FileName)
                : _items[0].FullPath;
            var output = StackOptions.ProposeOutputPath(basis, format);
            OutputText.Text = output;
            CommandText.Text = StackOptions.CommandLineForDisplay(_settings.OpenFocusPath,
                StackOptions.CliArguments("<一時フォルダー>", output, method));
        }
        else
        {
            OutputText.Text = "";
            CommandText.Text = "";
        }

        StartButton.IsEnabled = loading == 0 && warnings.Count == 0;
    }

    private void OnOptionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingOptions || !IsInitialized) return;
        Refresh();
    }

    private void OnStart(object sender, RoutedEventArgs e)
    {
        var method = (StackMethod)MethodCombo.SelectedItem;
        var format = (OutputFormat)FormatCombo.SelectedItem;

        // 前回の選択として記録する。
        _settings.MethodId = method.Id;
        _settings.FormatId = format.Id;
        SaveSettings();

        // モック：合成（ハードリンク・CLI実行・保存）は次の段階で実装する。合成後と同じく、ここで終了する。
        var nl = Environment.NewLine;
        MessageBox.Show(this,
            "モックのため合成は行いません。実装後は次を実行します。" + nl + nl +
            $"対象：{_items.Count}枚" + nl +
            $"方式：{method.Label}" + nl +
            $"保存先：{OutputText.Text}" + nl + nl +
            CommandText.Text + nl + nl +
            (_c1Task != null
                ? (DeleteCheck.IsChecked == true ? "OKで終了します（中間ファイルはCapture Oneへ取り込みません）。" : "OKで終了し、中間ファイルを結果フォルダーへ写してCapture Oneへ取り込ませます。")
                : (DeleteCheck.IsChecked == true ? "OKで終了し、受け取った中間ファイルを削除します。" : "OKで終了します（中間ファイルは残します）。")),
            "OpenFocusBridge（モック）", MessageBoxButton.OK, MessageBoxImage.Information);

        if (_c1Task != null)
        {
            // モック：合成結果はまだない。中間ファイルを残す設定なら、それを結果として返す。
            var result = new C1TaskFile.Result { Status = C1TaskFile.StatusOk, Message = "モック：合成は未実装" };
            try
            {
                if (DeleteCheck.IsChecked != true && _c1Task.DestinationFolder.Length > 0)
                    result.Images.AddRange(C1TaskFile.CopyInputsForKeeping(_items.Select(i => i.FullPath), _c1Task.DestinationFolder));
            }
            catch (Exception ex)
            {
                result = new C1TaskFile.Result { Status = C1TaskFile.StatusError, Message = "中間ファイルを写せませんでした：" + ex.Message };
            }
            WriteC1Result(result);
        }
        Close();
    }

    /// <summary>プラグインへ結果を返す（1回だけ）。</summary>
    private void WriteC1Result(C1TaskFile.Result result)
    {
        if (_c1Task == null || _c1ResultWritten) return;
        try
        {
            C1TaskFile.WriteResult(_c1Task.ResultPath, result);
            _c1ResultWritten = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Capture Oneへ結果を返せませんでした。" + Environment.NewLine + ex.Message, "OpenFocusBridge",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    private void OnOpenFocusPath(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFocusPathWindow(_settings.OpenFocusPath) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        _settings.OpenFocusPath = dlg.SelectedPath;
        SaveSettings();
        Refresh();
    }

    /// <summary>
    /// 終了時（合成・キャンセル・×のいずれでも）。チェックの状態を記録し、ONなら受け取った中間ファイルを削除する。
    /// Capture Oneから起動されたときは削除しない（入力はCapture Oneの一時フォルダーにある）。結果を返していなければキャンセルを返す。
    /// </summary>
    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        bool delete = DeleteCheck.IsChecked == true;
        _settings.DeleteIntermediates = delete;
        SaveSettings();
        if (_c1Task != null)
        {
            WriteC1Result(new C1TaskFile.Result { Status = C1TaskFile.StatusCancelled });
            return;
        }
        if (!delete) return;

        var result = IntermediateFiles.Delete(_items.Select(i => i.FullPath));
        if (result.Failed.Count > 0)
        {
            var nl = Environment.NewLine;
            var list = string.Join(nl, result.Failed.Take(10).Select(f => $"{Path.GetFileName(f.Path)}：{f.Reason}"));
            if (result.Failed.Count > 10) list += nl + $"ほか{result.Failed.Count - 10}件";
            MessageBox.Show(this, $"中間ファイルを{result.Deleted.Count}件削除しましたが、{result.Failed.Count}件は削除できませんでした。" + nl + nl + list,
                "OpenFocusBridge", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SaveSettings()
    {
        try { _settings.Save(); }
        catch (Exception ex)
        {
            MessageBox.Show(this, "設定を保存できませんでした。" + Environment.NewLine + ex.Message, "OpenFocusBridge",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
