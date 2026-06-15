using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace LineStockMonitor.Services;

public class ScreenshotService
{
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    /// <summary>
    /// 截取 LINE 聊天內容區域（排除左側聯絡人列）
    /// </summary>
    public Bitmap? CaptureLineChat(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || IsIconic(hwnd))
            return null;

        if (!GetWindowRect(hwnd, out RECT rect))
            return null;

        int winW = rect.Right - rect.Left;
        int winH = rect.Bottom - rect.Top;

        if (winW < 100 || winH < 100)
            return null;

        // 聊天區域：右側 70%，排除標題列與輸入框
        int chatX = rect.Left + (int)(winW * 0.30);
        int chatY = rect.Top + 60;
        int chatW = (int)(winW * 0.70);
        int chatH = winH - 130;

        if (chatW <= 0 || chatH <= 0)
            return null;

        var bmp = new Bitmap(chatW, chatH, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.CopyFromScreen(chatX, chatY, 0, 0, new Size(chatW, chatH));
        return bmp;
    }

    /// <summary>
    /// 截取全螢幕（偵錯用）
    /// </summary>
    public Bitmap CaptureFullWindow(IntPtr hwnd)
    {
        if (!GetWindowRect(hwnd, out RECT rect))
            return new Bitmap(1, 1);

        int w = rect.Right - rect.Left;
        int h = rect.Bottom - rect.Top;
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.CopyFromScreen(rect.Left, rect.Top, 0, 0, new Size(w, h));
        return bmp;
    }

    /// <summary>
    /// Bitmap 轉 Base64 JPEG
    /// </summary>
    public string ToBase64Jpeg(Bitmap bmp, int quality = 85)
    {
        using var ms = new MemoryStream();
        var encoderParams = new EncoderParameters(1);
        encoderParams.Param[0] = new EncoderParameter(Encoder.Quality, (long)quality);
        var jpegCodec = ImageCodecInfo.GetImageEncoders()
            .First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        bmp.Save(ms, jpegCodec, encoderParams);
        return Convert.ToBase64String(ms.ToArray());
    }

    /// <summary>
    /// 計算圖片 MD5，判斷畫面是否有變化
    /// </summary>
    public string ComputeHash(Bitmap bmp)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        var hash = MD5.HashData(ms.ToArray());
        return Convert.ToHexString(hash);
    }

    /// <summary>
    /// 儲存截圖到檔案（偵錯用）
    /// </summary>
    public void SaveDebugShot(Bitmap bmp, string folder = "debug_shots")
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"shot_{DateTime.Now:yyyyMMdd_HHmmss}.jpg");
        bmp.Save(path, ImageFormat.Jpeg);
    }
}
