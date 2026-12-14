using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OpenFocusBridge.Core;

/// <summary>画像のヘッダーから読んだ基本情報。</summary>
public sealed record ImageInfo(int Width, int Height, int BitsPerPixel, string PixelFormat)
{
    public string Resolution => $"{Width}×{Height}";
}

public sealed class ImageProbeResult
{
    public ImageInfo? Info { get; init; }
    public string? Error { get; init; }
    public long FileSize { get; init; }
    public DateTime? Modified { get; init; }
}

/// <summary>WIC（WPFのBitmapDecoder）で画素を展開せずに解像度・画素形式を読む。</summary>
public static class ImageProbe
{
    public static ImageProbeResult Probe(string path)
    {
        FileInfo fi;
        try
        {
            fi = new FileInfo(path);
            if (!fi.Exists) return new ImageProbeResult { Error = "見つからない" };
        }
        catch (Exception ex) { return new ImageProbeResult { Error = ex.Message }; }

        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var dec = BitmapDecoder.Create(fs,
                BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.None);
            var f = dec.Frames[0];
            var info = new ImageInfo(f.PixelWidth, f.PixelHeight, f.Format.BitsPerPixel, Describe(f.Format));
            return new ImageProbeResult { Info = info, FileSize = fi.Length, Modified = fi.LastWriteTime };
        }
        catch (Exception)
        {
            return new ImageProbeResult { Error = "画像として読めない", FileSize = fi.Length, Modified = fi.LastWriteTime };
        }
    }

    /// <summary>画素形式を「16bit RGB」のような短い表記にする。</summary>
    public static string Describe(PixelFormat f)
    {
        if (f == PixelFormats.Rgb48 || f == PixelFormats.Prgba64 || f == PixelFormats.Rgba64) return f == PixelFormats.Rgb48 ? "16bit RGB" : "16bit RGBA";
        if (f == PixelFormats.Rgb24 || f == PixelFormats.Bgr24 || f == PixelFormats.Bgr32) return "8bit RGB";
        if (f == PixelFormats.Bgra32 || f == PixelFormats.Pbgra32) return "8bit RGBA";
        if (f == PixelFormats.Gray16) return "16bit グレー";
        if (f == PixelFormats.Gray8) return "8bit グレー";
        if (f == PixelFormats.Cmyk32) return "8bit CMYK";
        if (f == PixelFormats.Rgba128Float || f == PixelFormats.Rgb128Float || f == PixelFormats.Prgba128Float) return "32bit 浮動小数";
        if (f == PixelFormats.Indexed8 || f == PixelFormats.Indexed4 || f == PixelFormats.Indexed2 || f == PixelFormats.Indexed1) return "インデックス";
        return $"{f.BitsPerPixel}bpp";
    }
}
