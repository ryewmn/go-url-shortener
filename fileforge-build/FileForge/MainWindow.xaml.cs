using Microsoft.Win32;
using PdfiumViewer;
using PdfiumViewer.Enums;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace FileForge;

public partial class MainWindow : Window, INotifyPropertyChanged
{
    private string? _currentPdfPath;
    private IPdfDocument? _pdfDocument;
    private int _currentPage;
    private int _pageCount;
    private double _zoom = 1.0;
    private bool _fitWidth = true;
    private string? _pagesPdfPath;
    private string? _editorImagePath;
    private readonly List<string> _convertImages = [];

    public ObservableCollection<ThumbnailItem> Thumbnails { get; } = [];
    public ObservableCollection<PageItem> PageItems { get; } = [];

    public string? CurrentPdfPath
    {
        get => _currentPdfPath;
        set { _currentPdfPath = value; OnPropertyChanged(); }
    }

    public IPdfDocument? PdfDocument
    {
        get => _pdfDocument;
        set
        {
            if (ReferenceEquals(_pdfDocument, value)) return;
            _pdfDocument = value;
            OnPropertyChanged();
            if (value is not null)
                Dispatcher.BeginInvoke(new Action(() => BuildThumbnails()));
        }
    }

    public int CurrentPage
    {
        get => _currentPage;
        set { _currentPage = value; OnPropertyChanged(); }
    }

    public int PageCount
    {
        get => _pageCount;
        set { _pageCount = value; OnPropertyChanged(); }
    }

    public double Zoom
    {
        get => _zoom;
        set
        {
            _zoom = Math.Clamp(value, 0.3, 4.0);
            OnPropertyChanged();
            if (ZoomText is not null) ZoomText.Text = $"{Math.Round(_zoom * 100)}%";
        }
    }

    public bool FitWidth
    {
        get => _fitWidth;
        set { _fitWidth = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public MainWindow()
    {
        InitializeComponent();
        DataContext = this;
        foreach (var format in ImageTools.CommonOutputFormats)
            ImageFormatCombo.Items.Add(format);
        ImageFormatCombo.SelectedItem = "Png";

        Loaded += (_, _) =>
        {
            if (Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(x => x.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) is { } pdf && File.Exists(pdf))
                LoadPdf(pdf);
        };
    }

    protected override void OnClosed(EventArgs e)
    {
        PdfDocument?.Dispose();
        base.OnClosed(e);
    }

    private static readonly string[] PanelNames = ["HomePanel", "EditorPanel", "PagesPanel", "ConvertPanel", "SecurityPanel", "OcrPanel", "MorePanel"];

    private void ShowPanel(string panel, string title, string subtitle, Button activeNav)
    {
        foreach (var name in PanelNames)
            if (FindName(name) is FrameworkElement element)
                element.Visibility = name == panel ? Visibility.Visible : Visibility.Collapsed;

        foreach (var button in new[] { NavHome, NavEditor, NavPages, NavConvert, NavSecurity, NavOcr, NavMore })
        {
            button.Background = Brushes.Transparent;
            button.Foreground = (Brush)FindResource("MutedBrush");
            button.FontWeight = FontWeights.Normal;
        }
        activeNav.Background = (Brush)FindResource("AccentSoftBrush");
        activeNav.Foreground = (Brush)FindResource("TextBrush");
        activeNav.FontWeight = FontWeights.SemiBold;

        HeaderTitle.Text = title;
        HeaderSubtitle.Text = subtitle;

        if (FindName(panel) is FrameworkElement target)
        {
            target.Opacity = 0;
            target.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
        }
    }

    private void NavHome_Click(object sender, RoutedEventArgs e) => ShowPanel("HomePanel", "Home", "Open a file or choose a tool.", NavHome);
    private void NavEditor_Click(object sender, RoutedEventArgs e)
    {
        ShowPanel("EditorPanel", "Edit PDF", "Edit text and content without leaving FileForge.", NavEditor);
        if (CurrentPdfPath is null) _ = PromptOpenPdfAsync();
    }
    private void NavPages_Click(object sender, RoutedEventArgs e) => ShowPanel("PagesPanel", "Pages", "Reorder, rotate, and remove pages.", NavPages);
    private void NavConvert_Click(object sender, RoutedEventArgs e) => ShowPanel("ConvertPanel", "Convert", "Convert PDFs and images locally.", NavConvert);
    private void NavSecurity_Click(object sender, RoutedEventArgs e) => ShowPanel("SecurityPanel", "Security", "Passwords, redaction, and repair.", NavSecurity);
    private void NavOcr_Click(object sender, RoutedEventArgs e) => ShowPanel("OcrPanel", "OCR & scan", "Windows OCR and scanner tools.", NavOcr);
    private void NavMore_Click(object sender, RoutedEventArgs e) => ShowPanel("MorePanel", "More tools", "Additional PDF utilities.", NavMore);

    private async Task PromptOpenPdfAsync()
    {
        await Task.Yield();
        var dialog = new OpenFileDialog { Filter = "PDF files (*.pdf)|*.pdf", Multiselect = false, Title = "Open PDF" };
        if (dialog.ShowDialog(this) == true) LoadPdf(dialog.FileName);
    }

    private void OpenPdf_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "PDF files (*.pdf)|*.pdf", Multiselect = false, Title = "Open PDF" };
        if (dialog.ShowDialog(this) == true) LoadPdf(dialog.FileName);
    }

