using System.Xml;
using System.Xml.Linq;

namespace SmashingEditor.WorldCode;

/// <summary>
/// Reads and updates SDK-style world csproj files with <c>XDocument</c> (AOT-safe, no
/// <c>XmlSerializer</c>). World files are <c>Compile</c> items whose <c>Category</c> is
/// <see cref="SceneCategory"/>.
/// </summary>
public static class WorldProjectFile
{
    public const string SceneCategory = "Scene";

    public static IReadOnlyList<string> ReadSceneFiles(string projectPath)
    {
        string fullPath = Path.GetFullPath(projectPath);
        if (!File.Exists(fullPath))
        {
            return [];
        }

        string directory = Path.GetDirectoryName(fullPath) ?? ".";
        XDocument document = XDocument.Load(fullPath);
        XNamespace ns = document.Root?.Name.Namespace ?? XNamespace.None;
        List<string> files = [];

        foreach (XElement compile in document.Descendants(ns + "Compile"))
        {
            if (!IsSceneCompile(compile, ns))
            {
                continue;
            }

            string? include = compile.Attribute("Include")?.Value ?? compile.Attribute("Update")?.Value;
            if (string.IsNullOrWhiteSpace(include) || include.Contains('*', StringComparison.Ordinal))
            {
                continue;
            }

            string resolved = Path.GetFullPath(Path.Combine(directory, include));
            if (File.Exists(resolved) && IsUnderDirectory(directory, resolved))
            {
                files.Add(resolved);
            }
        }

        files.Sort(StringComparer.OrdinalIgnoreCase);
        return files;
    }

    public static void AddSceneCompile(string projectPath, string worldFileName)
    {
        string fullPath = Path.GetFullPath(projectPath);
        string include = Path.GetFileName(worldFileName);
        if (ReadSceneFiles(fullPath).Any(file =>
                string.Equals(Path.GetFileName(file), include, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        XDocument document = XDocument.Load(fullPath);
        XElement root = document.Root
                        ?? throw new WorldCodeFormatException(fullPath, 0, "Project file has no root element.");
        XNamespace ns = root.Name.Namespace;

        XElement compile = new(
            ns + "Compile",
            new XAttribute("Include", include),
            new XElement(ns + "Category", SceneCategory));

        XElement? group = root.Elements(ns + "ItemGroup")
            .LastOrDefault(itemGroup => itemGroup.Elements(ns + "Compile").Any());
        if (group is null)
        {
            group = new XElement(ns + "ItemGroup");
            root.Add(group);
        }

        group.Add(compile);
        WriteDocument(fullPath, document);
    }

    public static void RenameSceneCompile(string projectPath, string oldWorldFileName, string newWorldFileName)
    {
        string fullPath = Path.GetFullPath(projectPath);
        string oldInclude = Path.GetFileName(oldWorldFileName);
        string newInclude = Path.GetFileName(newWorldFileName);
        if (string.Equals(oldInclude, newInclude, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (ReadSceneFiles(fullPath).Any(file =>
                string.Equals(Path.GetFileName(file), newInclude, StringComparison.OrdinalIgnoreCase)))
        {
            throw new WorldCodeFormatException(fullPath, 0, $"World already exists ({newInclude}).");
        }

        XDocument document = XDocument.Load(fullPath);
        XNamespace ns = document.Root?.Name.Namespace ?? XNamespace.None;
        bool renamed = false;
        foreach (XElement compile in document.Descendants(ns + "Compile"))
        {
            if (!IsSceneCompile(compile, ns))
            {
                continue;
            }

            XAttribute? include = compile.Attribute("Include") ?? compile.Attribute("Update");
            if (include is null
                || !string.Equals(Path.GetFileName(include.Value), oldInclude, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            include.Value = newInclude;
            renamed = true;
        }

        if (!renamed)
        {
            return;
        }

        WriteDocument(fullPath, document);
    }

    public static void RemoveSceneCompile(string projectPath, string worldFileName)
    {
        string fullPath = Path.GetFullPath(projectPath);
        string includeName = Path.GetFileName(worldFileName);
        XDocument document = XDocument.Load(fullPath);
        XNamespace ns = document.Root?.Name.Namespace ?? XNamespace.None;
        List<XElement> remove = [];
        foreach (XElement compile in document.Descendants(ns + "Compile"))
        {
            if (!IsSceneCompile(compile, ns))
            {
                continue;
            }

            string? include = compile.Attribute("Include")?.Value ?? compile.Attribute("Update")?.Value;
            if (include is not null
                && string.Equals(Path.GetFileName(include), includeName, StringComparison.OrdinalIgnoreCase))
            {
                remove.Add(compile);
            }
        }

        if (remove.Count == 0)
        {
            return;
        }

        foreach (XElement compile in remove)
        {
            compile.Remove();
        }

        WriteDocument(fullPath, document);
    }

    private static void WriteDocument(string fullPath, XDocument document)
    {
        using MemoryStream stream = new();
        XmlWriterSettings settings = new()
        {
            Indent = true,
            IndentChars = "    ",
            OmitXmlDeclaration = true,
            NewLineChars = DetectNewLine(fullPath),
            Encoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        };
        using (XmlWriter writer = XmlWriter.Create(stream, settings))
        {
            document.Save(writer);
        }

        string text = System.Text.Encoding.UTF8.GetString(stream.ToArray());
        if (!text.EndsWith(settings.NewLineChars, StringComparison.Ordinal))
        {
            text += settings.NewLineChars;
        }

        AtomicTextFile.Write(fullPath, text);
    }

    private static bool IsSceneCompile(XElement compile, XNamespace ns)
    {
        string? category = compile.Element(ns + "Category")?.Value
                           ?? compile.Attribute("Category")?.Value;
        return string.Equals(category?.Trim(), SceneCategory, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsUnderDirectory(string directory, string filePath)
    {
        string root = Path.GetFullPath(directory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        string full = Path.GetFullPath(filePath);
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase)
               || string.Equals(
                   Path.GetDirectoryName(full),
                   Path.GetFullPath(directory),
                   StringComparison.OrdinalIgnoreCase);
    }

    private static string DetectNewLine(string path)
    {
        string text = File.ReadAllText(path);
        return text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
    }
}
