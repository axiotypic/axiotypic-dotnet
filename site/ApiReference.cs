// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Axiotypic.Engineering;

/// <summary>Prepares assemblies for docfx, and finds what docfx reports or leaves out.</summary>
internal static partial class ApiReference
{
    /// <summary>Matches the source link of a member whose file is under <c>obj</c>.</summary>
    [GeneratedRegex(@"\r?\n  source:\r?\n    href: [^\r\n]*/obj/[^\r\n]*")]
    private static partial Regex GeneratedSource { get; }

    /// <summary>Matches a documentation ID with a count of type parameters, such as <c>M:A.B.mean``1(System.Double[])</c>.</summary>
    [GeneratedRegex(@"^M:(?<type>[^(]+)\.(?<name>[^.(]+)``\d+(?=\(|$)")]
    private static partial Regex GenericMethodId { get; }

    /// <summary>Matches a line of an item that gives its name, its documentation ID or the start of its summary.</summary>
    [GeneratedRegex(@"^(- |  )(?<key>uid|commentId|summary): (?<value>.+)$", RegexOptions.Multiline)]
    private static partial Regex ItemLine { get; }

    /// <summary>Matches a link in the text of a comment, or in its list of <c>seealso</c> links or exceptions.</summary>
    /// <remarks>
    /// docfx writes the text of a link after its name, as in <c>A.B?text=a+link</c>. It rejects a name with a question mark.
    /// </remarks>
    [GeneratedRegex(@"<xref href=\\?""(?<name>[^""\\?]+)|^\s+(- )?linkId: (?<name>.+)$|^\s+- type: (?<name>.+)$", RegexOptions.Multiline)]
    private static partial Regex Reference { get; }

    [GeneratedRegex(@"\b(warning|error)( \w+)?:", RegexOptions.IgnoreCase)]
    private static partial Regex Problem { get; }

    // docfx says this when a method documents a parameter and also inherits its text. It keeps the first text, and
    // FindInheritedFirst checks that the method's own text is first. The C# compiler rejects a real duplicate, and
    // FindRepeatedParameters finds those that the F# compiler accepts.
    [GeneratedRegex(@"^warning: Duplicate (type )?parameter '\w+' found in comments, the latter one is ignored\.$")]
    private static partial Regex InheritedParameter { get; }

    // docfx does not know the pages that Quarto writes. MethodPages.FindBrokenLinks checks that they exist.
    [GeneratedRegex(@"warning InvalidFileLink: Invalid file link:\(~/\.\./methods/[^)]+\)\.$")]
    private static partial Regex MethodLink { get; }

    /// <summary>
    /// Corrects the documentation IDs of F# functions that take units of measure. F# counts a unit as a type parameter
    /// in the XML file, but the compiled method has none, so docfx would drop the text without a warning.
    /// </summary>
    public static void CorrectMeasureIds(string assembly, string documentation)
    {
        var generic = ReadMethods(assembly);
        var document = XDocument.Load(documentation, LoadOptions.PreserveWhitespace);
        foreach (var name in document.Descendants("member").Select(static member => member.Attribute("name")!))
        {
            var match = GenericMethodId.Match(name.Value);
            if (match.Success
                && generic.TryGetValue($"{match.Groups["type"].Value}.{match.Groups["name"].Value}", out var isGeneric)
                && !isGeneric)
            {
                name.Value = $"M:{match.Groups["type"].Value}.{match.Groups["name"].Value}{name.Value[match.Length..]}";
            }
        }

        document.Save(documentation);
    }

    /// <summary>Removes the source link of each member that a source generator wrote. Its file is not in the repository.</summary>
    public static string RemoveGeneratedSources(string page) => GeneratedSource.Replace(page, "");

    /// <summary>
    /// Lists the documented members of an F# library that have no entry in the output of docfx, or have lost their summary.
    /// </summary>
    /// <remarks>
    /// This suits a library with signature files, because its XML file then describes only the public API.
    /// </remarks>
    public static IReadOnlyList<string> FindLostMembers(string documentation, IEnumerable<string> pages)
    {
        var items = pages.SelectMany(ReadItems).ToLookup(static item => item.CommentId, StringComparer.Ordinal);
        return [.. XDocument.Load(documentation).Descendants("member")
            .Where(member => !items[member.Attribute("name")!.Value]
                .Any(item => item.HasSummary || string.IsNullOrWhiteSpace(member.Element("summary")?.Value)))
            .Select(static member => member.Attribute("name")!.Value)];
    }

