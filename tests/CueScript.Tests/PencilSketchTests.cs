namespace CueScript.Tests;

public class PencilSketchTests
{
    [Fact]
    public void Grayscale_uses_luma_weights_and_ignores_alpha()
    {
        var bgra = new byte[]
        {
            255, 255, 255, 255,
            0, 0, 0, 255,
            0, 0, 255, 255,
            0, 255, 0, 255,
            255, 0, 0, 255,
            128, 128, 128, 0
        };

        var gray = PencilSketch.ToGrayscale(bgra, width: 3, height: 2);

        Assert.Equal(new byte[] { 255, 0, 76, 150, 29, 128 }, gray);
    }

    [Fact]
    public void Grayscale_rejects_short_buffers_and_empty_sizes()
    {
        Assert.Throws<ArgumentException>(() => PencilSketch.ToGrayscale(new byte[7], 2, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => PencilSketch.ToGrayscale(new byte[4], 0, 1));
    }

    [Fact]
    public void Gray_expands_to_opaque_bgra()
    {
        var bgra = PencilSketch.GrayToBgra(new byte[] { 0, 90 });

        Assert.Equal(new byte[] { 0, 0, 0, 255, 90, 90, 90, 255 }, bgra);
    }

    [Fact]
    public void Gaussian_kernel_is_symmetric_and_sums_to_one()
    {
        var kernel = PencilSketch.GaussianKernel(4);

        Assert.Equal(9, kernel.Length);
        Assert.Equal(1f, kernel.Sum(), precision: 5);
        for (var i = 0; i < kernel.Length / 2; i++)
        {
            Assert.Equal(kernel[i], kernel[kernel.Length - 1 - i], precision: 6);
        }

        Assert.True(kernel[4] > kernel[3]);
        Assert.Equal(new float[] { 1f }, PencilSketch.GaussianKernel(0));
    }

    [Fact]
    public void Blur_leaves_a_flat_image_unchanged_including_the_borders()
    {
        var flat = Enumerable.Repeat(90f, 5 * 4).ToArray();

        var blurred = PencilSketch.GaussianBlur(flat, width: 5, height: 4, radius: 3);

        Assert.All(blurred, value => Assert.Equal(90f, value, precision: 3));
    }

    [Fact]
    public void Blur_with_radius_zero_returns_the_input()
    {
        var source = new float[] { 1, 2, 3, 4 };

        var result = PencilSketch.GaussianBlur(source, width: 2, height: 2, radius: 0);

        Assert.Equal(source, result);
        Assert.NotSame(source, result);
    }

    [Fact]
    public void Blur_spreads_an_impulse_but_keeps_its_total()
    {
        var width = 9;
        var height = 9;
        var source = new float[width * height];
        source[4 * width + 4] = 100f;

        var blurred = PencilSketch.GaussianBlur(source, width, height, radius: 2);

        Assert.True(blurred[4 * width + 4] < 100f);
        Assert.True(blurred[4 * width + 3] > 0f);
        Assert.Equal(100f, blurred.Sum(), precision: 2);
    }

    [Fact]
    public void Color_dodge_caps_at_white_and_is_white_when_fully_blended()
    {
        Assert.Equal(255, PencilSketch.ColorDodge(128, 127), precision: 6);
        Assert.Equal(255, PencilSketch.ColorDodge(0, 255), precision: 6);
        Assert.Equal(255, PencilSketch.ColorDodge(200, 100), precision: 6);
        Assert.Equal(0, PencilSketch.ColorDodge(0, 40), precision: 6);
    }

    [Fact]
    public void A_flat_image_renders_as_pure_white_at_any_darkness()
    {
        const int width = 8;
        const int height = 6;
        var gray = Enumerable.Repeat((byte)140, width * height).ToArray();
        var source = PencilSketch.Prepare(gray, width, height, blurRadius: 2);

        foreach (var darkness in new[] { 0, 50, 100 })
        {
            var rendered = PencilSketch.Render(source, darkness, maxInkGain: 3);
            Assert.All(rendered, value => Assert.Equal(255, value));
        }
    }

    [Fact]
    public void A_dark_line_on_white_stays_dark_while_the_paper_stays_white()
    {
        const int width = 21;
        const int height = 21;
        var gray = Enumerable.Repeat((byte)255, width * height).ToArray();
        for (var y = 0; y < height; y++)
        {
            gray[y * width + 10] = 0;
        }

        var source = PencilSketch.Prepare(gray, width, height, blurRadius: 2);
        var rendered = PencilSketch.Render(source, darkness: 50, maxInkGain: 3);

        Assert.True(rendered[10 * width + 10] < 60, $"line pixel was {rendered[10 * width + 10]}");
        Assert.Equal(255, rendered[10 * width + 0]);
        Assert.Equal(255, rendered[0 * width + 20]);
    }

    [Fact]
    public void Higher_darkness_never_lightens_a_line()
    {
        const int width = 15;
        const int height = 15;
        var gray = Enumerable.Repeat((byte)255, width * height).ToArray();
        for (var y = 0; y < height; y++)
        {
            gray[y * width + 7] = 40;
        }

        var source = PencilSketch.Prepare(gray, width, height, blurRadius: 2);
        var light = PencilSketch.Render(source, darkness: 0, maxInkGain: 3);
        var middle = PencilSketch.Render(source, darkness: 50, maxInkGain: 3);
        var dark = PencilSketch.Render(source, darkness: 100, maxInkGain: 3);

        for (var i = 0; i < light.Length; i++)
        {
            Assert.True(middle[i] <= light[i], $"pixel {i}: middle {middle[i]} > light {light[i]}");
            Assert.True(dark[i] <= middle[i], $"pixel {i}: dark {dark[i]} > middle {middle[i]}");
        }

        Assert.True(dark[7 + 7 * width] < light[7 + 7 * width]);
    }

    [Theory]
    [InlineData(0, 3.0, 1.0)]
    [InlineData(100, 3.0, 3.0)]
    [InlineData(50, 3.0, 2.0)]
    [InlineData(-20, 3.0, 1.0)]
    [InlineData(500, 3.0, 3.0)]
    [InlineData(100, 0.2, 1.0)]
    public void Ink_gain_runs_from_one_to_the_maximum(int darkness, double maxGain, double expected)
    {
        Assert.Equal(expected, PencilSketch.InkGain(darkness, maxGain), precision: 9);
    }

    [Fact]
    public void Zero_blur_dodges_every_pixel_to_white_because_each_pixel_is_its_own_blur()
    {
        var gray = new byte[] { 10, 200, 200, 10 };

        var source = PencilSketch.Prepare(gray, width: 2, height: 2, blurRadius: 0);
        var rendered = PencilSketch.Render(source, darkness: 50, maxInkGain: 3);

        Assert.Equal(new byte[] { 255, 255, 255, 255 }, rendered);
    }

    [Fact]
    public void Prepare_rejects_a_gray_buffer_that_does_not_match_the_size()
    {
        Assert.Throws<ArgumentException>(() => PencilSketch.Prepare(new byte[3], width: 2, height: 2, blurRadius: 1));
    }
}
