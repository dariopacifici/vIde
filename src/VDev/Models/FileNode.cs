using Avalonia;
using Avalonia.Media;
using VDev.Core;
using VDev.Services;
using VDev.ViewModels;

namespace VDev.Models;

/// <summary>Nodo dell'albero file (appiattito in ExplorerItems per una lista virtualizzata).</summary>
public sealed class FileNode : ObservableObject
{
    private bool _isExpanded;

    public FileNode(string name, string fullPath, bool isDirectory, int depth)
    {
        Name = name;
        FullPath = fullPath;
        IsDirectory = isDirectory;
        Depth = depth;

        if (isDirectory)
        {
            IconBrush = new SolidColorBrush(Color.Parse("#8FA6BF"));
        }
        else
        {
            var language = LanguageRegistry.GetByPath(fullPath);
            IconBrush = new SolidColorBrush(ThemeService.ParseColor(
                language.Id == "plaintext" ? "#64748B" : language.ColorHex,
                Color.Parse("#64748B")));
        }
    }

    public string Name { get; }
    public string FullPath { get; }
    public bool IsDirectory { get; }
    public int Depth { get; }
    public IBrush IconBrush { get; }
    public bool IsFile => !IsDirectory;
    public string TooltipPath => FullPath;
    public Thickness Indent => new(6 + Depth * 14, 0, 8, 0);

    public List<FileNode> Children { get; } = [];
    public bool ChildrenLoaded { get; set; }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (SetProperty(ref _isExpanded, value))
            {
                OnPropertyChanged(nameof(ShowChevronRight));
                OnPropertyChanged(nameof(ShowChevronDown));
            }
        }
    }

    public bool ShowChevronRight => IsDirectory && !IsExpanded;
    public bool ShowChevronDown => IsDirectory && IsExpanded;
}
