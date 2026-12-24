using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ITDeviceReporting.Reporting.Handover;

namespace ITDeviceReporting.App;

/// <summary>
/// Turns the picture chosen by the user into the PNG the standard handover form needs. Empty margins are cut off and the
/// picture is redrawn, so camera data, location and other metadata in the original never reach the form.
/// </summary>
internal static class HandoverLogoProcessor
{
    private const long MaxSourceBytes = 20L * 1024 * 1024;
    private const long MaxSourcePixels = 60_000_000;
    private const int LogoMaxSide = 1200;

    /// <exception cref="InvalidDataException">The file is not a picture that can be used.</exception>
    public static HandoverBranding Create(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length == 0 || info.Length > MaxSourceBytes) throw new InvalidDataException("Logo file size is not supported.");

        try
        {
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            BitmapFrame header = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
            if ((long)header.PixelWidth * header.PixelHeight > MaxSourcePixels) throw new InvalidDataException("Logo has too many pixels.");
            bool wide = header.PixelWidth >= header.PixelHeight;
            bool shrink = Math.Max(header.PixelWidth, header.PixelHeight) > LogoMaxSide;

            stream.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (shrink && wide) image.DecodePixelWidth = LogoMaxSide;
            if (shrink && !wide) image.DecodePixelHeight = LogoMaxSide;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();

            byte[] logo = Render(TrimMargins(image), LogoMaxSide);
            if (!HandoverBrandingStore.TryReadPngSize(logo, out _, out _))
            {
                throw new InvalidDataException("Logo could not be converted.");
            }

            return new HandoverBranding { LogoPng = logo };
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException or OverflowException or System.Runtime.InteropServices.COMException)
        {
            throw new InvalidDataException("The file is not a readable picture.", ex);
        }
    }

    public static ImageSource? ToImage(byte[]? png)
    {
        if (png is not { Length: > 0 }) return null;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(png);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Cuts white or transparent edges, so the logo is as large as possible and shows no white frame on a dark page.</summary>
    private static BitmapSource TrimMargins(BitmapSource source)
    {
        var image = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int width = image.PixelWidth;
        int height = image.PixelHeight;
        int stride = width * 4;
        byte[] px = new byte[stride * height];
        image.CopyPixels(px, stride, 0);

        int left = width, top = height, right = -1, bottom = -1;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = (y * stride) + (x * 4);
                if (px[i + 3] < 16 || (px[i] > 244 && px[i + 1] > 244 && px[i + 2] > 244)) continue;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }
        }

        // An all-white logo (made for dark backgrounds) has nothing to measure; keep it as it is.
        return right < left ? source : new CroppedBitmap(image, new Int32Rect(left, top, right - left + 1, bottom - top + 1));
    }

    private static byte[] Render(BitmapSource image, int maxSide)
    {
        double scale = Math.Min(1.0, (double)maxSide / Math.Max(image.PixelWidth, image.PixelHeight));
        int width = Math.Max(1, (int)Math.Round(image.PixelWidth * scale));
        int height = Math.Max(1, (int)Math.Round(image.PixelHeight * scale));
        var area = new Rect(0, 0, width, height);

        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.DrawImage(image, area);
        }

        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(target));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }
}
