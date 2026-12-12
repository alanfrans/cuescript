using System.Text.Json;
using System.Text.Json.Serialization;

namespace CueScript;

/// <summary>Reads and writes the image board JSON file, the same way <see cref="AppConfig"/> is stored.</summary>
public static class ImageBoardStore
{
    public const string DefaultFileName = "image-board.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static ImageBoard Parse(string json, double minZoneSize = BoardSettings.DefaultMinZoneSize)
    {
        ArgumentNullException.ThrowIfNull(json);
        ImageBoard? board;
        try
        {
            board = JsonSerializer.Deserialize<ImageBoard>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Could not read the image board JSON. " + ex.Message, ex);
        }

        board ??= new ImageBoard();
        board.Normalize(minZoneSize);
        return board;
    }

    public static ImageBoard Load(string path, double minZoneSize = BoardSettings.DefaultMinZoneSize) =>
        Parse(File.ReadAllText(path), minZoneSize);

    public static string ToJson(ImageBoard board)
    {
        ArgumentNullException.ThrowIfNull(board);
        return JsonSerializer.Serialize(board, JsonOptions);
    }

    public static void Save(string path, ImageBoard board)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, ToJson(board));
    }

    /// <summary>Full path to the image. Relative paths are read from the board file's folder.</summary>
    public static string? ResolveImagePath(ImageBoard board, string boardPath)
    {
        ArgumentNullException.ThrowIfNull(board);
        if (string.IsNullOrWhiteSpace(board.ImagePath))
        {
            return null;
        }

        if (Path.IsPathRooted(board.ImagePath))
        {
            return board.ImagePath;
        }

        var folder = Path.GetDirectoryName(Path.GetFullPath(boardPath)) ?? string.Empty;
        return Path.GetFullPath(Path.Combine(folder, board.ImagePath));
    }
}
