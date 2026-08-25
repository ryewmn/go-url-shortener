using ImageMagick;

namespace FileForge;

public static class ImageTools
{
    public static readonly string[] CommonOutputFormats =
    [
        "Jpeg", "Png", "WebP", "Avif", "Heic", "Heif", "Tiff", "Gif", "Bmp",
        "Ico", "Jp2", "Jxl", "Tga", "Dds", "Pcx", "Pnm", "Ppm", "Pgm", "Pbm",
        "Psd", "Qoi", "Xpm", "Xbm", "Hdr", "Exr", "Fits", "Sgi", "Sun", "Six"
    ];

    public static MagickFormat ParseFormat(string value)
    {
        if (!Enum.TryParse<MagickFormat>(value, true, out var format))
            throw new InvalidOperationException($"Image format '{value}' is not supported by this build.");
        return format;
    }

    public static string ExtensionFor(string value) => value.ToLowerInvariant() switch
    {
        "jpeg" => ".jpg",
        "png" => ".png",
        "webp" => ".webp",
        "avif" => ".avif",
        "heic" => ".heic",
        "heif" => ".heif",
        "tiff" => ".tiff",
        "gif" => ".gif",
        "bmp" => ".bmp",
        "ico" => ".ico",
        "jp2" => ".jp2",
        "jxl" => ".jxl",
        "tga" => ".tga",
        "dds" => ".dds",
        "pcx" => ".pcx",
        "pnm" => ".pnm",
        "ppm" => ".ppm",
        "pgm" => ".pgm",
        "pbm" => ".pbm",
        "psd" => ".psd",
        "qoi" => ".qoi",
        "xpm" => ".xpm",
        "xbm" => ".xbm",
        "hdr" => ".hdr",
        "exr" => ".exr",
        "fits" => ".fits",
        "sgi" => ".sgi",
        "sun" => ".sun",
        "six" => ".six",
        _ => "." + value.ToLowerInvariant()
    };

    public static void Convert(string input, string output, string formatName, uint quality)
    {
        var format = ParseFormat(formatName);
        using var images = new MagickImageCollection(input);

        foreach (var image in images)
        {
            image.Quality = quality;
            image.Format = format;
        }

        images.Write(output, format);
    }

    public static string ToTemporaryPng(string input)
    {
        var output = Path.Combine(Path.GetTempPath(), $"FileForge_{Guid.NewGuid():N}.png");
        using var image = new MagickImage(input);
        image.Format = MagickFormat.Png;
        image.Write(output);
        return output;
    }
}
