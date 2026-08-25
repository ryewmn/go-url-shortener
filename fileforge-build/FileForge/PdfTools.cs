using PdfiumViewer.Core;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using System.Drawing.Imaging;
using System.Text;

namespace FileForge;

public static class PdfTools
{
    private static MemoryStream ReadSeekable(string path)
    {
        var bytes = File.ReadAllBytes(path);
        return new MemoryStream(bytes, 0, bytes.Length, false, true);
    }

    public static void Copy(string input, string output) => File.Copy(input, output, true);

    public static void Merge(IEnumerable<string> files, string output)
    {
        using var result = new PdfDocument();
        foreach (var file in files)
        {
            using var input = PdfReader.Open(file, PdfDocumentOpenMode.Import);
            foreach (var page in input.Pages)
                result.AddPage(page);
        }
        result.Save(output);
    }

    public static void Split(string input, string folder)
    {
        using var source = PdfReader.Open(input, PdfDocumentOpenMode.Import);
        var stem = Path.GetFileNameWithoutExtension(input);
        for (var i = 0; i < source.PageCount; i++)
        {
            using var part = new PdfDocument();
            part.AddPage(source.Pages[i]);
            part.Save(Path.Combine(folder, $"{stem}_page_{i + 1:000}.pdf"));
        }
    }

    public static void Organize(string input, IReadOnlyList<PageItem> items, string output)
    {
        using var source = PdfReader.Open(input, PdfDocumentOpenMode.Import);
        using var result = new PdfDocument();
        foreach (var item in items.Where(x => !x.Removed).OrderBy(x => x.Order))
        {
            var page = result.AddPage(source.Pages[item.OriginalPage - 1]);
            if (item.Rotation != 0)
                page.Rotate = (page.Rotate + item.Rotation) % 360;
        }
        result.Save(output);
    }

    public static void Normalize(string input, string output)
    {
        using var source = PdfReader.Open(input, PdfDocumentOpenMode.Import);
        using var result = new PdfDocument();
        foreach (var page in source.Pages)
            result.AddPage(page);
        result.Save(output);
    }

    public static void Protect(string input, string output, string userPassword, string ownerPassword)
    {
        using var stream = ReadSeekable(input);
        using var doc = PdfReader.Open(stream, PdfDocumentOpenMode.Modify);
        doc.SecuritySettings.UserPassword = userPassword;
        doc.SecuritySettings.OwnerPassword = string.IsNullOrWhiteSpace(ownerPassword) ? userPassword : ownerPassword;
        doc.Save(output);
    }

    public static void Unlock(string input, string output, string password)
    {
        using var source = PdfReader.Open(input, password, PdfDocumentOpenMode.Import);
        using var result = new PdfDocument();
        foreach (var page in source.Pages)
            result.AddPage(page);
        result.Save(output);
    }

    public static int ReplaceText(string input, string output, PdfiumViewer.IPdfDocument document, string find, string replacement, bool matchCase)
    {
        var matches = document.Search(find, matchCase, false, 0, document.PageCount - 1);
        if (matches.Items.Count == 0)
            return 0;

        using var stream = ReadSeekable(input);
        using var pdf = PdfReader.Open(stream, PdfDocumentOpenMode.Modify);

        foreach (var pageGroup in matches.Items.GroupBy(m => m.Page))
        {
            var pdfPage = pdf.Pages[pageGroup.Key];
            using var gfx = XGraphics.FromPdfPage(pdfPage);
            foreach (var match in pageGroup)
            {
                var bounds = document.Pages[match.Page].GetTextBounds(match.TextSpan.Offset, match.TextSpan.Length);
                foreach (var rect in bounds)
                {
                    if (rect.Width <= 0 || rect.Height <= 0) continue;
                    gfx.DrawRectangle(XBrushes.White, rect.X - 1, rect.Y - 1, rect.Width + 2, rect.Height + 2);
                    var size = Math.Max(5, rect.Height * 0.76);
                    var font = new XFont("Segoe UI", size, XFontStyleEx.Regular);
                    gfx.DrawString(replacement, font, XBrushes.Black, new XRect(rect.X, rect.Y, Math.Max(rect.Width, 1), rect.Height), XStringFormats.TopLeft);
                }
            }
        }

        pdf.Save(output);
        return matches.Items.Count;
    }

    public static void AddText(string input, string output, int pageIndex, double x, double y, double fontSize, string text)
    {
        using var stream = ReadSeekable(input);
        using var pdf = PdfReader.Open(stream, PdfDocumentOpenMode.Modify);
        if (pageIndex < 0 || pageIndex >= pdf.PageCount)
            throw new ArgumentOutOfRangeException(nameof(pageIndex));

        using var gfx = XGraphics.FromPdfPage(pdf.Pages[pageIndex]);
        var font = new XFont("Segoe UI", fontSize, XFontStyleEx.Regular);
        gfx.DrawString(text, font, XBrushes.Black, x, y + fontSize);
        pdf.Save(output);
    }

