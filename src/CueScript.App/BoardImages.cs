using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using CueScript;

namespace CueScript.App;

/// <summary>A picture read from disk at working size, with the blur step already done for the sketch.</summary>
internal sealed class LoadedBoardImage : IDisposable
{
    public LoadedBoardImage(Bitmap original, PencilSketchSource source, int blurRadius, int maxDimension)
    {
        Original = original;
        Source = source;
        BlurRadius = blurRadius;
        MaxDimension = maxDimension;
    }

    public Bitmap Original { get; }

    public PencilSketchSource Source { get; }

    public int BlurRadius { get; }

    public int MaxDimension { get; }

    public void Dispose() => Original.Dispose();
}

/// <summary>Reads PNG, JPG, and BMP files with GDI+ and prepares them for the sketch filter.</summary>
internal static class BoardImageLoader
{
    public static LoadedBoardImage Load(string path, BoardSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        using var stream = File.OpenRead(path);
        using var source = Image.FromStream(stream);
        var (width, height) = BoardGeometry.ScaleToMaxDimension(source.Width, source.Height, settings.SketchMaxDimension);

        var original = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        try
        {
            using (var graphics = Graphics.FromImage(original))
            {
                graphics.Clear(Color.White);
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(source, 0, 0, width, height);
            }

            var gray = PencilSketch.ToGrayscale(BoardBitmaps.CopyBgra(original), width, height);
            var prepared = PencilSketch.Prepare(gray, width, height, settings.SketchBlurRadius);
            return new LoadedBoardImage(original, prepared, settings.SketchBlurRadius, settings.SketchMaxDimension);
        }
        catch
        {
            original.Dispose();
            throw;
        }
    }
}

/// <summary>Moves 32bpp ARGB pixels between a bitmap and a BGRA byte array with LockBits.</summary>
internal static class BoardBitmaps
{
    public static byte[] CopyBgra(Bitmap bitmap)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        var rowBytes = bitmap.Width * PencilSketch.BytesPerPixel;
        var pixels = new byte[rowBytes * bitmap.Height];
        var data = bitmap.LockBits(
            new Rectangle(0, 0, bitmap.Width, bitmap.Height),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb);
        try
        {
            for (var y = 0; y < bitmap.Height; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), pixels, y * rowBytes, rowBytes);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return pixels;
    }

    public static void WriteBgra(Bitmap bitmap, byte[] bgra)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        ArgumentNullException.ThrowIfNull(bgra);
        var rowBytes = bitmap.Width * PencilSketch.BytesPerPixel;
        if (bgra.Length < rowBytes * bitmap.Height)
        {
            throw new ArgumentException("Pixel buffer is smaller than the bitmap.", nameof(bgra));
        }

        var data = bitmap.LockBits(
            new Rectangle(0, 0, bitmap.Width, bitmap.Height),
            ImageLockMode.WriteOnly,
            PixelFormat.Format32bppArgb);
        try
        {
            for (var y = 0; y < bitmap.Height; y++)
            {
                Marshal.Copy(bgra, y * rowBytes, IntPtr.Add(data.Scan0, y * data.Stride), rowBytes);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}