    private void LoadPdf(string path)
    {
        if (!File.Exists(path)) return;
        PdfDocument?.Dispose();
        PdfDocument = null;
        CurrentPdfPath = null;
        CurrentPage = 0;
        Thumbnails.Clear();
        CurrentPdfPath = path;
        FileChipText.Text = Path.GetFileName(path);
        FileChip.Visibility = Visibility.Visible;
        SaveCopyButton.Visibility = Visibility.Visible;
        Status($"Opened {Path.GetFileName(path)}");
        ShowPanel("EditorPanel", "Edit PDF", "Edit text and content without leaving FileForge.", NavEditor);
    }

    private void SaveCopy_Click(object sender, RoutedEventArgs e)
    {
        if (!RequirePdf()) return;
        var output = SavePdfPath("Save PDF copy", Path.GetFileNameWithoutExtension(CurrentPdfPath!) + "_copy.pdf");
        if (output is null) return;
        PdfTools.Copy(CurrentPdfPath!, output);
        Done("PDF copy saved", output);
    }

    private bool RequirePdf()
    {
        if (CurrentPdfPath is not null && File.Exists(CurrentPdfPath)) return true;
        MessageBox.Show(this, "Open a PDF first.", "FileForge", MessageBoxButton.OK, MessageBoxImage.Information);
        return false;
    }

