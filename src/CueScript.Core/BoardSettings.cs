using System.Text.Json.Serialization;

namespace CueScript;

/// <summary>
/// Image board tunables: sketch resolution and blur, default darkness, zone limits, and
/// the placeholder frame. Missing keys in config.json keep these defaults.
/// </summary>
public sealed class BoardSettings
{
    public const int DefaultSketchMaxDimension = 1600;
    public const int DefaultSketchBlurRadius = 6;
    public const double DefaultMaxInkGain = 3.0;
    public const double DefaultMinZoneSize = 0.02;
    public const int DefaultHandlePixels = 8;
    public const int DefaultPlaceholderWidth = 16;
    public const int DefaultPlaceholderHeight = 9;
    public const int DefaultSaveDelayMilliseconds = 500;
    public const string DefaultWireframeColor = "#1E2A3A";
    public const int DefaultWireframeAlpha = 220;
    public const double DefaultWireframeThickness = 1.5;
    public const bool DefaultWireframeDashed = false;
    public const string DefaultFocusColor = "#F5A623";
    public const double DefaultFocusThickness = 3;
    public const double DefaultNavigationCrossWeight = 2;

    private const int MinSketchDimension = 16;
    private const int MaxBlurRadius = 64;
    private const double MaxInkGainLimit = 10;
    private const double MaxMinZoneSize = 0.5;
    private const int MinHandlePixels = 4;
    private const int MaxHandlePixels = 24;
    private const int MaxAlpha = 255;
    private const double MaxOutlineThickness = 12;
    private const double MaxNavigationCrossWeight = 10;
    private const int HexColorDigits = 6;

    /// <summary>Longest side, in pixels, of the working copy the sketch is computed on.</summary>
    [JsonPropertyName("sketchMaxDimension")]
    public int SketchMaxDimension { get; set; } = DefaultSketchMaxDimension;

    /// <summary>Gaussian blur radius, in working-copy pixels. 0 turns the blur off.</summary>
    [JsonPropertyName("sketchBlurRadius")]
    public int SketchBlurRadius { get; set; } = DefaultSketchBlurRadius;

    /// <summary>Darkness a new board starts with, 0 to 100.</summary>
    [JsonPropertyName("defaultDarkness")]
    public int DefaultDarkness { get; set; } = BoardSketchSettings.FallbackDarkness;

    /// <summary>Ink gain at darkness 100. At darkness 0 the gain is 1 (no extra ink).</summary>
    [JsonPropertyName("maxInkGain")]
    public double MaxInkGain { get; set; } = DefaultMaxInkGain;

    /// <summary>Smallest zone side, as a fraction of the image (0 to 0.5).</summary>
    [JsonPropertyName("minZoneSize")]
    public double MinZoneSize { get; set; } = DefaultMinZoneSize;

    /// <summary>Side length of the square resize handles drawn on the selected zone, in screen pixels. The same square is the grab area.</summary>
    [JsonPropertyName("handlePixels")]
    public int HandlePixels { get; set; } = DefaultHandlePixels;

    /// <summary>Frame shape used for zones when no image is loaded.</summary>
    [JsonPropertyName("placeholderWidth")]
    public int PlaceholderWidth { get; set; } = DefaultPlaceholderWidth;

    [JsonPropertyName("placeholderHeight")]
    public int PlaceholderHeight { get; set; } = DefaultPlaceholderHeight;

    /// <summary>Pause after the last change before the board file is written.</summary>
    [JsonPropertyName("saveDelayMilliseconds")]
    public int SaveDelayMilliseconds { get; set; } = DefaultSaveDelayMilliseconds;

    /// <summary>Outline color for every zone in wireframe mode, as #RRGGBB.</summary>
    [JsonPropertyName("wireframeColor")]
    public string WireframeColor { get; set; } = DefaultWireframeColor;

    /// <summary>Outline opacity in wireframe mode, 0 (invisible) to 255.</summary>
    [JsonPropertyName("wireframeAlpha")]
    public int WireframeAlpha { get; set; } = DefaultWireframeAlpha;

    /// <summary>Outline width in wireframe mode, in screen pixels.</summary>
    [JsonPropertyName("wireframeThickness")]
    public double WireframeThickness { get; set; } = DefaultWireframeThickness;

    /// <summary>Draw wireframe outlines dashed instead of solid.</summary>
    [JsonPropertyName("wireframeDashed")]
    public bool WireframeDashed { get; set; } = DefaultWireframeDashed;

    /// <summary>Color of the keyboard focus ring drawn around the focused zone, as #RRGGBB.</summary>
    [JsonPropertyName("focusColor")]
    public string FocusColor { get; set; } = DefaultFocusColor;

    /// <summary>Width of the keyboard focus ring, in screen pixels.</summary>
    [JsonPropertyName("focusThickness")]
    public double FocusThickness { get; set; } = DefaultFocusThickness;

    /// <summary>
    /// How much sideways offset counts against a zone when arrow keys move focus. Higher values prefer
    /// zones straight ahead over nearer zones that are off to the side.
    /// </summary>
    [JsonPropertyName("navigationCrossWeight")]
    public double NavigationCrossWeight { get; set; } = DefaultNavigationCrossWeight;

    public static bool IsHexColor(string? text) =>
        text is { Length: HexColorDigits + 1 } value
        && value[0] == '#'
        && value.AsSpan(1).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0;

    public void Normalize()
    {
        SketchMaxDimension = Math.Max(MinSketchDimension, SketchMaxDimension <= 0 ? DefaultSketchMaxDimension : SketchMaxDimension);
        SketchBlurRadius = Math.Clamp(SketchBlurRadius, 0, MaxBlurRadius);
        DefaultDarkness = Math.Clamp(DefaultDarkness, 0, BoardSketchSettings.MaxDarkness);
        MaxInkGain = double.IsFinite(MaxInkGain) && MaxInkGain > 0
            ? Math.Clamp(MaxInkGain, 1, MaxInkGainLimit)
            : DefaultMaxInkGain;
        MinZoneSize = double.IsFinite(MinZoneSize) && MinZoneSize > 0
            ? Math.Min(MinZoneSize, MaxMinZoneSize)
            : DefaultMinZoneSize;
        HandlePixels = Math.Clamp(HandlePixels, MinHandlePixels, MaxHandlePixels);
        PlaceholderWidth = PlaceholderWidth < 1 ? DefaultPlaceholderWidth : PlaceholderWidth;
        PlaceholderHeight = PlaceholderHeight < 1 ? DefaultPlaceholderHeight : PlaceholderHeight;
        SaveDelayMilliseconds = Math.Max(0, SaveDelayMilliseconds);
        WireframeColor = IsHexColor(WireframeColor) ? WireframeColor : DefaultWireframeColor;
        WireframeAlpha = Math.Clamp(WireframeAlpha, 0, MaxAlpha);
        WireframeThickness = Positive(WireframeThickness, DefaultWireframeThickness, MaxOutlineThickness);
        FocusColor = IsHexColor(FocusColor) ? FocusColor : DefaultFocusColor;
        FocusThickness = Positive(FocusThickness, DefaultFocusThickness, MaxOutlineThickness);
        NavigationCrossWeight = double.IsFinite(NavigationCrossWeight) && NavigationCrossWeight >= 0
            ? Math.Min(NavigationCrossWeight, MaxNavigationCrossWeight)
            : DefaultNavigationCrossWeight;
    }

    private static double Positive(double value, double fallback, double max) =>
        double.IsFinite(value) && value > 0 ? Math.Min(value, max) : fallback;
}
