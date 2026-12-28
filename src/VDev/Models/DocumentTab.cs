using Avalonia.Media;
using AvaloniaEdit.Document;
using VDev.Core;
using VDev.Services;
using VDev.ViewModels;

namespace VDev.Models;

/// <summary>Scheda aperta nell'editor, con il proprio TextDocument e lo stato di modifica.</summary>
public sealed class DocumentTab : ObservableObject
{
    private string _filePath;
    private string _title;
    private bool _isDirty;
    private bool _isActive;
    private LanguageInfo _language;
    private IBrush _languageBrush = Brushes.Gray;
    private IBrush _languageSoftBrush = Brushes.Transparent;

    public DocumentTab(string? filePath, LanguageInfo language, TextDocument document, string? untitledName = null)
    {
        _filePath = filePath ?? "";
        _language = language;
        _title = string.IsNullOrEmpty(_filePath) ? untitledName ?? "Senza titolo" : Path.GetFileName(_filePath);
        Document = document;
        UpdateLanguageBrushes();
    }

    public TextDocument Document { get; }

    public string FilePath
    {
        get => _filePath;
        private set
        {
            if (SetProperty(ref _filePath, value))
            {
                OnPropertyChanged(nameof(IsUntitled));
                OnPropertyChanged(nameof(TooltipPath));
            }
        }
    }

    public string Title
    {
        get => _title;
        private set
        {
            if (SetProperty(ref _title, value))
            {
                OnPropertyChanged(nameof(TooltipPath));
            }
        }
    }

    public bool IsDirty
    {
        get => _isDirty;
        set => SetProperty(ref _isDirty, value);
    }

    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }

    public bool IsUntitled => string.IsNullOrEmpty(FilePath);

    public LanguageInfo Language => _language;

    public IBrush LanguageBrush => _languageBrush;
    public IBrush LanguageSoftBrush => _languageSoftBrush;

    public string Badge => LanguageBadges.For(_language);

    public string TooltipPath => IsUntitled ? Title : FilePath;

    // Stato del cursore preservato quando si cambia scheda.
    public int CaretOffset { get; set; }
    public int SelectionLength { get; set; }
    public double VerticalOffset { get; set; }
    public double HorizontalOffset { get; set; }

    public void SetFile(string path, LanguageInfo language)
    {
        FilePath = path;
        Title = Path.GetFileName(path);
        _language = language;
        OnPropertyChanged(nameof(Language));
        OnPropertyChanged(nameof(Badge));
        UpdateLanguageBrushes();
    }

    public void SetLanguage(LanguageInfo language)
    {
        _language = language;
        OnPropertyChanged(nameof(Language));
        OnPropertyChanged(nameof(Badge));
        UpdateLanguageBrushes();
    }

    public void RenameUntitled(string title)
    {
        if (!IsUntitled)
        {
            return;
        }

        Title = title;
    }

    private void UpdateLanguageBrushes()
    {
        var color = ThemeService.ParseColor(_language.ColorHex, Color.Parse("#94A3B8"));
        _languageBrush = new SolidColorBrush(color);
        _languageSoftBrush = new SolidColorBrush(Color.FromArgb(0x26, color.R, color.G, color.B));
        OnPropertyChanged(nameof(LanguageBrush));
        OnPropertyChanged(nameof(LanguageSoftBrush));
    }
}
