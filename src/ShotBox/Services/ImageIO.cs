using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ShotBox.Services;

public static class ImageIO
{
    public static void SavePng(BitmapSource image, string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(image));
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        enc.Save(fs);
    }

    public static BitmapSource Load(string path)
    {
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        bi.UriSource = new Uri(path, UriKind.Absolute);
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    public static BitmapSource LoadThumbnail(string path, int height)
    {
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        bi.DecodePixelHeight = height;
        bi.UriSource = new Uri(path, UriKind.Absolute);
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    /// <summary>클립보드가 다른 프로세스에 잠겨 있을 때를 대비해 몇 번 재시도한다.</summary>
    public static bool TryCopyToClipboard(BitmapSource image, int attempts = 4)
    {
        for (int i = 0; i < attempts; i++)
        {
            try
            {
                // Bgr32의 미정의 알파가 일부 앱에서 검게 보일 수 있어 알파가 채워진 Bgra32로 올린다(코드검수 L7).
                var safe = image.Format == PixelFormats.Bgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
                Clipboard.SetImage(safe);
                return true;
            }
            catch (Exception ex) when (i < attempts - 1)
            {
                _ = ex;
                Thread.Sleep(60 * (i + 1));
            }
            catch (Exception ex)
            {
                ErrorLog.Write("clipboard", ex);
            }
        }
        return false;
    }

    public static string TimestampName(string prefix = "shotbox") => $"{prefix}_{DateTime.Now:yyyy-MM-dd_HHmmss_fff}.png";

    /// <summary>원본(예: 가상 화면 전체)을 참조하는 CroppedBitmap 등을 픽셀 복사로 독립시킨다.</summary>
    public static BitmapSource Detach(BitmapSource src)
    {
        var conv = src.Format == PixelFormats.Bgra32 || src.Format == PixelFormats.Bgr32 || src.Format == PixelFormats.Pbgra32
            ? src : new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        int w = conv.PixelWidth, h = conv.PixelHeight;
        int stride = (w * conv.Format.BitsPerPixel + 7) / 8;
        var px = new byte[stride * h];
        conv.CopyPixels(px, stride, 0);
        var bs = BitmapSource.Create(w, h, 96, 96, conv.Format, null, px, stride);
        bs.Freeze();
        return bs;
    }
}
