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
    var outPath = StackOptions.ProposeOutputPath(@"C:\d\img_001.tif", tiff, p => p == @"C:\d\img_001_stack.tif");
    Check(outPath == @"C:\d\img_001_stack (2).tif", $"保存先の案と同名回避（{outPath}）");
    var args2 = StackOptions.CliArguments(@"C:\t", @"C:\d\o.tif", StackOptions.MethodOrDefault("B"));
    Check(args2.SequenceEqual(["-i", @"C:\t", "-o", @"C:\d\o.tif", "-m", "openfocus_b"]), "CLI引数（方式B）");
    Check(StackOptions.MethodOrDefault("Z").Id == "A" && StackOptions.FormatOrDefault(null).Id == "TIFF", "未知の値は既定（A・TIFF）");

    // --- AppSettings ---
    var sp = Path.Combine(work, "settings.json");
    new AppSettings { MethodId = "C", FormatId = "PNG" }.Save(sp);
    var loaded = AppSettings.Load(sp);
    Check(loaded.MethodId == "C" && loaded.FormatId == "PNG", "前回の選択を保存・読込");
    File.WriteAllText(sp, "{\"MethodId\":\"X\",\"FormatId\":\"GIF\"}");
    loaded = AppSettings.Load(sp);
    Check(loaded.MethodId == "A" && loaded.FormatId == "TIFF", "不正な設定値は既定へ戻す");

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
