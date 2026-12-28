namespace VDev.Core;

public enum RunKind
{
    None,
    C,
    CSharp,
    JavaScript,
    Python,
}

/// <summary>Descrizione di un linguaggio supportato: evidenziazione, colore e runner.</summary>
public sealed record LanguageInfo(
    string Id,
    string DisplayName,
    string Scope,
    string ColorHex,
    RunKind RunKind,
    bool IsPrimary = false);

public static class LanguageRegistry
{
    public static readonly LanguageInfo PlainText =
        new("plaintext", "Testo semplice", "text.plain", "#94A3B8", RunKind.None);

    private static readonly Dictionary<string, LanguageInfo> ByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        [".c"] = new("c", "C", "source.c", "#A5B4FC", RunKind.C, true),
        [".h"] = new("c", "C", "source.c", "#A5B4FC", RunKind.C, true),
        [".cs"] = new("csharp", "C#", "source.cs", "#C084FC", RunKind.CSharp, true),
        [".csx"] = new("csharp", "C#", "source.cs", "#C084FC", RunKind.CSharp, true),
        [".js"] = new("javascript", "JavaScript", "source.js", "#FACC15", RunKind.JavaScript, true),
        [".mjs"] = new("javascript", "JavaScript", "source.js", "#FACC15", RunKind.JavaScript, true),
        [".cjs"] = new("javascript", "JavaScript", "source.js", "#FACC15", RunKind.JavaScript, true),
        [".jsx"] = new("javascript", "JavaScript", "source.js.jsx", "#FACC15", RunKind.JavaScript, true),
        [".py"] = new("python", "Python", "source.python", "#38BDF8", RunKind.Python, true),
        [".pyw"] = new("python", "Python", "source.python", "#38BDF8", RunKind.Python, true),

        [".ts"] = new("typescript", "TypeScript", "source.ts", "#60A5FA", RunKind.None),
        [".mts"] = new("typescript", "TypeScript", "source.ts", "#60A5FA", RunKind.None),
        [".cts"] = new("typescript", "TypeScript", "source.ts", "#60A5FA", RunKind.None),
        [".tsx"] = new("typescript", "TypeScript", "source.tsx", "#60A5FA", RunKind.None),
        [".json"] = new("json", "JSON", "source.json", "#FBBF24", RunKind.None),
        [".jsonc"] = new("json", "JSON", "source.json.comments", "#FBBF24", RunKind.None),
        [".md"] = new("markdown", "Markdown", "text.html.markdown", "#7DD3FC", RunKind.None),
        [".markdown"] = new("markdown", "Markdown", "text.html.markdown", "#7DD3FC", RunKind.None),
        [".html"] = new("html", "HTML", "text.html.basic", "#FB923C", RunKind.None),
        [".htm"] = new("html", "HTML", "text.html.basic", "#FB923C", RunKind.None),
        [".css"] = new("css", "CSS", "source.css", "#38BDF8", RunKind.None),
        [".scss"] = new("scss", "SCSS", "source.scss", "#F472B6", RunKind.None),
        [".xml"] = new("xml", "XML", "text.xml", "#FDBA74", RunKind.None),
        [".xaml"] = new("xml", "XAML", "text.xml", "#FDBA74", RunKind.None),
        [".csproj"] = new("xml", "MSBuild", "text.xml", "#FDBA74", RunKind.None),
        [".props"] = new("xml", "MSBuild", "text.xml", "#FDBA74", RunKind.None),
        [".targets"] = new("xml", "MSBuild", "text.xml", "#FDBA74", RunKind.None),
        [".axaml"] = new("xml", "Avalonia XAML", "text.xml", "#FDBA74", RunKind.None),
        [".svg"] = new("xml", "SVG", "text.xml", "#FDBA74", RunKind.None),
        [".sh"] = new("shellscript", "Shell", "source.shell", "#86EFAC", RunKind.None),
        [".bash"] = new("shellscript", "Shell", "source.shell", "#86EFAC", RunKind.None),
        [".zsh"] = new("shellscript", "Shell", "source.shell", "#86EFAC", RunKind.None),
        [".yml"] = new("yaml", "YAML", "source.yaml", "#F472B6", RunKind.None),
        [".yaml"] = new("yaml", "YAML", "source.yaml", "#F472B6", RunKind.None),
        [".toml"] = new("toml", "TOML", "source.toml", "#FB923C", RunKind.None),
        [".sql"] = new("sql", "SQL", "source.sql", "#FBBF24", RunKind.None),
        [".java"] = new("java", "Java", "source.java", "#FB923C", RunKind.None),
        [".go"] = new("go", "Go", "source.go", "#22D3EE", RunKind.None),
        [".rs"] = new("rust", "Rust", "source.rust", "#FB923C", RunKind.None),
        [".rb"] = new("ruby", "Ruby", "source.ruby", "#F87171", RunKind.None),
        [".php"] = new("php", "PHP", "source.php", "#A5B4FC", RunKind.None),
        [".lua"] = new("lua", "Lua", "source.lua", "#60A5FA", RunKind.None),
        [".txt"] = PlainText,
        [".log"] = PlainText,
    };

    private static readonly Dictionary<string, LanguageInfo> ByFileName = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Dockerfile"] = new("dockerfile", "Dockerfile", "source.dockerfile", "#38BDF8", RunKind.None),
        ["Makefile"] = new("makefile", "Makefile", "source.makefile", "#86EFAC", RunKind.None),
        ["CMakeLists.txt"] = new("cmake", "CMake", "source.cmake", "#94A3B8", RunKind.None),
        [".gitignore"] = new("gitignore", "Git Ignore", "source.gitignore", "#94A3B8", RunKind.None),
        [".editorconfig"] = new("editorconfig", "EditorConfig", "source.ini", "#94A3B8", RunKind.None),
        ["LICENSE"] = PlainText,
        ["README"] = PlainText,
    };

    public static readonly IReadOnlyList<LanguageInfo> Primary =
    [
        new("c", "C", "source.c", "#A5B4FC", RunKind.C, true),
        new("csharp", "C#", "source.cs", "#C084FC", RunKind.CSharp, true),
        new("javascript", "JavaScript", "source.js", "#FACC15", RunKind.JavaScript, true),
        new("python", "Python", "source.python", "#38BDF8", RunKind.Python, true),
    ];

    public static LanguageInfo GetByPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return PlainText;
        }

        var fileName = Path.GetFileName(path);
        if (ByFileName.TryGetValue(fileName, out var byName))
        {
            return byName;
        }

        var extension = Path.GetExtension(fileName);
        return ByExtension.TryGetValue(extension, out var byExtension) ? byExtension : PlainText;
    }

    public static bool CanRun(string? path) => GetByPath(path).RunKind != RunKind.None;
}
