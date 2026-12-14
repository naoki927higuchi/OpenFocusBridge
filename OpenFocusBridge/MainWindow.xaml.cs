using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using OpenFocusBridge.Core;

namespace OpenFocusBridge;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<FileItem> _items = [];
    private readonly Dictionary<string, FileItem> _byPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _probeGate = new(4);
    private readonly AppSettings _settings = AppSettings.Load();
    private bool _loadingOptions;

    /// <summary>Capture Oneプラグインから起動されたときのタスク。null なら直接（または「プログラムから開く」で）起動。</summary>
    private readonly C1TaskFile.Task? _c1Task;
    private bool _c1ResultWritten;

    // 合成中の状態
    private CancellationTokenSource? _runCancel;
    private bool _closeAfterRun;
    private readonly DispatcherTimer _elapsedTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Stopwatch _elapsed = new();
    private string _stageText = "";

    public MainWindow(C1TaskFile.Task? c1Task = null)
    {
        _c1Task = c1Task;
        InitializeComponent();
        var ver = typeof(MainWindow).Assembly.GetName().Version;
        Title = $"OpenFocusBridge {ver?.ToString(3)}" + (c1Task != null ? "（Capture Oneから）" : "");
        if (c1Task != null)
            DeleteCheck.ToolTip = "OFFにすると、Capture Oneが書き出した中間ファイルも合成結果と一緒にCapture Oneへ取り込みます（Keep processed variants に相当）。"
                + "ONなら合成結果だけを取り込みます（中間ファイルはCapture Oneが自分の一時フォルダーから消します）。";

        FileList.ItemsSource = _items;

        _loadingOptions = true;
        MethodCombo.ItemsSource = StackOptions.Methods;
        AlignCombo.ItemsSource = StackOptions.Alignments;
        FormatCombo.ItemsSource = StackOptions.Formats;
        MethodCombo.SelectedItem = StackOptions.MethodOrDefault(_settings.MethodId);
        AlignCombo.SelectedItem = StackOptions.AlignmentOrDefault(_settings.AlignmentId);
        FormatCombo.SelectedItem = StackOptions.FormatOrDefault(_settings.FormatId);
        DeleteCheck.IsChecked = _settings.DeleteIntermediates;
        _loadingOptions = false;

        _elapsedTimer.Tick += (_, _) => UpdateRunText();
        RestorePlacement();
        Refresh();
    }

    private bool IsRunning => _runCancel != null;

    /// <summary>受け取ったファイルを一覧へ加える（起動時の引数・後から起動された分の両方）。UIスレッドで呼ぶ。</summary>
    public void AddFiles(IReadOnlyList<string> paths)
    {
        // 合成中に後から届いた分は加えない（合成の対象が途中で変わらないように）。
        if (IsRunning) return;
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

    private StackMethod SelectedMethod => MethodCombo.SelectedItem as StackMethod ?? StackOptions.MethodOrDefault(null);
    private StackAlignment SelectedAlignment => AlignCombo.SelectedItem as StackAlignment ?? StackOptions.AlignmentOrDefault(null);
    private OutputFormat SelectedFormat => FormatCombo.SelectedItem as OutputFormat ?? StackOptions.FormatOrDefault(null);

    /// <summary>保存先のフォルダー：Capture Oneから起動されたときはCapture Oneが指定した結果フォルダー、それ以外は先頭の画像のフォルダー。</summary>
    private string OutputFolder =>
        _c1Task is { DestinationFolder.Length: > 0 } ? _c1Task.DestinationFolder : Path.GetDirectoryName(_items[0].FullPath) ?? "";

    private string ProposeOutput(DateTime now) =>
        StackOptions.ProposeOutputPath(OutputFolder, _items[0].FullPath, _items[^1].FullPath, SelectedFormat, now);

    // ファイル名の入力。入力されていなければ既定の名前を表示し、合成のときに作り直す。
    private bool _nameEdited;
    private bool _settingName;

    private void SetNameText(string text)
    {
        _settingName = true;
        try { NameBox.Text = text; }
        finally { _settingName = false; }
    }

    private void OnNameChanged(object sender, TextChangedEventArgs e)
    {
        if (_settingName || !IsInitialized) return;
        _nameEdited = true;
        Refresh();
    }

    /// <summary>保存するパス。入力された名前に問題があれば null と理由。</summary>
    private string? CurrentOutputPath(DateTime now, out string? error)
    {
        error = null;
        if (!_nameEdited) return ProposeOutput(now);
        var name = StackOptions.ResolveFileName(NameBox.Text, SelectedFormat, out error);
        if (name == null) return null;
        var path = Path.Combine(OutputFolder, name);
        if (File.Exists(path) || Directory.Exists(path)) { error = "同じ名前のファイルが保存先にあります"; return null; }
        return path;
    }

    /// <summary>概要・警告・保存先・ボタンの状態を更新する。</summary>
    private void Refresh()
    {
        if (IsRunning) return;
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

        if (total > 0)
        {
            FolderText.Text = OutputFolder;
            if (!_nameEdited) SetNameText(Path.GetFileName(ProposeOutput(DateTime.Now)));
            var output = CurrentOutputPath(DateTime.Now, out var nameError);
            if (nameError != null) warnings.Add(nameError);
            NameBox.ToolTip = output != null && _nameEdited && !NameBox.Text.Trim().Equals(Path.GetFileName(output), StringComparison.OrdinalIgnoreCase)
                ? $"保存するファイル名：{Path.GetFileName(output)}"
                : "保存するファイル名。拡張子を省くと保存形式の拡張子を付けます。.jpg などの画像の拡張子を入力すると、その形式で保存します。";
            CommandText.Text = output == null ? "" : StackOptions.CommandLineForDisplay(_settings.OpenFocusPath,
                StackOptions.CliArguments("<作業フォルダー>", output, SelectedMethod, SelectedAlignment));
        }
        else
        {
            FolderText.Text = "";
            SetNameText("");
            CommandText.Text = "";
        }
        WarningText.Text = string.Join("　", warnings);

        StartButton.IsEnabled = loading == 0 && warnings.Count == 0;
    }

    private void OnOptionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingOptions || !IsInitialized) return;
        // 入力したファイル名の拡張子が画像の拡張子なら、新しい保存形式の拡張子に置き換える。
        if (sender == FormatCombo && _nameEdited) SetNameText(StackOptions.ReplaceImageExtension(NameBox.Text, SelectedFormat));
        Refresh();
    }

    private async void OnStart(object sender, RoutedEventArgs e)
    {
        if (IsRunning || _items.Count < 2) return;
        var method = SelectedMethod;
        var alignment = SelectedAlignment;
        var format = SelectedFormat;

        // 前回の選択として記録する。
        _settings.MethodId = method.Id;
        _settings.AlignmentId = alignment.Id;
        _settings.FormatId = format.Id;
        SaveSettings();

        var inputs = _items.Select(i => i.FullPath).ToList();
        var output = CurrentOutputPath(DateTime.Now, out var nameError);
        if (output == null)
        {
            MessageBox.Show(this, nameError, "OpenFocusBridge", MessageBoxButton.OK, MessageBoxImage.Warning);
            Refresh();
            return;
        }
        if (!_nameEdited) SetNameText(Path.GetFileName(output));

        SetRunning(true);
        RunOutcome outcome;
        try
        {
            outcome = await RunStackAsync(inputs, output, method, alignment, _runCancel!.Token);
        }
        catch (Exception ex)
        {
            outcome = RunOutcome.Fail("合成の準備中にエラーが発生しました。" + Environment.NewLine + ex.Message);
        }
        finally
        {
            SetRunning(false);
        }

        if (outcome.Success)
        {
            if (_c1Task != null) ReturnSuccessToC1(output);
            Close();
            return;
        }

        if (outcome.Cancelled)
        {
            if (_closeAfterRun) { Close(); return; }
            RunText.Text = "";
            Refresh();
            return;
        }

        // 失敗
        if (_c1Task != null)
        {
            WriteC1Result(new C1TaskFile.Result { Status = C1TaskFile.StatusError, Message = "OpenFocusBridge：" + outcome.Message });
        }
        MessageBox.Show(this, outcome.Message, "OpenFocusBridge：合成できませんでした", MessageBoxButton.OK, MessageBoxImage.Error);
        if (_c1Task != null || _closeAfterRun) { Close(); return; }
        Refresh();
    }

    private sealed record RunOutcome(bool Success, bool Cancelled, string Message)
    {
        public static RunOutcome Ok() => new(true, false, "");
        public static RunOutcome Cancel() => new(false, true, "");
        public static RunOutcome Fail(string message) => new(false, false, message);
    }

    /// <summary>作業フォルダーにハードリンクを並べ、OpenFocusを実行し、出力を確かめる。作業フォルダーは必ず消す。</summary>
    private async Task<RunOutcome> RunStackAsync(List<string> inputs, string output, StackMethod method, StackAlignment alignment,
        CancellationToken cancel)
    {
        var nl = Environment.NewLine;
        SetStage("作業フォルダーを準備しています");
        WorkFolder work;
        try
        {
            work = await Task.Run(() => WorkFolder.Create(inputs), CancellationToken.None);
        }
        catch (IOException ex)
        {
            return RunOutcome.Fail(ex.Message);
        }

        try
        {
            if (cancel.IsCancellationRequested) return RunOutcome.Cancel();
            var args = StackOptions.CliArguments(work.Path, output, method, alignment);
            CommandText.Text = StackOptions.CommandLineForDisplay(_settings.OpenFocusPath, args);
            SetStage("OpenFocusを起動しています");
            var progress = new Progress<OpenFocusRunner.Progress>(p => SetStage(p.Text));
            var r = await OpenFocusRunner.RunAsync(_settings.OpenFocusPath, args, progress, cancel);

            if (r.Cancelled)
            {
                DeletePartialOutput(output);
                return RunOutcome.Cancel();
            }
            if (r.StartError != null)
                return RunOutcome.Fail($"OpenFocusを起動できませんでした。{nl}{_settings.OpenFocusPath}{nl}{r.StartError}");

            var ok = r.ExitCode == 0 && r.DoneOk != false && File.Exists(output) && new FileInfo(output).Length > 0;
            if (ok) return RunOutcome.Ok();

            DeletePartialOutput(output);
            var why = r.ExitCode switch
            {
                0 => File.Exists(output) ? "出力ファイルが空でした。" : "出力ファイルが作られませんでした。",
                2 => "OpenFocusが引数を受け付けませんでした（終了コード 2）。",
                _ => $"OpenFocusが処理に失敗しました（終了コード {r.ExitCode}）。",
            };
            var tail = r.StdErrTail.Count > 0 ? nl + nl + "OpenFocusの出力（最後の部分）：" + nl + string.Join(nl, r.StdErrTail.TakeLast(8)) : "";
            return RunOutcome.Fail(why + tail);
        }
        finally
        {
            await Task.Run(() => work.Delete());
        }
    }

    private static void DeletePartialOutput(string output)
    {
        try { if (File.Exists(output)) File.Delete(output); } catch (Exception) { }
    }

    /// <summary>Capture Oneへ成功を返す：合成結果、チェックOFFなら続けて中間ファイルの写し。</summary>
    private void ReturnSuccessToC1(string output)
    {
        var result = new C1TaskFile.Result { Status = C1TaskFile.StatusOk };
        result.Images.Add(output);
        try
        {
            if (DeleteCheck.IsChecked != true && _c1Task!.DestinationFolder.Length > 0)
                result.Images.AddRange(C1TaskFile.CopyInputsForKeeping(_items.Select(i => i.FullPath), _c1Task.DestinationFolder));
        }
        catch (Exception ex)
        {
            // 合成結果は返す。写せなかったことだけ伝える。
            MessageBox.Show(this, "合成結果はCapture Oneへ取り込みますが、中間ファイルを写せませんでした。" + Environment.NewLine + ex.Message,
                "OpenFocusBridge", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        WriteC1Result(result);
    }

    private void SetRunning(bool running)
    {
        if (running)
        {
            _runCancel = new CancellationTokenSource();
            _elapsed.Restart();
            _elapsedTimer.Start();
        }
        else
        {
            _runCancel?.Dispose();
            _runCancel = null;
            _elapsed.Stop();
            _elapsedTimer.Stop();
        }
        MethodCombo.IsEnabled = AlignCombo.IsEnabled = FormatCombo.IsEnabled = DeleteCheck.IsEnabled = !running;
        NameBox.IsReadOnly = running;
        StartButton.IsEnabled = false;
        StartButton.Content = running ? "合成中..." : "OpenFocusで合成";
        CancelButton.IsEnabled = true;
        CancelButton.Content = running ? "合成を中止" : "キャンセル";
        RunPanel.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        CommandText.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        if (running) SetStage("準備しています");
    }

    private void SetStage(string text)
    {
        _stageText = text;
        UpdateRunText();
    }

    private void UpdateRunText()
    {
        if (!IsRunning) return;
        RunText.Text = $"{_stageText}（{_elapsed.Elapsed:m\\:ss}）";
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

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        if (IsRunning)
        {
            CancelRun();
            return;
        }
        Close();
    }

    private void CancelRun()
    {
        if (_runCancel is { IsCancellationRequested: false } cts)
        {
            SetStage("中止しています");
            CancelButton.IsEnabled = false;
            cts.Cancel();
        }
    }

    private void OnOpenFocusPath(object sender, RoutedEventArgs e)
    {
        if (IsRunning) return;
        var dlg = new OpenFocusPathWindow(_settings.OpenFocusPath) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        _settings.OpenFocusPath = dlg.SelectedPath;
        SaveSettings();
        Refresh();
    }

    /// <summary>
    /// 終了時（合成後・キャンセル・×のいずれでも）。合成中なら止めてから閉じる。
    /// チェックの状態を記録し、ONなら受け取った中間ファイルを削除する。
    /// Capture Oneから起動されたときは削除しない（入力はCapture Oneの一時フォルダーにある）。結果を返していなければキャンセルを返す。
    /// </summary>
    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (IsRunning)
        {
            e.Cancel = true;
            _closeAfterRun = true;
            CancelRun();
            return;
        }

        SavePlacement();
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

    /// <summary>記録した画面の位置・大きさと一覧の列幅を戻す。位置が今の画面の外なら中央に出す。</summary>
    private void RestorePlacement()
    {
        var s = _settings;
        if (s.WindowWidth is { } w && s.WindowHeight is { } h)
        {
            Width = Math.Max(w, MinWidth);
            Height = Math.Max(h, MinHeight);
            if (s.WindowLeft is { } l && s.WindowTop is { } t)
            {
                // 少なくともタイトルバーの一部が仮想画面の中にあるときだけ位置を戻す。
                double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;
                double vr = vl + SystemParameters.VirtualScreenWidth, vb = vt + SystemParameters.VirtualScreenHeight;
                if (l + 100 <= vr && l + Width - 100 >= vl && t >= vt && t + 30 <= vb)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    Left = l;
                    Top = t;
                }
            }
        }
        if (s.WindowMaximized) Loaded += (_, _) => WindowState = WindowState.Maximized;
        if (s.ColumnWidths is { } cols)
            for (int i = 0; i < Math.Min(cols.Count, FileGridView.Columns.Count); i++)
                if (cols[i] >= 8) FileGridView.Columns[i].Width = cols[i];
    }

    private void SavePlacement()
    {
        var b = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        if (!b.IsEmpty && b.Width > 0 && b.Height > 0)
        {
            _settings.WindowLeft = b.Left;
            _settings.WindowTop = b.Top;
            _settings.WindowWidth = b.Width;
            _settings.WindowHeight = b.Height;
        }
        _settings.WindowMaximized = WindowState == WindowState.Maximized;
        _settings.ColumnWidths = FileGridView.Columns.Select(c => Math.Round(double.IsNaN(c.Width) ? c.ActualWidth : c.Width, 1)).ToList();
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
