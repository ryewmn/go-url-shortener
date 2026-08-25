using System.Diagnostics;
using System.Drawing.Imaging;
using System.Text;

namespace FileForge;

public static class OcrTools
{
    private const string OcrScript = """
param([Parameter(Mandatory=$true)][string]$ImagePath)
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Runtime.WindowsRuntime

[Windows.Storage.StorageFile, Windows.Storage, ContentType=WindowsRuntime] | Out-Null
[Windows.Storage.FileAccessMode, Windows.Storage, ContentType=WindowsRuntime] | Out-Null
[Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics.Imaging, ContentType=WindowsRuntime] | Out-Null
[Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType=WindowsRuntime] | Out-Null

$asTaskMethods = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq "AsTask" -and $_.IsGenericMethod -and $_.GetParameters().Count -eq 1
}

function Await($Operation, [Type]$ResultType) {
    $method = $asTaskMethods | Select-Object -First 1
    $generic = $method.MakeGenericMethod($ResultType)
    $task = $generic.Invoke($null, @($Operation))
    $task.Wait()
    return $task.Result
}

$file = Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync($ImagePath)) ([Windows.Storage.StorageFile])
$stream = Await ($file.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStreamWithContentType])
$decoder = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
$bitmap = Await ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
$engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages()

if ($null -eq $engine) {
    throw "Windows OCR is not available for the current Windows language profile."
}

$result = Await ($engine.RecognizeAsync($bitmap)) ([Windows.Media.Ocr.OcrResult])
$result.Text
""";

    public static string RecognizeImage(string imagePath)
    {
        var scriptPath = Path.Combine(Path.GetTempPath(), $"FileForge_ocr_{Guid.NewGuid():N}.ps1");
        try
        {
            File.WriteAllText(scriptPath, OcrScript, new UTF8Encoding(true));
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\" -ImagePath \"{imagePath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            using var process = Process.Start(psi) ?? throw new InvalidOperationException("Could not start Windows OCR.");
            var stdout = process.StandardOutput.ReadToEnd();
            var stderr = process.StandardError.ReadToEnd();
            process.WaitForExit();

            if (process.ExitCode != 0)
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(stderr) ? "Windows OCR failed." : stderr.Trim());

            return stdout.Trim();
        }
        finally
        {
            try { if (File.Exists(scriptPath)) File.Delete(scriptPath); } catch { }
        }
    }

    public static void MakeSearchablePdf(string input, string output, Action<int, int>? progress = null)
    {
        using var render = PdfiumViewer.Core.PdfDocument.Load(input);

        var texts = new List<string>(render.PageCount);
        for (var i = 0; i < render.PageCount; i++)
        {
            progress?.Invoke(i + 1, render.PageCount);
            var page = render.Pages[i];
            var scale = 160.0 / 72.0;
            using var image = page.Render(
                Math.Max(1, (int)Math.Round(page.Width * scale)),
                Math.Max(1, (int)Math.Round(page.Height * scale)),
                160, 160,
                PdfiumViewer.Enums.PdfRotation.Rotate0,
                PdfiumViewer.Enums.PdfRenderFlags.Annotations);

            var temp = Path.Combine(Path.GetTempPath(), $"FileForge_ocrpage_{Guid.NewGuid():N}.png");
            try
            {
                image.Save(temp, ImageFormat.Png);
                texts.Add(RecognizeImage(temp));
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }
        }

        using var stream = new MemoryStream(File.ReadAllBytes(input), false);
        using var pdf = PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Modify);
        var font = new PdfSharp.Drawing.XFont("Segoe UI", 1.2, PdfSharp.Drawing.XFontStyleEx.Regular);
        var invisible = new PdfSharp.Drawing.XSolidBrush(PdfSharp.Drawing.XColor.FromArgb(1, 0, 0, 0));

        for (var i = 0; i < pdf.PageCount && i < texts.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(texts[i]))
                continue;

            using var gfx = PdfSharp.Drawing.XGraphics.FromPdfPage(pdf.Pages[i]);
            var normalized = string.Join(' ', texts[i].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            const int chunk = 350;
            var y = 2.0;
            for (var start = 0; start < normalized.Length; start += chunk)
            {
                var len = Math.Min(chunk, normalized.Length - start);
                gfx.DrawString(normalized.Substring(start, len), font, invisible, 2, y + 1.2);
                y += 1.6;
            }
        }

        pdf.Save(output);
    }

    public static string AcquireScan()
    {
        var dialogType = Type.GetTypeFromProgID("WIA.CommonDialog")
                         ?? throw new InvalidOperationException("Windows Image Acquisition is not available.");
        dynamic dialog = Activator.CreateInstance(dialogType)
                         ?? throw new InvalidOperationException("Could not start the Windows scanner dialog.");

        dynamic image = dialog.ShowAcquireImage();
        if (image is null)
            throw new OperationCanceledException();

        var temp = Path.Combine(Path.GetTempPath(), $"FileForge_scan_{Guid.NewGuid():N}.bmp");
        image.SaveFile(temp);
        return temp;
    }
}
