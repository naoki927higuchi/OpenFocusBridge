using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using OpenFocusBridge.Core;
using static OpenFocusBridge.Core.Lang;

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
        FileList.ItemsSource = _items;

        _loadingOptions = true;
        MethodCombo.ItemsSource = StackOptions.Methods;
        AlignCombo.ItemsSource = StackOptions.Alignments;
        // Capture Oneから開いたときは、Capture Oneが取り込める形式だけ（設計.md §3「保存形式とCapture One」）。
        FormatCombo.ItemsSource = Formats;
        MethodCombo.SelectedItem = StackOptions.MethodOrDefault(_settings.MethodId);
        AlignCombo.SelectedItem = StackOptions.AlignmentOrDefault(_settings.AlignmentId);
        FormatCombo.SelectedItem = StackOptions.FormatOrDefault(_settings.FormatId, ForC1);
        DeleteCheck.IsChecked = _settings.DeleteIntermediates;
        _loadingOptions = false;

        _elapsedTimer.Tick += (_, _) => UpdateRunText();
        ContentRendered += OnFirstRendered;
        RestorePlacement();
        ApplyLanguage();
    }

    /// <summary>OpenFocusの入手先（設計.md §3「OpenFocusの場所」）。</summary>
    public const string OpenFocusDownloadUrl = "https://openfocus.top/#download";

    /// <summary>画面の文字を今の言語にする（設計.md §3「言語」）。起動時と言語の切り替え時に呼ぶ。</summary>
    private void ApplyLanguage()
    {
        bool c1 = _c1Task != null;
        var ver = typeof(MainWindow).Assembly.GetName().Version;
        Title = $"OpenFocusBridge {ver?.ToString(3)}" + (c1 ? T("（Capture Oneから）", " (from Capture One)") : "");
        SettingsMenu.Header = T("設定(_S)", "_Settings");
        OpenFocusPathMenu.Header = T("OpenFocusの場所(_O)...", "_OpenFocus location...");
        LangJaMenu.IsChecked = !IsEnglish;
        LangEnMenu.IsChecked = IsEnglish;
        MethodLabel.Text = T("方式：", "Method:");
        AlignLabel.Text = T("位置合わせ：", "Alignment:");
        FormatLabel.Text = T("保存形式：", "Format:");
        DestLabel.Text = T("保存先：", "Save as:");
        AlignCombo.ToolTip = T("OpenFocusの -a。ピント位置で像の大きさが変わる（フォーカスブリージング）レンズでは位置合わせを使います。",
            "OpenFocus -a. Use alignment for lenses whose image size changes with focus (focus breathing).");
        DeleteCheck.Content = T("終了時に中間ファイルを削除", "Delete intermediate files on exit");
        DeleteCheck.ToolTip = c1
            ? T("OFFにすると、Capture Oneが書き出した中間ファイルも合成結果と一緒にCapture Oneへ取り込みます（Keep processed variants に相当）。"
                + "ONなら合成結果だけを取り込みます（中間ファイルはCapture Oneが自分の一時フォルダーから消します）。",
                "When off, the intermediate files exported by Capture One are imported into Capture One together with the result (like \"Keep processed variants\"). "
                + "When on, only the result is imported (Capture One removes the intermediate files from its temporary folder).")
            : T("ONにすると、合成でもキャンセルでも、終了時に受け取った画像ファイル（Capture Oneが書き出した中間ファイル）を削除します。ごみ箱には移しません。",
                "When on, the received image files (intermediate files exported by Capture One) are deleted on exit, whether you stack or cancel. They are not moved to the Recycle Bin.");
        string[] headers = IsEnglish
            ? ["#", "File name", "Resolution", "Color / depth", "Type", "Size", "Modified", "Status", "Folder"]
            : ["#", "ファイル名", "解像度", "色・ビット深度", "形式", "サイズ", "更新日時", "状態", "フォルダー"];
        for (int i = 0; i < Math.Min(headers.Length, FileGridView.Columns.Count); i++) FileGridView.Columns[i].Header = headers[i];

        // 選択肢の表示名を作り直す（選択はそのまま）。
        bool loading = _loadingOptions;
        _loadingOptions = true;
        try
        {
            Rebind(MethodCombo, StackOptions.Methods);
            Rebind(AlignCombo, StackOptions.Alignments);
            Rebind(FormatCombo, Formats);
        }
        finally { _loadingOptions = loading; }
        foreach (var item in _items) item.RefreshTexts();

        UpdateButtonTexts();
        if (IsRunning) UpdateRunText();
        Refresh();
    }

    private static void Rebind(ComboBox combo, System.Collections.IEnumerable items)
    {
        var selected = combo.SelectedItem;
        combo.ItemsSource = null;
        combo.ItemsSource = items;
        combo.SelectedItem = selected;
    }

    private void UpdateButtonTexts()
    {
        StartButton.Content = IsRunning ? T("合成中...", "Stacking...") : T("OpenFocusで合成", "Stack with OpenFocus");
        CancelButton.Content = IsRunning ? T("合成を中止", "Stop") : T("キャンセル", "Cancel");
    }

    private void OnLanguage(object sender, RoutedEventArgs e)
    {
        if ((sender as MenuItem)?.Tag is not string lang) return;
        Current = lang;
        _settings.Language = Current;
        SaveSettings();
        ApplyLanguage();
    }

    /// <summary>最初に表示されたとき：OpenFocusが設定の場所になければ、場所を選ばせる（設計.md §3「OpenFocusの場所」）。</summary>
    private void OnFirstRendered(object? sender, EventArgs e)
    {
        ContentRendered -= OnFirstRendered;
        if (!File.Exists(_settings.OpenFocusPath)) PromptOpenFocusLocation();
    }

    private void PromptOpenFocusLocation()
    {
        var nl = Environment.NewLine;
        var path = _settings.OpenFocusPath;
        var ask = MessageBox.Show(this,
            T($"OpenFocusが見つかりません。{nl}{path}{nl}{nl}OpenFocusをインストールした場所の OpenFocus.exe を選んでください。",
              $"OpenFocus was not found.{nl}{path}{nl}{nl}Please select OpenFocus.exe in the folder where OpenFocus is installed."),
            "OpenFocusBridge", MessageBoxButton.OKCancel, MessageBoxImage.Information);
        if (ask == MessageBoxResult.OK && OpenFocusPathWindow.Browse(this, path) is { } picked && File.Exists(picked))
        {
            _settings.OpenFocusPath = picked;
            SaveSettings();
            Refresh();
            return;
        }
        MessageBox.Show(this,
            T($"OpenFocusがないため合成できません。先にOpenFocusをインストールしてください。{nl}{nl}入手先：{OpenFocusDownloadUrl}{nl}{nl}インストールした後は、［設定］→［OpenFocusの場所］で指定できます。",
              $"Stacking is not possible without OpenFocus. Please install OpenFocus first.{nl}{nl}Download: {OpenFocusDownloadUrl}{nl}{nl}After installing it, you can set its location in Settings > OpenFocus location."),
            "OpenFocusBridge", MessageBoxButton.OK, MessageBoxImage.Warning);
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

    /// <summary>Capture Oneから起動されたか。</summary>
    private bool ForC1 => _c1Task != null;

    /// <summary>保存形式の選択肢（Capture Oneから開いたときはTIFF・PNG・JPEGだけ）。</summary>
    private IReadOnlyList<OutputFormat> Formats => StackOptions.FormatsFor(ForC1);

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

    // ファイル名の欄にフォーカスが入ったら全体を選択する（設計.md §3「保存先」、1.5.2）。
    // クリックで入ったときは、クリックがカーソルを置いて選択を消さないよう、フォーカスだけ移してクリックを止める。
    private void OnNameGotFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e) => NameBox.SelectAll();

    private void OnNameMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (NameBox.IsKeyboardFocusWithin) return;
        NameBox.Focus();
        e.Handled = true;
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
        var name = StackOptions.ResolveFileName(NameBox.Text, SelectedFormat, out error, ForC1);
        if (name == null) return null;
        var path = Path.Combine(OutputFolder, name);
        if (File.Exists(path) || Directory.Exists(path)) { error = T("同じ名前のファイルが保存先にあります", "A file with the same name already exists"); return null; }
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
            ? T($"受け取ったファイル：{total}枚（情報を読込中 {loading}枚）", $"Received files: {total} (reading info: {loading})")
            : T($"受け取ったファイル：{total}枚", $"Received files: {total}") + (resolutions.Count == 1 ? T($"　解像度 {resolutions[0]}", $"   Resolution {resolutions[0]}") : "");

        var warnings = new List<string>();
        if (total < 2) warnings.Add(T("合成には2枚以上の画像が必要です", "At least 2 images are needed"));
        if (bad > 0) warnings.Add(T($"読めないファイルが{bad}件あります", $"{bad} file(s) cannot be read"));
        if (resolutions.Count > 1) warnings.Add(T($"解像度が揃っていません（{string.Join(" / ", resolutions)}）", $"Resolutions differ ({string.Join(" / ", resolutions)})"));
        if (!File.Exists(_settings.OpenFocusPath))
            warnings.Add(T("OpenFocusが見つかりません。先にOpenFocusをインストールし、［設定］→［OpenFocusの場所］で指定してください",
                "OpenFocus not found. Install OpenFocus first, then set it in Settings > OpenFocus location"));

        if (total > 0)
        {
            FolderText.Text = OutputFolder;
            if (!_nameEdited) SetNameText(Path.GetFileName(ProposeOutput(DateTime.Now)));
            var output = CurrentOutputPath(DateTime.Now, out var nameError);
            if (nameError != null) warnings.Add(nameError);
            NameBox.ToolTip = output != null && _nameEdited && !NameBox.Text.Trim().Equals(Path.GetFileName(output), StringComparison.OrdinalIgnoreCase)
                ? T($"保存するファイル名：{Path.GetFileName(output)}", $"File name to save: {Path.GetFileName(output)}")
                : T("保存するファイル名。拡張子を省くと保存形式の拡張子を付けます。.jpg などの画像の拡張子を入力すると、その形式で保存します。",
                    "File name to save. Without an extension, the extension of the selected format is added. If you type an image extension such as .jpg, the file is saved in that format.");
            CommandText.Text = output == null ? "" : StackOptions.CommandLineForDisplay(_settings.OpenFocusPath,
                StackOptions.CliArguments(T("<作業フォルダー>", "<work folder>"), output, SelectedMethod, SelectedAlignment));
        }
        else
        {
            FolderText.Text = "";
            SetNameText("");
            CommandText.Text = "";
        }
        WarningText.Text = string.Join(T("　", "   "), warnings);
        WarningText.ToolTip = warnings.Count > 0 ? string.Join(Environment.NewLine, warnings) : null;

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
            outcome = RunOutcome.Fail(T("合成の準備中にエラーが発生しました。", "An error occurred while preparing to stack.") + Environment.NewLine + ex.Message);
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
        MessageBox.Show(this, outcome.Message, T("OpenFocusBridge：合成できませんでした", "OpenFocusBridge: stacking failed"), MessageBoxButton.OK, MessageBoxImage.Error);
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
        SetStage(T("作業フォルダーを準備しています", "Preparing the work folder"));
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
            SetStage(T("OpenFocusを起動しています", "Starting OpenFocus"));
            var progress = new Progress<OpenFocusRunner.Progress>(p => SetStage(p.Text));
            var r = await OpenFocusRunner.RunAsync(_settings.OpenFocusPath, args, progress, cancel);

            if (r.Cancelled)
            {
                DeletePartialOutput(output);
                return RunOutcome.Cancel();
            }
            if (r.StartError != null)
                return RunOutcome.Fail(T("OpenFocusを起動できませんでした。", "Could not start OpenFocus.") + $"{nl}{_settings.OpenFocusPath}{nl}{r.StartError}");

            var ok = r.ExitCode == 0 && r.DoneOk != false && File.Exists(output) && new FileInfo(output).Length > 0;
            if (ok) return RunOutcome.Ok();

            DeletePartialOutput(output);
            var why = r.ExitCode switch
            {
                0 => File.Exists(output) ? T("出力ファイルが空でした。", "The output file was empty.") : T("出力ファイルが作られませんでした。", "The output file was not created."),
                2 => T("OpenFocusが引数を受け付けませんでした（終了コード 2）。", "OpenFocus did not accept the arguments (exit code 2)."),
                _ => T($"OpenFocusが処理に失敗しました（終了コード {r.ExitCode}）。", $"OpenFocus failed (exit code {r.ExitCode})."),
            };
            var tail = r.StdErrTail.Count > 0 ? nl + nl + T("OpenFocusの出力（最後の部分）：", "OpenFocus output (last lines):") + nl + string.Join(nl, r.StdErrTail.TakeLast(8)) : "";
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
            MessageBox.Show(this, T("合成結果はCapture Oneへ取り込みますが、中間ファイルを写せませんでした。", "The result will be imported into Capture One, but the intermediate files could not be copied.") + Environment.NewLine + ex.Message,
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
        CancelButton.IsEnabled = true;
        UpdateButtonTexts();
        RunPanel.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        CommandText.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        if (running) SetStage(T("準備しています", "Preparing"));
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
            MessageBox.Show(this, T("Capture Oneへ結果を返せませんでした。", "Could not return the result to Capture One.") + Environment.NewLine + ex.Message, "OpenFocusBridge",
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
            SetStage(T("中止しています", "Stopping"));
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
            var list = string.Join(nl, result.Failed.Take(10).Select(f => $"{Path.GetFileName(f.Path)}{T("：", ": ")}{f.Reason}"));
            if (result.Failed.Count > 10) list += nl + T($"ほか{result.Failed.Count - 10}件", $"and {result.Failed.Count - 10} more");
            MessageBox.Show(this, T($"中間ファイルを{result.Deleted.Count}件削除しましたが、{result.Failed.Count}件は削除できませんでした。",
                $"Deleted {result.Deleted.Count} intermediate file(s), but {result.Failed.Count} could not be deleted.") + nl + nl + list,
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
            MessageBox.Show(this, T("設定を保存できませんでした。", "Could not save the settings.") + Environment.NewLine + ex.Message, "OpenFocusBridge",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
