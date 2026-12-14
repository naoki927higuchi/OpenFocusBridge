using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OpenFocusBridge.Core;

/// <summary>画像のヘッダーから読んだ基本情報。</summary>
public sealed record ImageInfo(int Width, int Height, int BitsPerPixel, System.Windows.Media.PixelFormat Format)
{
    /// <summary>「16bit RGB」のような短い表記（今の言語）。</summary>
    public string PixelFormat => ImageProbe.Describe(Format);

    public string Resolution => $"{Width}×{Height}";
}

public sealed class ImageProbeResult
{
    public ImageInfo? Info { get; init; }
    public ProbeError ErrorKind { get; init; }
    /// <summary>ErrorKind が Other のときの理由（例外のメッセージ）。</summary>
    public string? ErrorDetail { get; init; }

    /// <summary>読めなかった理由（今の言語）。読めたなら null。</summary>
    public string? Error => ErrorKind switch
    {
        ProbeError.None => null,
        ProbeError.NotFound => Lang.T("見つからない", "Not found"),
        ProbeError.NotImage => Lang.T("画像として読めない", "Not a readable image"),
        _ => ErrorDetail ?? Lang.T("読めない", "Unreadable"),
    };
    public long FileSize { get; init; }
    public DateTime? Modified { get; init; }
}

public enum ProbeError { None, NotFound, NotImage, Other }

/// <summary>WIC（WPFのBitmapDecoder）で画素を展開せずに解像度・画素形式を読む。</summary>
public static class ImageProbe
{
    public static ImageProbeResult Probe(string path)
    {
        FileInfo fi;
        try
        {
            fi = new FileInfo(path);
            if (!fi.Exists) return new ImageProbeResult { ErrorKind = ProbeError.NotFound };
        }
        catch (Exception ex) { return new ImageProbeResult { ErrorKind = ProbeError.Other, ErrorDetail = ex.Message }; }

        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var dec = BitmapDecoder.Create(fs,
                BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.None);
            var f = dec.Frames[0];
            var info = new ImageInfo(f.PixelWidth, f.PixelHeight, f.Format.BitsPerPixel, f.Format);
            return new ImageProbeResult { Info = info, FileSize = fi.Length, Modified = fi.LastWriteTime };
        }
        catch (Exception)
        {
            return new ImageProbeResult { ErrorKind = ProbeError.NotImage, FileSize = fi.Length, Modified = fi.LastWriteTime };
        }
    }

    /// <summary>画素形式を「16bit RGB」のような短い表記にする。</summary>
    public static string Describe(PixelFormat f)
    {
        if (f == PixelFormats.Rgb48 || f == PixelFormats.Prgba64 || f == PixelFormats.Rgba64) return f == PixelFormats.Rgb48 ? "16bit RGB" : "16bit RGBA";
        if (f == PixelFormats.Rgb24 || f == PixelFormats.Bgr24 || f == PixelFormats.Bgr32) return "8bit RGB";
        if (f == PixelFormats.Bgra32 || f == PixelFormats.Pbgra32) return "8bit RGBA";
        if (f == PixelFormats.Gray16) return Lang.T("16bit グレー", "16bit gray");
        if (f == PixelFormats.Gray8) return Lang.T("8bit グレー", "8bit gray");
        if (f == PixelFormats.Cmyk32) return "8bit CMYK";
        if (f == PixelFormats.Rgba128Float || f == PixelFormats.Rgb128Float || f == PixelFormats.Prgba128Float) return Lang.T("32bit 浮動小数", "32bit float");
        if (f == PixelFormats.Indexed8 || f == PixelFormats.Indexed4 || f == PixelFormats.Indexed2 || f == PixelFormats.Indexed1) return Lang.T("インデックス", "Indexed");
        return $"{f.BitsPerPixel}bpp";
    }
}