    public static void AddImage(string input, string output, int pageIndex, double x, double y, double width, double height, string imagePath)
    {
        var normalized = ImageTools.ToTemporaryPng(imagePath);
        try
        {
            using var stream = ReadSeekable(input);
            using var pdf = PdfReader.Open(stream, PdfDocumentOpenMode.Modify);
            if (pageIndex < 0 || pageIndex >= pdf.PageCount)
                throw new ArgumentOutOfRangeException(nameof(pageIndex));

            using var gfx = XGraphics.FromPdfPage(pdf.Pages[pageIndex]);
            using var image = XImage.FromFile(normalized);
            gfx.DrawImage(image, x, y, width, height);
            pdf.Save(output);
        }
        finally
        {
            TryDelete(normalized);
        }
    }

    public static void Watermark(string input, string output, string text)
    {
        using var stream = ReadSeekable(input);
        using var pdf = PdfReader.Open(stream, PdfDocumentOpenMode.Modify);
        foreach (var page in pdf.Pages)
        {
            using var gfx = XGraphics.FromPdfPage(page);
            var size = Math.Max(28, Math.Min(page.Width.Point, page.Height.Point) / 11);
            var font = new XFont("Segoe UI", size, XFontStyleEx.Bold);
            var brush = new XSolidBrush(XColor.FromArgb(72, 70, 70, 70));
            var rect = new XRect(0, 0, page.Width.Point, page.Height.Point);
            gfx.TranslateTransform(page.Width.Point / 2, page.Height.Point / 2);
            gfx.RotateTransform(-35);
            gfx.TranslateTransform(-page.Width.Point / 2, -page.Height.Point / 2);
            gfx.DrawString(text, font, brush, rect, XStringFormats.Center);
        }
        pdf.Save(output);
    }

    public static void PageNumbers(string input, string output)
    {
        using var stream = ReadSeekable(input);
        using var pdf = PdfReader.Open(stream, PdfDocumentOpenMode.Modify);
        var font = new XFont("Segoe UI", 9, XFontStyleEx.Regular);
        for (var i = 0; i < pdf.PageCount; i++)
        {
            var page = pdf.Pages[i];
            using var gfx = XGraphics.FromPdfPage(page);
            gfx.DrawString((i + 1).ToString(), font, XBrushes.Gray,
                new XRect(0, page.Height.Point - 25, page.Width.Point, 16), XStringFormats.Center);
        }
        pdf.Save(output);
    }

    public static void SetMetadata(string input, string output, string title, string author, string subject, string keywords)
    {
        using var stream = ReadSeekable(input);
        using var pdf = PdfReader.Open(stream, PdfDocumentOpenMode.Modify);
        pdf.Info.Title = title;
        pdf.Info.Author = author;
        pdf.Info.Subject = subject;
        pdf.Info.Keywords = keywords;
        pdf.Save(output);
    }

    public static int RedactText(string input, string output, PdfiumViewer.IPdfDocument document, string find, bool matchCase)
    {
        var matches = document.Search(find, matchCase, false, 0, document.PageCount - 1);
        if (matches.Items.Count == 0)
            return 0;

        var covered = Path.Combine(Path.GetTempPath(), $"FileForge_redact_{Guid.NewGuid():N}.pdf");
        try
        {
            using (var stream = ReadSeekable(input))
            using (var pdf = PdfReader.Open(stream, PdfDocumentOpenMode.Modify))
            {
                foreach (var pageGroup in matches.Items.GroupBy(m => m.Page))
                {
                    using var gfx = XGraphics.FromPdfPage(pdf.Pages[pageGroup.Key]);
                    foreach (var match in pageGroup)
                    {
                        var bounds = document.Pages[match.Page].GetTextBounds(match.TextSpan.Offset, match.TextSpan.Length);
                        foreach (var rect in bounds)
                            gfx.DrawRectangle(XBrushes.Black, rect.X - 1, rect.Y - 1, rect.Width + 2, rect.Height + 2);
                    }
                }
                pdf.Save(covered);
            }

            FlattenAllPages(covered, output, 150, 88);
        }
        finally
        {
            TryDelete(covered);
        }

        return matches.Items.Count;
    }

    public static void CompressRaster(string input, string output, int dpi = 135, uint jpegQuality = 72)
    {
        FlattenAllPages(input, output, dpi, jpegQuality);
    }

