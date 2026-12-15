using System.Collections.Concurrent;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OpenFocusBridge.Core;

// UIを使わない検証。失敗があれば終了コード1。
int failed = 0;
void Check(bool ok, string name)
{
    Console.WriteLine($"{(ok ? "OK  " : "NG  ")}{name}");
    if (!ok) failed++;
}

var work = Path.Combine(Path.GetTempPath(), "OpenFocusBridge.Checks-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(work);
try
{
    // --- InputFiles ---
    var full = InputFiles.ToFullPaths(["a.tif", "", "  ", "\"C:\\x\\b.TIF\""], @"C:\base");
    Check(full.SequenceEqual([@"C:\base\a.tif", @"C:\x\b.TIF"]), "相対パスを呼び出し元のフォルダー基準で完全なパスにする・空を捨てる");

    var merged = InputFiles.Merge([@"C:\d\img_010.tif", @"C:\d\img_002.tif"], [@"C:\d\IMG_002.TIF", @"C:\d\img_001.tif", @"C:\e\img_001.tif"]);
    Check(merged.SequenceEqual([@"C:\d\img_001.tif", @"C:\e\img_001.tif", @"C:\d\img_002.tif", @"C:\d\img_010.tif"]),
        "重複（大文字小文字無視）を除き、ファイル名→パスの順に並べる");
    Check(InputFiles.IsImageExtension("x.TIFF") && !InputFiles.IsImageExtension("x.cr3"), "拡張子の判定");

    // --- ImageProbe ---
    string tif16 = Path.Combine(work, "s16.tif");
    Save(tif16, 64, 48, PixelFormats.Rgb48, new TiffBitmapEncoder());
    string jpg = Path.Combine(work, "s8.jpg");
    Save(jpg, 120, 80, PixelFormats.Bgr24, new JpegBitmapEncoder());
    string broken = Path.Combine(work, "broken.tif");
    File.WriteAllText(broken, "not an image");

    var p16 = ImageProbe.Probe(tif16);
    Check(p16.Info is { Width: 64, Height: 48, PixelFormat: "16bit RGB" } && p16.FileSize > 0, $"16bit TIFFの解像度・形式（{p16.Info?.Resolution} {p16.Info?.PixelFormat}）");
    var p8 = ImageProbe.Probe(jpg);
    Check(p8.Info is { Width: 120, Height: 80, PixelFormat: "8bit RGB" }, $"JPEGの解像度・形式（{p8.Info?.Resolution} {p8.Info?.PixelFormat}）");
    Check(ImageProbe.Probe(broken).Error == "画像として読めない", "壊れたファイルは読めないと判定");
    Check(ImageProbe.Probe(Path.Combine(work, "none.tif")).Error == "見つからない", "存在しないファイル");

    // --- StackOptions ---
    var tiff = StackOptions.FormatOrDefault("TIFF");
    var stamp = new DateTime(2026, 12, 14, 20, 30, 15);
    var outPath = StackOptions.ProposeOutputPath(@"E:\d", @"C:\t\XT501277.tif", @"C:\t\XT501280.tif", tiff, stamp,
        p => p == @"E:\d\XT501277-XT501280_stack-20261214-203015.tif");
    Check(outPath == @"E:\d\XT501277-XT501280_stack-20261214-203015 (2).tif", $"保存先：先頭-末尾_stack-日時、同名回避（{outPath}）");
    var args2 = StackOptions.CliArguments(@"C:\t", @"C:\d\o.tif", StackOptions.MethodOrDefault("B"), StackOptions.AlignmentOrDefault(null));
    Check(args2.SequenceEqual(["-i", @"C:\t", "-o", @"C:\d\o.tif", "-m", "openfocus_b", "-a", "ecc", "--frame-order", "name", "--json-progress"]),
        "CLI引数（方式B・位置合わせの既定ECC）");
    Check(StackOptions.MethodOrDefault("Z").Id == "A" && StackOptions.FormatOrDefault(null).Id == "TIFF" && StackOptions.AlignmentOrDefault("x").Id == "ecc",
        "未知の値は既定（A・TIFF・ECC）");
    Check(StackOptions.Alignments.Select(a => a.CliValue).SequenceEqual(["none", "ecc", "homography", "both", "openfocus"]), "位置合わせはOpenFocusの -a の選択肢");
    string? fnErr;
    Check(StackOptions.ResolveFileName("合成 結果", tiff, out fnErr) == "合成 結果.tif" && fnErr == null, "拡張子のない名前には保存形式の拡張子を付ける");
    Check(StackOptions.ResolveFileName(" a.v2 ", tiff, out _) == "a.v2.tif", "画像以外の拡張子は名前の一部として扱い、保存形式の拡張子を付ける");
    Check(StackOptions.ResolveFileName("abc.JPG", tiff, out _) == "abc.JPG" && StackOptions.ResolveFileName("x.tiff", StackOptions.FormatOrDefault("PNG"), out _) == "x.tiff",
        "画像の拡張子を入力したらそのまま（その形式で保存）");
    Check(StackOptions.ResolveFileName("abc.", tiff, out _) == "abc.tif", "末尾のピリオドは取り除く");
    Check(StackOptions.ResolveFileName("a/b", tiff, out fnErr) == null && fnErr!.Contains("使えない文字")
          && StackOptions.ResolveFileName("a:b", tiff, out _) == null && StackOptions.ResolveFileName("  ", tiff, out _) == null
          && StackOptions.ResolveFileName("con.tif", tiff, out _) == null && StackOptions.ResolveFileName("COM1", tiff, out _) == null,
        "使えない名前（記号・空・予約名）は拒否");
    Check(StackOptions.ReplaceImageExtension("abc.tif", StackOptions.FormatOrDefault("PNG")) == "abc.png"
          && StackOptions.ReplaceImageExtension("abc", StackOptions.FormatOrDefault("PNG")) == "abc"
          && StackOptions.ReplaceImageExtension("a.v2", StackOptions.FormatOrDefault("PNG")) == "a.v2", "保存形式の切り替えで画像の拡張子だけを置き換える");

    // --- 保存形式とCapture One（1.5.2、設計.md §3「保存形式とCapture One」） ---
    Check(StackOptions.FormatsFor(true).Select(f => f.Id).SequenceEqual(["TIFF", "PNG", "JPEG"])
          && StackOptions.FormatsFor(false).Select(f => f.Id).SequenceEqual(["TIFF", "PNG", "JPEG", "BMP", "WEBP"]),
        "Capture Oneから開いたときはTIFF・PNG・JPEGだけ、直接起動は5形式");
    Check(StackOptions.FormatOrDefault("WEBP", forC1: true).Id == "TIFF" && StackOptions.FormatOrDefault("BMP", forC1: true).Id == "TIFF"
          && StackOptions.FormatOrDefault("PNG", forC1: true).Id == "PNG" && StackOptions.FormatOrDefault("WEBP").Id == "WEBP",
        "記録がBMP・WebPでも、Capture Oneから開いたときはTIFF（直接起動ではそのまま）");
    Check(StackOptions.ResolveFileName("x.bmp", tiff, out fnErr, forC1: true) == null && fnErr!.Contains("Capture One")
          && StackOptions.ResolveFileName("x.WebP", tiff, out _, forC1: true) == null,
        "Capture Oneから開いたとき、.bmp・.webp の名前は拒否");
    Check(StackOptions.ResolveFileName("x.jpeg", tiff, out _, forC1: true) == "x.jpeg" && StackOptions.ResolveFileName("x.TIFF", tiff, out _, forC1: true) == "x.TIFF"
          && StackOptions.ResolveFileName("x.png", tiff, out _, forC1: true) == "x.png" && StackOptions.ResolveFileName("x", StackOptions.FormatOrDefault("JPEG", true), out _, forC1: true) == "x.jpg"
          && StackOptions.ResolveFileName("x.bmp", tiff, out _) == "x.bmp",
        "Capture Oneが取り込める拡張子は従来どおり、直接起動では .bmp も可");

    // --- 古いタスク・結果ファイルの削除（1.5.3、設計.md §5「ログと一時ファイルの整理」） ---
    {
        var tf = Path.Combine(work, "tempfiles");
        Directory.CreateDirectory(tf);
        var now = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
        string Make(string name, int daysOld, bool readOnly = false)
        {
            var p = Path.Combine(tf, name);
            File.WriteAllText(p, "x");
            File.SetLastWriteTimeUtc(p, now.AddDays(-daysOld));
            if (readOnly) File.SetAttributes(p, FileAttributes.ReadOnly);
            return p;
        }
        var oldTask = Make("c1-a.task", 31); var oldResult = Make("c1-a.result", 40, readOnly: true);
        var oldTmp = Make("c1-b.task.tmp", 31); var oldRtmp = Make("c1-b.result.tmp", 31);
        var newTask = Make("c1-c.task", 29); var newResult = Make("c1-c.result", 0);
        var other = Make("other.task", 90); var otherExt = Make("c1-d.txt", 90); var settingsLike = Make("settings.json", 90);
        Directory.CreateDirectory(Path.Combine(tf, "c1-dir.task"));
        Directory.SetLastWriteTimeUtc(Path.Combine(tf, "c1-dir.task"), now.AddDays(-90));
        int n = TempFiles.DeleteOld(tf, TempFiles.MaxAge, now);
        Check(n == 4 && !File.Exists(oldTask) && !File.Exists(oldResult) && !File.Exists(oldTmp) && !File.Exists(oldRtmp),
            $"30日より古い c1-*.task・.result・.tmp を消す（{n}件、読み取り専用も）");
        Check(File.Exists(newTask) && File.Exists(newResult) && File.Exists(other) && File.Exists(otherExt) && File.Exists(settingsLike)
              && Directory.Exists(Path.Combine(tf, "c1-dir.task")),
            "30日以内のもの・名前が違うもの・フォルダーは残す");
        Check(TempFiles.DeleteOld(Path.Combine(tf, "none"), TempFiles.MaxAge, now) == 0 && TempFiles.MaxAge == TimeSpan.FromDays(30),
            "フォルダーがなければ何もしない・保持は30日");
    }

    // --- AppSettings ---
    var sp = Path.Combine(work, "settings.json");
    new AppSettings { MethodId = "C", FormatId = "PNG", AlignmentId = "openfocus" }.Save(sp);
    var loaded = AppSettings.Load(sp);
    Check(loaded.MethodId == "C" && loaded.FormatId == "PNG" && loaded.AlignmentId == "openfocus", "前回の選択（方式・保存形式・位置合わせ）を保存・読込");
    File.WriteAllText(sp, "{\"MethodId\":\"X\",\"FormatId\":\"GIF\",\"AlignmentId\":\"zzz\"}");
    loaded = AppSettings.Load(sp);
    Check(loaded.MethodId == "A" && loaded.FormatId == "TIFF" && loaded.AlignmentId == "ecc", "不正な設定値は既定へ戻す");
    new AppSettings { WindowLeft = -1200, WindowTop = 50, WindowWidth = 900, WindowHeight = 500, WindowMaximized = true, ColumnWidths = [44, 300.5, 100] }.Save(sp);
    loaded = AppSettings.Load(sp);
    Check(loaded.WindowLeft == -1200 && loaded.WindowTop == 50 && loaded.WindowWidth == 900 && loaded.WindowHeight == 500 && loaded.WindowMaximized
          && loaded.ColumnWidths!.SequenceEqual([44, 300.5, 100]), "画面の位置・大きさ・最大化と列幅を保存・読込");
    File.WriteAllText(sp, "{\"WindowWidth\":-5,\"WindowHeight\":300,\"ColumnWidths\":[10,-1]}");
    loaded = AppSettings.Load(sp);
    Check(loaded.WindowWidth == null && loaded.ColumnWidths == null, "不正な位置・列幅は捨てる");
    File.WriteAllText(sp, "{\"MethodId\":\"B\"}");
    Check(AppSettings.Load(sp).AlignmentId == "ecc", "位置合わせの記録がない古い設定はECC");

    var fresh = AppSettings.Load(Path.Combine(work, "none.json"));
    Check(fresh.DeleteIntermediates && fresh.OpenFocusPath == @"C:\Program Files\OpenFocus\OpenFocus.exe", "既定：中間ファイルを削除・OpenFocusの既定の場所");
    new AppSettings { DeleteIntermediates = false, OpenFocusPath = @"D:\x\OpenFocus.exe" }.Save(sp);
    loaded = AppSettings.Load(sp);
    Check(!loaded.DeleteIntermediates && loaded.OpenFocusPath == @"D:\x\OpenFocus.exe", "削除のチェックとOpenFocusの場所を保存・読込");
    File.WriteAllText(sp, "{\"OpenFocusPath\":\"  \"}");
    Check(AppSettings.Load(sp).OpenFocusPath == AppSettings.DefaultOpenFocusPath, "空のOpenFocusの場所は既定へ戻す");
    Check(StackOptions.Formats.Select(f => f.Extension).SequenceEqual([".tif", ".png", ".jpg", ".bmp", ".webp"]), "保存形式はOpenFocusの出力形式（TIFF/PNG/JPEG/BMP/WebP）");
    var cmd = StackOptions.CommandLineForDisplay(AppSettings.DefaultOpenFocusPath,
        StackOptions.CliArguments(@"C:\t", @"C:\d\o.tif", StackOptions.MethodOrDefault("A"), StackOptions.AlignmentOrDefault("none")));
    Check(cmd == "\"C:\\Program Files\\OpenFocus\\OpenFocus.exe\" -i C:\\t -o C:\\d\\o.tif -m openfocus_a -a none --frame-order name --json-progress",
        $"表示用のコマンド行（{cmd}）");

    // --- WorkFolder（ハードリンクの作業フォルダー） ---
    var wsrc = Path.Combine(work, "wf 画像");
    Directory.CreateDirectory(wsrc);
    string[] wIn = [Path.Combine(wsrc, "b.tif"), Path.Combine(wsrc, "a.tif"), Path.Combine(wsrc, "ro.tif")];
    foreach (var f in wIn) File.WriteAllText(f, Path.GetFileName(f));
    File.SetAttributes(wIn[2], FileAttributes.ReadOnly);
    var stale = Path.Combine(wsrc, WorkFolder.Prefix + "old");
    Directory.CreateDirectory(stale); File.WriteAllText(Path.Combine(stale, "x.tif"), "x");
    Directory.SetCreationTime(stale, DateTime.Now.AddHours(-7));
    var recent = Path.Combine(wsrc, WorkFolder.Prefix + "recent");
    Directory.CreateDirectory(recent);
    string wfPath;
    using (var wf = WorkFolder.Create(wIn))
    {
        wfPath = wf.Path;
        Check(Path.GetDirectoryName(wf.Path) == wsrc && Path.GetFileName(wf.Path).StartsWith(WorkFolder.Prefix)
              && new DirectoryInfo(wf.Path).Attributes.HasFlag(FileAttributes.Hidden), "作業フォルダーは先頭の画像のフォルダーに隠しで作る");
        Check(Directory.GetFiles(wf.Path).Select(Path.GetFileName).Order(StringComparer.Ordinal).SequenceEqual(["0001_b.tif", "0002_a.tif", "0003_ro.tif"]),
            "一覧の順に 0001_元の名前 でハードリンクする");
        File.AppendAllText(wf.Links[0], "+");
        Check(File.ReadAllText(wIn[0]) == "b.tif+", "作業フォルダーの中身は元の画像へのハードリンク");
        Check(!Directory.Exists(stale) && Directory.Exists(recent), "6時間より古い作業フォルダーだけを消す");
    }
    Check(!Directory.Exists(wfPath) && wIn.All(File.Exists), "作業フォルダーはフォルダーごと消え、元の画像は残る");
    Check(File.GetAttributes(wIn[2]).HasFlag(FileAttributes.ReadOnly), "読み取り専用の画像の属性は元のまま");
    File.SetAttributes(wIn[2], FileAttributes.Normal);
    try
    {
        WorkFolder.Create([wIn[0], @"Z:\nowhere\x.tif"]);
        Check(false, "作れないハードリンクはエラー");
    }
    catch (IOException ex)
    {
        Check(ex.Message.Contains("ハードリンク") && Directory.GetDirectories(wsrc, WorkFolder.Prefix + "2*").Length == 0,
            "ハードリンクを作れなければエラーにし、作りかけの作業フォルダーを消す");
    }
    Check(!WorkFolder.TryDeleteDirectory(wsrc) && Directory.Exists(wsrc), "作業フォルダーの名前でないフォルダーは消さない");

    // --- OpenFocusRunner（進捗の読み取り） ---
    var rr = new OpenFocusRunner.Result();
    Check(OpenFocusRunner.ParseEvent("{\"event\": \"load\", \"done\": 1, \"total\": 1, \"frames\": 3}")?.Text.Contains("3枚") == true, "進捗：読み込み");
    OpenFocusRunner.ParseEvent("{\"event\": \"done\", \"ok\": true, \"exit_code\": 0, \"outputs\": [\"C:\\\\o\\\\r.tif\"]}", rr);
    Check(rr.DoneOk == true && rr.Outputs.SequenceEqual([@"C:\o\r.tif"]), "進捗：done の ok と出力");
    Check(OpenFocusRunner.ParseEvent("Loaded 3 image(s)") == null, "JSONでない行は無視");

    // --- IntermediateFiles ---
    var del = Path.Combine(work, "del");
    Directory.CreateDirectory(del);
    string[] inter = [Path.Combine(del, "a.tif"), Path.Combine(del, "b.TIFF"), Path.Combine(del, "c.jpg")];
    foreach (var f in inter) File.WriteAllText(f, "x");
    string raw = Path.Combine(del, "orig.CR3"), keep = Path.Combine(del, "other.tif");
    File.WriteAllText(raw, "x"); File.WriteAllText(keep, "x");
    string locked = Path.Combine(del, "locked.tif");
    File.WriteAllText(locked, "x");
    IntermediateFiles.Result dr;
    using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.Read))
        dr = IntermediateFiles.Delete([.. inter, raw, locked, Path.Combine(del, "missing.tif"), inter[0].ToUpperInvariant()]);
    Check(inter.All(f => !File.Exists(f)) && dr.Deleted.Count == 3, "受け取った画像ファイルを削除");
    Check(File.Exists(raw), "画像の拡張子でないファイル（RAW）は削除しない");
    Check(File.Exists(keep), "受け取っていないファイルは削除しない");
    Check(dr.Failed.Count == 1 && dr.Failed[0].Path == locked && File.Exists(locked), "使用中で削除できないファイルは失敗として返す");

    // --- C1TaskFile（Capture Oneプラグインとの受け渡し） ---
    var c1 = Path.Combine(work, "c1");
    Directory.CreateDirectory(c1);
    var task = new C1TaskFile.Task { DestinationFolder = @"D:\結果 フォルダー", ResultPath = Path.Combine(c1, "r.result"), DocumentType = "PluginTaskDocumentTypeCatalog" };
    task.Files.AddRange([@"C:\T\a=1.tif", @"C:\T\日本語 b.tif"]);
    C1TaskFile.WriteTask(Path.Combine(c1, "t.task"), task);
    var task2 = C1TaskFile.ReadTask(Path.Combine(c1, "t.task"));
    Check(task2.DestinationFolder == task.DestinationFolder && task2.ResultPath == task.ResultPath && task2.Files.SequenceEqual(task.Files),
        "タスクファイルの往復（日本語・空白・=を含むパス）");
    // プラグイン側（net472）の書式と同じ文字列を読めること
    File.WriteAllText(Path.Combine(c1, "p.task"), "version=1\ndest=C:\\D\nresult=C:\\R.result\ndoctype=\nfile=C:\\x.tif\nfile=C:\\y.tif\n", new System.Text.UTF8Encoding(false));
    var fromPlugin = C1TaskFile.ReadTask(Path.Combine(c1, "p.task"));
    Check(fromPlugin.Files.Count == 2 && fromPlugin.DestinationFolder == @"C:\D", "プラグインが書いた形式のタスクを読める");
    var res = new C1TaskFile.Result { Status = C1TaskFile.StatusError, Message = "行1\r\n行2" };
    res.Images.Add(@"C:\o\out.tif");
    C1TaskFile.WriteResult(task.ResultPath, res);
    var res2 = C1TaskFile.ReadResult(task.ResultPath);
    Check(res2.Status == "error" && res2.Message == "行1  行2" && res2.Images.SequenceEqual([@"C:\o\out.tif"]), "結果ファイルの往復（メッセージの改行は1行にする）");
    bool threw = false;
    File.WriteAllText(Path.Combine(c1, "bad.task"), "version=1\nfile=C:\\x.tif\n");
    try { C1TaskFile.ReadTask(Path.Combine(c1, "bad.task")); } catch (InvalidDataException) { threw = true; }
    Check(threw, "result のないタスクは読み込みエラー");
    var keepSrc = Path.Combine(c1, "src"); var keepDst = Path.Combine(c1, "dst");
    Directory.CreateDirectory(keepSrc); Directory.CreateDirectory(keepDst);
    File.WriteAllText(Path.Combine(keepSrc, "v1.tif"), "1"); File.WriteAllText(Path.Combine(keepSrc, "v2.tif"), "2");
    File.WriteAllText(Path.Combine(keepDst, "v1.tif"), "old");
    File.WriteAllText(Path.Combine(keepDst, "v1_ofb-20261214-201918.tif"), "old");
    var kept = C1TaskFile.CopyInputsForKeeping([Path.Combine(keepSrc, "v1.tif"), Path.Combine(keepSrc, "v2.tif"), Path.Combine(keepSrc, "none.tif")], keepDst,
        new DateTime(2026, 12, 14, 20, 19, 18));
    Check(kept.Select(Path.GetFileName).SequenceEqual(["v1_ofb-20261214-201918 (2).tif", "v2_ofb-20261214-201918.tif"])
          && File.ReadAllText(Path.Combine(keepDst, "v1.tif")) == "old" && File.ReadAllText(Path.Combine(keepDst, "v1_ofb-20261214-201918.tif")) == "old",
        "中間ファイルを残すときは結果フォルダーへ操作ごとの名前で写す（元の名前・既存は使わない）");

    // --- SingleInstance ---
    var name = "OpenFocusBridge.Checks-" + Guid.NewGuid().ToString("N");
    using (var primary = new SingleInstance(name))
    {
        var got = new ConcurrentBag<string>();
        primary.FilesReceived += ps => { foreach (var p in ps) got.Add(p); };
        using var secondary = new SingleInstance(name);
        Check(primary.IsPrimary && !secondary.IsPrimary, "2つ目は二次インスタンスになる");

        // 二次が先に送り始めても、一次の待ち受け開始後に届く（再試行）。
        var early = Task.Run(() => secondary.SendToPrimary([@"C:\early.tif"]));
        Thread.Sleep(300);
        primary.StartServer();
        // 120枚を40プロセス相当で並行送信。
        var sends = Enumerable.Range(0, 40).Select(k => Task.Run(() =>
            secondary.SendToPrimary(Enumerable.Range(0, 3).Select(j => $@"C:\p\img_{k * 3 + j:000}.tif").ToList()))).ToArray();
        Task.WaitAll([early, .. sends]);
        var deadline = DateTime.Now.AddSeconds(5);
        while (got.Count < 121 && DateTime.Now < deadline) Thread.Sleep(50);
        Check(early.Result && sends.All(t => t.Result), "送信がすべて成功");
        Check(got.Count == 121 && got.Distinct().Count() == 121, $"並行送信を取りこぼさず集約（{got.Count}/121）");
    }
    using (var again = new SingleInstance(name))
        Check(again.IsPrimary, "一次の終了後は次の起動が一次になる");

    // --- 言語（1.5.0） ---
    Check(Lang.Resolve("ja") == "ja" && Lang.Resolve("en") == "en", "言語の設定値をそのまま使う");
    Check(Lang.ForCulture(new System.Globalization.CultureInfo("ja-JP")) == "ja" && Lang.ForCulture(new System.Globalization.CultureInfo("en-US")) == "en"
          && Lang.ForCulture(new System.Globalization.CultureInfo("de-DE")) == "en", "未設定ならWindowsの表示言語（日本語以外は英語）");
    var lp = Path.Combine(work, "lang.json");
    new AppSettings { Language = "en" }.Save(lp);
    Check(AppSettings.Load(lp).Language == "en", "言語の記録の往復");
    File.WriteAllText(lp, "{\"Language\":\"fr\"}");
    Check(AppSettings.Load(lp).Language == null, "知らない言語は未設定に戻す");
    Check(AppSettings.Load(Path.Combine(work, "none2.json")).Language == null, "言語の既定は未設定");
    var prevLang = Lang.Current;
    try
    {
        Lang.Current = "en";
        var fmtTif = StackOptions.FormatOrDefault("TIFF");
        Check(StackOptions.MethodOrDefault("B").Label == "OpenFocus B (depth map)" && StackOptions.AlignmentOrDefault("none").Label == "None"
              && fmtTif.Label == "TIFF (.tif)", "英語の選択肢");
        StackOptions.ResolveFileName("a:b", fmtTif, out var enErr);
        Check(enErr?.StartsWith("The file name contains") == true, $"英語のエラー（{enErr}）");
        Check(ImageProbe.Probe(broken).Error == "Not a readable image" && ImageProbe.Probe(Path.Combine(work, "none.tif")).Error == "Not found", "英語の読み取りエラー");
        Check(OpenFocusRunner.ParseEvent("{\"event\": \"load\", \"frames\": 3}")?.Text.Contains("(3 images)") == true, "英語の進捗");
        var p16en = ImageProbe.Probe(tif16);
        Lang.Current = "ja";
        Check(p16en.Info?.PixelFormat == "16bit RGB" && StackOptions.AlignmentOrDefault("none").Label == "なし", "切り替え後は日本語に戻る");
        Lang.Current = "xx";
        Check(Lang.Current == "ja", "不明な言語は日本語として扱う");
    }
    finally { Lang.Current = prevLang; }
}
finally
{
    try { Directory.Delete(work, true); } catch { }
}

Console.WriteLine(failed == 0 ? "すべて成功" : $"失敗 {failed}件");
return failed == 0 ? 0 : 1;

static void Save(string path, int w, int h, PixelFormat fmt, BitmapEncoder enc)
{
    int stride = (w * fmt.BitsPerPixel + 7) / 8;
    var pixels = new byte[stride * h];
    new Random(1).NextBytes(pixels);
    var bmp = BitmapSource.Create(w, h, 96, 96, fmt, null, pixels, stride);
    enc.Frames.Add(BitmapFrame.Create(bmp));
    using var fs = File.Create(path);
    enc.Save(fs);
}