    /// <summary>
    /// Lists the links in comments to names in our libraries that do not exist. docfx shows them as plain text, without a
    /// warning. The C# compiler checks the names in its own comments, but the F# compiler does not.
    /// </summary>
    /// <param name="pages">The output of docfx.</param>
    /// <param name="otherLibraries">The XML files of our libraries that are not in the API reference.</param>
    /// <param name="internalTypes">The internal types that comments name on purpose.</param>
    public static IReadOnlyList<string> FindUnknownReferences(
        IReadOnlyCollection<string> pages, IEnumerable<string> otherLibraries, IEnumerable<string> internalTypes)
    {
        var known = pages.SelectMany(ReadItems).Select(static item => item.Uid)
            .Concat(otherLibraries
                .SelectMany(static path => XDocument.Load(path).Descendants("member"))
                .Select(static member => member.Attribute("name")!.Value[2..]))
            .Concat(internalTypes)
            .ToHashSet(StringComparer.Ordinal);
        return [.. pages
            .SelectMany(static page => Reference.Matches(page))
            .Select(static match => Uri.UnescapeDataString(Unquote(match.Groups["name"].Value)))
            .Where(name => name.StartsWith("Axiotypic.", StringComparison.Ordinal) && !known.Contains(name))
            .Distinct(StringComparer.Ordinal)];
    }

    /// <summary>Lists the warnings and errors in the output of docfx.</summary>
    public static IReadOnlyList<string> FindProblems(string output)
    {
        return [.. output.Split('\n', StringSplitOptions.TrimEntries)
            .Where(static line => Problem.IsMatch(line) && !InheritedParameter.IsMatch(line) && !MethodLink.IsMatch(line))];
    }

    /// <summary>Lists the members of an F# library that describe a parameter more than once. docfx drops the later text.</summary>
    public static IReadOnlyList<string> FindRepeatedParameters(string documentation)
    {
        return [.. XDocument.Load(documentation).Descendants("member")
            .SelectMany(static member => member.Elements()
                .Where(static element => element.Name.LocalName is "param" or "typeparam")
                .GroupBy(static element => (element.Name, Parameter: element.Attribute("name")?.Value))
                .Where(static group => group.Count() > 1)
                .Select(group => $"{member.Attribute("name")!.Value} describes '{group.Key.Parameter}' more than once."))];
    }

    /// <summary>
    /// Lists the members that inherit text before they give their own. docfx keeps the first text and drops the later one.
    /// </summary>
    public static IReadOnlyList<string> FindInheritedFirst(string documentation)
    {
        return [.. XDocument.Load(documentation).Descendants("member")
            .Where(static member => member.Elements("inheritdoc").FirstOrDefault() is { } inherited
                && inherited.ElementsAfterSelf().Any(static element => element.Name.LocalName
                    is "summary" or "remarks" or "returns" or "value" or "example" or "param" or "typeparam"))
            .Select(static member => $"{member.Attribute("name")!.Value} has text of its own after <inheritdoc>.")];
    }

    /// <summary>Reads the items that a page of docfx output describes, and not those that it only refers to.</summary>
    private static List<(string Uid, string CommentId, bool HasSummary)> ReadItems(string page)
    {
        var items = new List<(string Uid, string CommentId, bool HasSummary)>();
        var text = page.ReplaceLineEndings("\n").Split("\nreferences:\n")[0];
        foreach (Match line in ItemLine.Matches(text))
        {
            var value = Unquote(line.Groups["value"].Value);
            switch (line.Groups["key"].Value)
            {
                case "uid":
                    items.Add((value, "", false));
                    break;
                case "commentId":
                    items[^1] = items[^1] with { CommentId = value };
                    break;
                default:
                    items[^1] = items[^1] with { HasSummary = value.Length > 0 };
                    break;
            }
        }

        return items;
    }

    private static string Unquote(string value) => value.Trim().Trim('\'', '"');

    /// <summary>Maps the full name of each method to whether any method of that name has type parameters.</summary>
    private static Dictionary<string, bool> ReadMethods(string assembly)
    {
        using var file = new PEReader(File.OpenRead(assembly));
        var metadata = file.GetMetadataReader();
        var generic = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var handle in metadata.TypeDefinitions)
        {
            var type = metadata.GetTypeDefinition(handle);
            var typeName = GetFullName(metadata, type);
            foreach (var methodHandle in type.GetMethods())
            {
                var method = metadata.GetMethodDefinition(methodHandle);
                var name = $"{typeName}.{metadata.GetString(method.Name)}";
                generic[name] = generic.GetValueOrDefault(name) || method.GetGenericParameters().Count > 0;
            }
        }

        return generic;
    }

    private static string GetFullName(MetadataReader metadata, TypeDefinition type)
    {
        var name = metadata.GetString(type.Name);
        if (!type.GetDeclaringType().IsNil)
        {
            return $"{GetFullName(metadata, metadata.GetTypeDefinition(type.GetDeclaringType()))}.{name}";
        }

        return type.Namespace.IsNil ? name : $"{metadata.GetString(type.Namespace)}.{name}";
    }
}
