namespace CueScript;

/// <summary>
/// Output of <see cref="PencilSketch.Prepare"/>: the grayscale image plus the blurred inverse
/// that the color-dodge step needs. Darkness can change without repeating the blur.
/// </summary>
public sealed record PencilSketchSource(int Width, int Height, byte[] Gray, float[] BlurredInverse);

/// <summary>
/// Light pencil-sketch filter on plain pixel arrays: grayscale, invert, Gaussian blur of the
/// inverted image, color-dodge blend, then an ink-gain curve for darkness. Pixels are BGRA
/// (the layout of a 32bpp ARGB bitmap on Windows) or 8-bit gray. No System.Drawing here,
/// so the math runs under unit tests.
/// </summary>
public static class PencilSketch
{
    public const int MaxGray = 255;
    public const int BytesPerPixel = 4;

    private const int LumaRed = 299;
    private const int LumaGreen = 587;
    private const int LumaBlue = 114;
    private const int LumaScale = 1000;
    private const float DodgeDenominatorFloor = 1e-3f;

    /// <summary>Luma of each pixel, ignoring alpha. Composite transparent images onto white first.</summary>
    public static byte[] ToGrayscale(byte[] bgra, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(bgra);
        ValidateSize(width, height);
        var count = checked(width * height);
        RequireLength(bgra, checked(count * BytesPerPixel), nameof(bgra));

        var gray = new byte[count];
        for (var i = 0; i < count; i++)
        {
            var offset = i * BytesPerPixel;
            var blue = bgra[offset];
            var green = bgra[offset + 1];
            var red = bgra[offset + 2];
            gray[i] = (byte)((red * LumaRed + green * LumaGreen + blue * LumaBlue + LumaScale / 2) / LumaScale);
        }

        return gray;
    }

    /// <summary>Expands gray values to BGRA with full alpha, for display in a 32bpp bitmap.</summary>
    public static byte[] GrayToBgra(byte[] gray)
    {
        ArgumentNullException.ThrowIfNull(gray);
        var bgra = new byte[checked(gray.Length * BytesPerPixel)];
        for (var i = 0; i < gray.Length; i++)
        {
            var offset = i * BytesPerPixel;
            bgra[offset] = gray[i];
            bgra[offset + 1] = gray[i];
            bgra[offset + 2] = gray[i];
            bgra[offset + 3] = MaxGray;
        }

        return bgra;
    }

    /// <summary>Runs the blur step once. The result is reused for every darkness value.</summary>
    public static PencilSketchSource Prepare(byte[] gray, int width, int height, int blurRadius)
    {
        ArgumentNullException.ThrowIfNull(gray);
        ValidateSize(width, height);
        RequireLength(gray, checked(width * height), nameof(gray));

        var inverted = new float[gray.Length];
        for (var i = 0; i < gray.Length; i++)
        {
            inverted[i] = MaxGray - gray[i];
        }

        var blurred = GaussianBlur(inverted, width, height, blurRadius);
        return new PencilSketchSource(width, height, gray, blurred);
    }

    /// <summary>Color-dodge blend of the gray image with its blurred inverse, then ink gain for darkness.</summary>
    public static byte[] Render(PencilSketchSource source, int darkness, double maxInkGain)
    {
        ArgumentNullException.ThrowIfNull(source);
        var gain = InkGain(darkness, maxInkGain);
        var output = new byte[source.Gray.Length];
        for (var i = 0; i < output.Length; i++)
        {
            var dodge = ColorDodge(source.Gray[i], source.BlurredInverse[i]);
            var ink = Math.Min(MaxGray, (MaxGray - dodge) * gain);
            output[i] = (byte)Math.Clamp(Math.Round(MaxGray - ink), 0, MaxGray);
        }

        return output;
    }

    /// <summary>Ink multiplier for a darkness setting: 1 at 0, <paramref name="maxInkGain"/> at 100.</summary>
    public static double InkGain(int darkness, double maxInkGain)
    {
        var fraction = Math.Clamp(darkness, 0, BoardSketchSettings.MaxDarkness) / (double)BoardSketchSettings.MaxDarkness;
        var top = Math.Max(1, maxInkGain);
        return 1 + fraction * (top - 1);
    }

    /// <summary>
    /// Color dodge: base / (1 - blend), capped at white. A zero denominator is white, the usual
    /// convention for a fully blended dodge.
    /// </summary>
    public static double ColorDodge(double baseValue, double blend)
    {
        var denominator = MaxGray - blend;
        if (denominator < DodgeDenominatorFloor)
        {
            return MaxGray;
        }

        return Math.Min(MaxGray, baseValue * MaxGray / denominator);
    }

    /// <summary>Normalized 1-D Gaussian weights for <c>2 * radius + 1</c> taps. Radius 0 gives a single 1.</summary>
    public static float[] GaussianKernel(int radius)
    {
        if (radius <= 0)
        {
            return [1f];
        }

        var sigma = radius / 2.0;
        var weights = new float[radius * 2 + 1];
        double total = 0;
        for (var k = -radius; k <= radius; k++)
        {
            var weight = Math.Exp(-(k * k) / (2 * sigma * sigma));
            weights[k + radius] = (float)weight;
            total += weight;
        }

        for (var i = 0; i < weights.Length; i++)
        {
            weights[i] = (float)(weights[i] / total);
        }

        return weights;
    }

    /// <summary>Separable Gaussian blur with edge clamping, so flat areas stay flat at the borders.</summary>
    public static float[] GaussianBlur(float[] source, int width, int height, int radius)
    {
        ArgumentNullException.ThrowIfNull(source);
        ValidateSize(width, height);
        RequireLength(source, checked(width * height), nameof(source));

        if (radius <= 0)
        {
            return (float[])source.Clone();
        }

        var kernel = GaussianKernel(radius);
        var horizontal = new float[source.Length];
        for (var y = 0; y < height; y++)
        {
            var row = y * width;
            for (var x = 0; x < width; x++)
            {
                float sum = 0;
                for (var k = -radius; k <= radius; k++)
                {
                    var sx = Math.Clamp(x + k, 0, width - 1);
                    sum += source[row + sx] * kernel[k + radius];
                }

                horizontal[row + x] = sum;
            }
        }

        var result = new float[source.Length];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                float sum = 0;
                for (var k = -radius; k <= radius; k++)
                {
                    var sy = Math.Clamp(y + k, 0, height - 1);
                    sum += horizontal[sy * width + x] * kernel[k + radius];
                }

                result[y * width + x] = sum;
            }
        }

        return result;
    }

    private static void ValidateSize(int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Image width and height must be positive.");
        }
    }

    private static void RequireLength(Array buffer, int expected, string name)
    {
        if (buffer.Length < expected)
        {
            throw new ArgumentException($"Pixel buffer has {buffer.Length} values; {expected} are needed.", name);
        }
    }
}
