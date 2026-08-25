using PdfSharp.Drawing;
using PdfSharp.Pdf;
using System.Drawing.Imaging;

namespace FileForge;

public static class SelfTest
{
    public static void Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "FileForgeSelfTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var pdfPath = Path.Combine(root, "sample.pdf");
            var pngPath = Path.Combine(root, "render.png");
            var jpgPath = Path.Combine(root, "render.jpg");
            var normalized = Path.Combine(root, "normalized.pdf");

            using (var pdf = new PdfDocument())
            {
                var page = pdf.AddPage();
                page.Width = XUnit.FromPoint(420);
                page.Height = XUnit.FromPoint(594);
                using var gfx = XGraphics.FromPdfPage(page);
                var font = new XFont("Segoe UI", 20, XFontStyleEx.Bold);
                gfx.DrawString("FileForge self-test", font, XBrushes.Black, new XPoint(50, 80));
                pdf.Save(pdfPath);
            }

            using (var rendered = PdfiumViewer.Core.PdfDocument.Load(pdfPath))
            {
                if (rendered.PageCount != 1)
                    throw new InvalidOperationException("PDFium page-count check failed.");

                using var bitmap = rendered.Pages[0].Render(420, 594, 96, 96,
                    PdfiumViewer.Enums.PdfRotation.Rotate0,
                    PdfiumViewer.Enums.PdfRenderFlags.Annotations);
                bitmap.Save(pngPath, ImageFormat.Png);

                var extracted = rendered.Pages[0].GetText();
                if (!extracted.Contains("FileForge", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("PDFium text extraction check failed.");
            }

            ImageTools.Convert(pngPath, jpgPath, "Jpeg", 82);
            if (!File.Exists(jpgPath) || new FileInfo(jpgPath).Length == 0)
                throw new InvalidOperationException("Magick.NET conversion check failed.");

            PdfTools.Normalize(pdfPath, normalized);
            if (!File.Exists(normalized) || new FileInfo(normalized).Length == 0)
                throw new InvalidOperationException("PDFsharp rewrite check failed.");
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }
}