    private string? SavePdfPath(string title, string defaultName)
    {
        var dialog = new SaveFileDialog { Title = title, Filter = "PDF files (*.pdf)|*.pdf", FileName = defaultName, AddExtension = true, DefaultExt = ".pdf" };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private void BuildThumbnails()
    {
        Thumbnails.Clear();
        if (PdfDocument is null) return;
        try
        {
            for (var i = 0; i < PdfDocument.PageCount; i++)
            {
                var page = PdfDocument.Pages[i];
                var width = 150;
                var height = Math.Max(1, (int)Math.Round(width * page.Height / page.Width));
                using var bitmap = page.Render(width, height, 96, 96, PdfRotation.Rotate0, PdfRenderFlags.Annotations);
                using var ms = new MemoryStream();
                bitmap.Save(ms, ImageFormat.Png);
                ms.Position = 0;
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = ms;
                image.EndInit();
                image.Freeze();
                Thumbnails.Add(new ThumbnailItem { PageNumber = i + 1, Preview = image });
            }
            Status($"{PdfDocument.PageCount} page(s)");
        }
        catch (Exception ex)
        {
            Status("Thumbnail preview unavailable: " + ex.Message);
        }
    }

    private void ThumbnailList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThumbnailList.SelectedItem is ThumbnailItem item)
            CurrentPage = item.PageNumber - 1;
    }

    private void FitWidth_Click(object sender, RoutedEventArgs e) => FitWidth = !FitWidth;
    private void ZoomIn_Click(object sender, RoutedEventArgs e) { FitWidth = false; Zoom += 0.1; }
    private void ZoomOut_Click(object sender, RoutedEventArgs e) { FitWidth = false; Zoom -= 0.1; }
    private void FocusReplace_Click(object sender, RoutedEventArgs e) => FindTextBox.Focus();
    private void FocusAddText_Click(object sender, RoutedEventArgs e) => AddTextBox.Focus();
    private void FocusRedact_Click(object sender, RoutedEventArgs e) => RedactTextBox.Focus();

    private void ReplaceText_Click(object sender, RoutedEventArgs e)
    {
        if (!RequirePdf() || PdfDocument is null) return;
        var find = FindTextBox.Text;
        if (string.IsNullOrWhiteSpace(find)) return;
        var output = SavePdfPath("Save edited PDF", Path.GetFileNameWithoutExtension(CurrentPdfPath!) + "_edited.pdf");
        if (output is null) return;
        try
        {
            Busy("Replacing text...");
            var count = PdfTools.ReplaceText(CurrentPdfPath!, output, PdfDocument, find, ReplaceTextBox.Text, false);
            if (count == 0) { File.Delete(output); MessageBox.Show(this, "No matching text was found.", "FileForge"); }
            else { Done($"Replaced {count} match(es)", output); LoadPdf(output); }
        }
        catch (Exception ex) { Fail("Text replacement failed", ex); }
    }

    private void AddText_Click(object sender, RoutedEventArgs e)
    {
        if (!RequirePdf() || string.IsNullOrWhiteSpace(AddTextBox.Text)) return;
        if (!double.TryParse(AddTextX.Text, out var x) || !double.TryParse(AddTextY.Text, out var y) || !double.TryParse(AddTextSize.Text, out var size))
        { MessageBox.Show(this, "X, Y, and font size must be numbers.", "FileForge"); return; }
        var output = SavePdfPath("Save edited PDF", Path.GetFileNameWithoutExtension(CurrentPdfPath!) + "_text.pdf");
        if (output is null) return;
        try { PdfTools.AddText(CurrentPdfPath!, output, CurrentPage, x, y, size, AddTextBox.Text); Done("Text added", output); LoadPdf(output); }
        catch (Exception ex) { Fail("Could not add text", ex); }
    }

    private void ChooseEditorImage_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Choose image or signature", Filter = "Images|*.png;*.jpg;*.jpeg;*.webp;*.heic;*.heif;*.avif;*.tif;*.tiff;*.bmp;*.gif;*.ico;*.psd|All files|*.*" };
        if (dialog.ShowDialog(this) == true) { _editorImagePath = dialog.FileName; EditorImageLabel.Text = Path.GetFileName(dialog.FileName); }
    }

    private void InsertEditorImage_Click(object sender, RoutedEventArgs e)
    {
        if (!RequirePdf() || _editorImagePath is null) return;
        var output = SavePdfPath("Save edited PDF", Path.GetFileNameWithoutExtension(CurrentPdfPath!) + "_image.pdf");
        if (output is null || PdfDocument is null) return;
        try
        {
            var page = PdfDocument.Pages[Math.Clamp(CurrentPage, 0, PdfDocument.PageCount - 1)];
            var width = Math.Min(220, page.Width * 0.42);
            var height = Math.Min(110, page.Height * 0.20);
            PdfTools.AddImage(CurrentPdfPath!, output, CurrentPage, (page.Width - width) / 2, (page.Height - height) / 2, width, height, _editorImagePath);
            Done("Image inserted", output); LoadPdf(output);
        }
        catch (Exception ex) { Fail("Could not insert image", ex); }
    }

    private void RedactText_Click(object sender, RoutedEventArgs e)
    {
        if (!RequirePdf() || PdfDocument is null || string.IsNullOrWhiteSpace(RedactTextBox.Text)) return;
        var output = SavePdfPath("Save redacted PDF", Path.GetFileNameWithoutExtension(CurrentPdfPath!) + "_redacted.pdf");
        if (output is null) return;
        try
        {
            Busy("Applying permanent redaction...");
            var count = PdfTools.RedactText(CurrentPdfPath!, output, PdfDocument, RedactTextBox.Text, false);
            if (count == 0) { if (File.Exists(output)) File.Delete(output); MessageBox.Show(this, "No matching text was found.", "FileForge"); }
            else { Done($"Redacted {count} match(es)", output); LoadPdf(output); }
        }
        catch (Exception ex) { Fail("Redaction failed", ex); }
    }

    private void OpenRedactionWorkspace_Click(object sender, RoutedEventArgs e)
    {
        ShowPanel("EditorPanel", "Edit PDF", "Permanent text redaction.", NavEditor);
        RedactTextBox.Focus();
        if (CurrentPdfPath is null) OpenPdf_Click(sender, e);
    }

    private void ChoosePagesPdf_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "PDF files (*.pdf)|*.pdf", Title = "Choose PDF" };
        if (dialog.ShowDialog(this) != true) return;
        _pagesPdfPath = dialog.FileName;
        PagesFileLabel.Text = Path.GetFileName(dialog.FileName);
        PageItems.Clear();
        try
        {
            using var doc = PdfiumViewer.Core.PdfDocument.Load(dialog.FileName);
            for (var i = 0; i < doc.PageCount; i++) PageItems.Add(new PageItem { Order = i + 1, OriginalPage = i + 1 });
            Status($"Loaded {doc.PageCount} page(s) for organizing");
        }
        catch (Exception ex) { Fail("Could not load pages", ex); }
    }

    private PageItem? SelectedPageItem => PagesGrid.SelectedItem as PageItem;
    private void ReorderPage(PageItem item, int delta)
    {
        var ordered = PageItems.OrderBy(x => x.Order).ToList();
        var index = ordered.IndexOf(item); var target = index + delta;
        if (target < 0 || target >= ordered.Count) return;
        (ordered[index], ordered[target]) = (ordered[target], ordered[index]);
        for (var i = 0; i < ordered.Count; i++) ordered[i].Order = i + 1;
        PagesGrid.Items.Refresh();
    }
    private void PageMoveUp_Click(object sender, RoutedEventArgs e) { if (SelectedPageItem is { } item) ReorderPage(item, -1); }
    private void PageMoveDown_Click(object sender, RoutedEventArgs e) { if (SelectedPageItem is { } item) ReorderPage(item, 1); }
    private void PageRotate_Click(object sender, RoutedEventArgs e) { if (SelectedPageItem is { } item) { item.Rotation += 90; PagesGrid.Items.Refresh(); } }
    private void PageRemove_Click(object sender, RoutedEventArgs e) { if (SelectedPageItem is { } item) { item.Removed = !item.Removed; PagesGrid.Items.Refresh(); } }
    private void SaveOrganized_Click(object sender, RoutedEventArgs e)
    {
        if (_pagesPdfPath is null) { MessageBox.Show(this, "Choose a PDF first.", "FileForge"); return; }
        var output = SavePdfPath("Save organized PDF", Path.GetFileNameWithoutExtension(_pagesPdfPath) + "_organized.pdf");
        if (output is null) return;
        try { PdfTools.Organize(_pagesPdfPath, PageItems.ToList(), output); Done("Organized PDF saved", output); }
        catch (Exception ex) { Fail("Could not organize PDF", ex); }
    }

    private void MergePdfs_Click(object sender, RoutedEventArgs e)
    {
        var open = new OpenFileDialog { Filter = "PDF files (*.pdf)|*.pdf", Multiselect = true, Title = "Choose PDFs in merge order" };
        if (open.ShowDialog(this) != true || open.FileNames.Length < 2) return;
        var output = SavePdfPath("Save merged PDF", "merged.pdf"); if (output is null) return;
        try { Busy("Merging PDFs..."); PdfTools.Merge(open.FileNames, output); Done("PDFs merged", output); }
        catch (Exception ex) { Fail("Merge failed", ex); }
    }

    private void SplitPdf_Click(object sender, RoutedEventArgs e)
    {
        var input = ChoosePdf("Choose PDF to split"); if (input is null) return;
        var folder = ChooseFolder("Choose output folder"); if (folder is null) return;
        try { Busy("Splitting PDF..."); PdfTools.Split(input, folder); Done("PDF split complete", folder); }
        catch (Exception ex) { Fail("Split failed", ex); }
    }

    private void CompressPdf_Click(object sender, RoutedEventArgs e)
    {
        var input = ChoosePdf("Choose PDF to compress"); if (input is null) return;
        var output = SavePdfPath("Save compressed PDF", Path.GetFileNameWithoutExtension(input) + "_compressed.pdf"); if (output is null) return;
        try { Busy("Compressing PDF..."); PdfTools.CompressRaster(input, output, 135, 72); Done("Compressed PDF saved", output); }
        catch (Exception ex) { Fail("Compression failed", ex); }
    }

    private void Watermark_Click(object sender, RoutedEventArgs e)
    {
        var input = ChoosePdf("Choose PDF"); if (input is null) return;
        var text = Dialogs.Prompt(this, "Watermark", "Watermark text", "CONFIDENTIAL"); if (string.IsNullOrWhiteSpace(text)) return;
        var output = SavePdfPath("Save watermarked PDF", Path.GetFileNameWithoutExtension(input) + "_watermarked.pdf"); if (output is null) return;
        try { PdfTools.Watermark(input, output, text); Done("Watermark added", output); } catch (Exception ex) { Fail("Watermark failed", ex); }
    }

    private void PageNumbers_Click(object sender, RoutedEventArgs e)
    {
        var input = ChoosePdf("Choose PDF"); if (input is null) return;
        var output = SavePdfPath("Save numbered PDF", Path.GetFileNameWithoutExtension(input) + "_numbered.pdf"); if (output is null) return;
        try { PdfTools.PageNumbers(input, output); Done("Page numbers added", output); } catch (Exception ex) { Fail("Could not add page numbers", ex); }
    }

    private void ProtectPdf_Click(object sender, RoutedEventArgs e)
    {
        var input = ChoosePdf("Choose PDF to protect"); if (input is null) return;
        var values = Dialogs.Fields(this, "Protect PDF", "Set the password required to open this PDF.", new FieldSpec("user", "Open password", "", true), new FieldSpec("owner", "Owner password (optional)", "", true));
        if (values is null || string.IsNullOrWhiteSpace(values["user"])) return;
        var output = SavePdfPath("Save protected PDF", Path.GetFileNameWithoutExtension(input) + "_protected.pdf"); if (output is null) return;
        try { PdfTools.Protect(input, output, values["user"], values["owner"]); Done("PDF protected", output); } catch (Exception ex) { Fail("Protection failed", ex); }
    }

    private void UnlockPdf_Click(object sender, RoutedEventArgs e)
    {
        var input = ChoosePdf("Choose protected PDF"); if (input is null) return;
        var password = Dialogs.Prompt(this, "Unlock PDF", "Current password", "", true); if (password is null) return;
        var output = SavePdfPath("Save unlocked PDF", Path.GetFileNameWithoutExtension(input) + "_unlocked.pdf"); if (output is null) return;
        try { PdfTools.Unlock(input, output, password); Done("PDF unlocked", output); } catch (Exception ex) { Fail("Unlock failed", ex); }
    }

    private void RepairPdf_Click(object sender, RoutedEventArgs e)
    {
        var input = ChoosePdf("Choose PDF to normalize"); if (input is null) return;
        var output = SavePdfPath("Save normalized PDF", Path.GetFileNameWithoutExtension(input) + "_normalized.pdf"); if (output is null) return;
        try { PdfTools.Normalize(input, output); Done("PDF normalized", output); } catch (Exception ex) { Fail("Normalization failed", ex); }
    }

    private void Metadata_Click(object sender, RoutedEventArgs e)
    {
        var input = ChoosePdf("Choose PDF"); if (input is null) return;
        var values = Dialogs.Fields(this, "PDF metadata", "Update document metadata.", new FieldSpec("title", "Title"), new FieldSpec("author", "Author"), new FieldSpec("subject", "Subject"), new FieldSpec("keywords", "Keywords"));
        if (values is null) return;
        var output = SavePdfPath("Save metadata PDF", Path.GetFileNameWithoutExtension(input) + "_metadata.pdf"); if (output is null) return;
        try { PdfTools.SetMetadata(input, output, values["title"], values["author"], values["subject"], values["keywords"]); Done("Metadata updated", output); } catch (Exception ex) { Fail("Metadata update failed", ex); }
    }

    private void ComparePdfs_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "PDF files (*.pdf)|*.pdf", Multiselect = true, Title = "Choose exactly two PDFs" };
        if (dialog.ShowDialog(this) != true || dialog.FileNames.Length != 2) return;
        try { MessageBox.Show(this, PdfTools.CompareText(dialog.FileNames[0], dialog.FileNames[1]), "PDF comparison", MessageBoxButton.OK, MessageBoxImage.Information); }
        catch (Exception ex) { Fail("Comparison failed", ex); }
    }

    private void ChooseImages_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Choose images", Multiselect = true, Filter = "Image files|*.jpg;*.jpeg;*.png;*.webp;*.avif;*.heic;*.heif;*.tif;*.tiff;*.gif;*.bmp;*.ico;*.jp2;*.jxl;*.tga;*.dds;*.pcx;*.psd;*.qoi;*.hdr;*.exr;*.fits|All files|*.*" };
        if (dialog.ShowDialog(this) != true) return;
        _convertImages.Clear(); _convertImages.AddRange(dialog.FileNames);
        ConvertFilesLabel.Text = _convertImages.Count == 1 ? Path.GetFileName(_convertImages[0]) : $"{_convertImages.Count} images selected";
    }

    private void ConvertImages_Click(object sender, RoutedEventArgs e)
    {
        if (_convertImages.Count == 0) { ChooseImages_Click(sender, e); if (_convertImages.Count == 0) return; }
        var folder = ChooseFolder("Choose output folder"); if (folder is null) return;
        var format = ImageFormatCombo.SelectedItem?.ToString() ?? "Png";
        _ = uint.TryParse(ImageQualityBox.Text, out var quality); quality = Math.Clamp(quality == 0 ? 92u : quality, 1u, 100u);
        try
        {
            Busy("Converting images..."); var count = 0;
            foreach (var file in _convertImages)
            {
                var output = Path.Combine(folder, Path.GetFileNameWithoutExtension(file) + ImageTools.ExtensionFor(format));
                ImageTools.Convert(file, output, format, quality); count++;
            }
            Done($"Converted {count} image(s)", folder);
        }
        catch (Exception ex) { Fail("Image conversion failed", ex); }
    }

    private void PdfToImages_Click(object sender, RoutedEventArgs e)
    {
        var input = ChoosePdf("Choose PDF"); if (input is null) return;
        var folder = ChooseFolder("Choose output folder"); if (folder is null) return;
        var values = Dialogs.Fields(this, "PDF to images", "Choose an output format.", new FieldSpec("format", "Format: Png, Jpeg, or WebP", "Png"));
        if (values is null) return;
        var format = values["format"];
        if (!new[] { "Png", "Jpeg", "WebP" }.Contains(format, StringComparer.OrdinalIgnoreCase)) { MessageBox.Show(this, "Use Png, Jpeg, or WebP.", "FileForge"); return; }
        try { Busy("Rendering PDF pages..."); PdfTools.PdfToImages(input, folder, format, 92, 180); Done("PDF pages converted", folder); } catch (Exception ex) { Fail("PDF conversion failed", ex); }
    }

    private void ImagesToPdf_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Choose images in page order", Multiselect = true, Filter = "Images|*.jpg;*.jpeg;*.png;*.webp;*.avif;*.heic;*.heif;*.tif;*.tiff;*.gif;*.bmp;*.ico;*.jp2;*.jxl;*.tga;*.psd|All files|*.*" };
        if (dialog.ShowDialog(this) != true || dialog.FileNames.Length == 0) return;
        var output = SavePdfPath("Save PDF", "images.pdf"); if (output is null) return;
        try { Busy("Creating PDF from images..."); PdfTools.ImagesToPdf(dialog.FileNames, output); Done("PDF created", output); } catch (Exception ex) { Fail("Could not create PDF", ex); }
    }

    private void ExtractText_Click(object sender, RoutedEventArgs e)
    {
        var input = ChoosePdf("Choose PDF"); if (input is null) return;
        var dialog = new SaveFileDialog { Title = "Save text", Filter = "Text files (*.txt)|*.txt", FileName = Path.GetFileNameWithoutExtension(input) + ".txt" };
        if (dialog.ShowDialog(this) != true) return;
        try { File.WriteAllText(dialog.FileName, PdfTools.ExtractText(input), Encoding.UTF8); Done("Text extracted", dialog.FileName); } catch (Exception ex) { Fail("Text extraction failed", ex); }
    }

    private void PdfToMarkdown_Click(object sender, RoutedEventArgs e)
    {
        var input = ChoosePdf("Choose PDF"); if (input is null) return;
        var dialog = new SaveFileDialog { Title = "Save Markdown", Filter = "Markdown (*.md)|*.md", FileName = Path.GetFileNameWithoutExtension(input) + ".md" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            using var doc = PdfiumViewer.Core.PdfDocument.Load(input); var sb = new StringBuilder(); sb.AppendLine($"# {Path.GetFileNameWithoutExtension(input)}"); sb.AppendLine();
            for (var i = 0; i < doc.PageCount; i++) { sb.AppendLine($"## Page {i + 1}"); sb.AppendLine(); sb.AppendLine(doc.Pages[i].GetText()); sb.AppendLine(); }
            File.WriteAllText(dialog.FileName, sb.ToString(), Encoding.UTF8); Done("Markdown created", dialog.FileName);
        }
        catch (Exception ex) { Fail("Markdown conversion failed", ex); }
    }

    private async void OcrPdf_Click(object sender, RoutedEventArgs e)
    {
        var input = ChoosePdf("Choose scanned PDF"); if (input is null) return;
        var output = SavePdfPath("Save searchable PDF", Path.GetFileNameWithoutExtension(input) + "_searchable.pdf"); if (output is null) return;
        await RunBusyAsync("Running OCR...", () => OcrTools.MakeSearchablePdf(input, output), "Searchable PDF created", output);
    }

    private async void OcrImage_Click(object sender, RoutedEventArgs e)
    {
        var open = new OpenFileDialog { Title = "Choose image", Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.webp|All files|*.*" };
        if (open.ShowDialog(this) != true) return;
        var save = new SaveFileDialog { Title = "Save OCR text", Filter = "Text files (*.txt)|*.txt", FileName = Path.GetFileNameWithoutExtension(open.FileName) + "_ocr.txt" };
        if (save.ShowDialog(this) != true) return;
        try { Busy("Running OCR..."); var text = await Task.Run(() => OcrTools.RecognizeImage(open.FileName)); File.WriteAllText(save.FileName, text, Encoding.UTF8); Done("OCR text saved", save.FileName); }
        catch (Exception ex) { Fail("OCR failed", ex); }
    }

    private async void ScanToPdf_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Busy("Opening scanner..."); var scan = await Task.Run(OcrTools.AcquireScan); var output = SavePdfPath("Save scan as PDF", "scan.pdf");
            if (output is null) { TryDelete(scan); Ready(); return; }
            await Task.Run(() => PdfTools.ImagesToPdf([scan], output)); TryDelete(scan); Done("Scan saved", output);
        }
        catch (OperationCanceledException) { Ready(); }
        catch (Exception ex) { Fail("Scanning failed", ex); }
    }

    private string? ChoosePdf(string title)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = "PDF files (*.pdf)|*.pdf" };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private string? ChooseFolder(string title)
    {
        var dialog = new OpenFolderDialog { Title = title, Multiselect = false };
        return dialog.ShowDialog(this) == true ? dialog.FolderName : null;
    }

    private void CreateShortcut_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var shortcutPath = Path.Combine(desktop, "FileForge.lnk");
            var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Windows shortcut service is unavailable.");
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic shortcut = shell.CreateShortcut(shortcutPath);
            shortcut.TargetPath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "FileForge.exe");
            shortcut.WorkingDirectory = AppContext.BaseDirectory;
            shortcut.Description = "FileForge local PDF and image tools";
            shortcut.IconLocation = shortcut.TargetPath + ",0";
            shortcut.Save();
            MessageBox.Show(this, "FileForge was added to your Desktop.", "FileForge", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { Fail("Could not create shortcut", ex); }
    }

    private void OpenAppFolder_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo("explorer.exe", AppContext.BaseDirectory) { UseShellExecute = true });
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0) return;
        var pdf = files.FirstOrDefault(f => f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
        if (pdf is not null) { LoadPdf(pdf); return; }
        _convertImages.Clear(); _convertImages.AddRange(files.Where(File.Exists));
        if (_convertImages.Count > 0) { ConvertFilesLabel.Text = $"{_convertImages.Count} image(s) selected"; NavConvert_Click(sender, e); }
    }

    private async Task RunBusyAsync(string message, Action work, string success, string reveal)
    {
        try { Busy(message); await Task.Run(work); Done(success, reveal); }
        catch (Exception ex) { Fail(message.Replace("...", "") + " failed", ex); }
    }

    private void Busy(string message) { StatusText.Text = message; BusyProgress.Visibility = Visibility.Visible; Cursor = Cursors.Wait; }
    private void Ready() { BusyProgress.Visibility = Visibility.Collapsed; Cursor = Cursors.Arrow; StatusText.Text = "Ready"; }
    private void Status(string message) { StatusText.Text = message; }
    private void Done(string message, string path)
    {
        Ready(); StatusText.Text = message;
        if (File.Exists(path))
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); } catch { }
        }
        else if (Directory.Exists(path))
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", path) { UseShellExecute = true }); } catch { }
        }
    }
    private void Fail(string title, Exception ex) { Ready(); MessageBox.Show(this, ex.Message, title, MessageBoxButton.OK, MessageBoxImage.Error); }
    private static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }
}