    private static void FlattenAllPages(string input, string output, int dpi, uint jpegQuality)
    {
        using var render = PdfiumViewer.Core.PdfDocument.Load(input);
        using var result = new PdfDocument();

        for (var i = 0; i < render.PageCount; i++)
        {
            var sourcePage = render.Pages[i];
            var scale = dpi / 72.0;
            var width = Math.Max(1, (int)Math.Round(sourcePage.Width * scale));
            var height = Math.Max(1, (int)Math.Round(sourcePage.Height * scale));

            using var image = sourcePage.Render(width, height, dpi, dpi, PdfiumViewer.Enums.PdfRotation.Rotate0, PdfiumViewer.Enums.PdfRenderFlags.Annotations);
            var png = Path.Combine(Path.GetTempPath(), $"FileForge_flat_{Guid.NewGuid():N}.png");
            var jpg = Path.Combine(Path.GetTempPath(), $"FileForge_flat_{Guid.NewGuid():N}.jpg");
            try
            {
                image.Save(png, ImageFormat.Png);
                ImageTools.Convert(png, jpg, "Jpeg", jpegQuality);

                var page = result.AddPage();
                page.Width = XUnit.FromPoint(sourcePage.Width);
                page.Height = XUnit.FromPoint(sourcePage.Height);
                using var gfx = XGraphics.FromPdfPage(page);
                using var ximg = XImage.FromFile(jpg);
                gfx.DrawImage(ximg, 0, 0, page.Width.Point, page.Height.Point);
            }
            finally
            {
                TryDelete(png);
                TryDelete(jpg);
            }
        }

        result.Save(output);
    }

    public static void PdfToImages(string input, string folder, string formatName, uint quality = 92, int dpi = 180)
    {
        using var doc = PdfiumViewer.Core.PdfDocument.Load(input);
        var stem = Path.GetFileNameWithoutExtension(input);
        var scale = dpi / 72.0;

        for (var i = 0; i < doc.PageCount; i++)
        {
            var page = doc.Pages[i];
            var width = Math.Max(1, (int)Math.Round(page.Width * scale));
            var height = Math.Max(1, (int)Math.Round(page.Height * scale));
            using var image = page.Render(width, height, dpi, dpi, PdfiumViewer.Enums.PdfRotation.Rotate0, PdfiumViewer.Enums.PdfRenderFlags.Annotations);

            var temp = Path.Combine(Path.GetTempPath(), $"FileForge_render_{Guid.NewGuid():N}.png");
            try
            {
                image.Save(temp, ImageFormat.Png);
                var ext = ImageTools.ExtensionFor(formatName);
                var target = Path.Combine(folder, $"{stem}_page_{i + 1:000}{ext}");
                ImageTools.Convert(temp, target, formatName, quality);
            }
            finally
            {
                TryDelete(temp);
            }
        }
    }

    public static void ImagesToPdf(IReadOnlyList<string> inputs, string output)
    {
        using var pdf = new PdfDocument();
        foreach (var input in inputs)
        {
            var png = ImageTools.ToTemporaryPng(input);
            try
            {
                using var img = XImage.FromFile(png);
                var page = pdf.AddPage();
                page.Width = XUnit.FromPoint(img.PointWidth);
                page.Height = XUnit.FromPoint(img.PointHeight);
                using var gfx = XGraphics.FromPdfPage(page);
                gfx.DrawImage(img, 0, 0, page.Width.Point, page.Height.Point);
            }
            finally
            {
                TryDelete(png);
            }
        }
        pdf.Save(output);
    }

    public static string ExtractText(string input)
    {
        using var doc = PdfiumViewer.Core.PdfDocument.Load(input);
        var sb = new StringBuilder();
        for (var i = 0; i < doc.PageCount; i++)
        {
            sb.AppendLine($"--- Page {i + 1} ---");
            sb.AppendLine(doc.Pages[i].GetText());
            sb.AppendLine();
        }
        return sb.ToString();
    }

    public static string CompareText(string first, string second)
    {
        using var a = PdfiumViewer.Core.PdfDocument.Load(first);
        using var b = PdfiumViewer.Core.PdfDocument.Load(second);
        var pages = Math.Max(a.PageCount, b.PageCount);
        var changed = new List<string>();

        for (var i = 0; i < pages; i++)
        {
            var left = i < a.PageCount ? NormalizeText(a.Pages[i].GetText()) : "";
            var right = i < b.PageCount ? NormalizeText(b.Pages[i].GetText()) : "";
            if (!string.Equals(left, right, StringComparison.Ordinal))
                changed.Add($"Page {i + 1}");
        }

        return changed.Count == 0
            ? "No text differences were detected."
            : $"{changed.Count} page(s) have text differences:\n\n{string.Join(", ", changed)}";
    }

    private static string NormalizeText(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
