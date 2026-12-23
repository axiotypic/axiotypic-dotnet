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
    /// <summary>Matches a documentation ID with a count of type parameters, such as <c>M:A.B.mean``1(System.Double[])</c>.</summary>
    [GeneratedRegex(@"^M:(?<type>[^(]+)\.(?<name>[^.(]+)``\d+(?=\(|$)")]
    private static partial Regex GenericMethodId { get; }

    [GeneratedRegex(@"^\s*(- )?commentId: (?<id>.+)$", RegexOptions.Multiline)]
    private static partial Regex CommentId { get; }

    [GeneratedRegex(@"\b(warning|error)( \w+)?:", RegexOptions.IgnoreCase)]
    private static partial Regex Problem { get; }

    // docfx says this when <inheritdoc> supplies a parameter that the method also documents. It keeps the method's own
    // text, which is right. The C# compiler rejects a real duplicate.
    [GeneratedRegex(@"warning: Duplicate parameter '\w+' found in comments, the latter one is ignored\.")]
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

    /// <summary>Lists the documented members of an F# library that have no entry in the output of docfx.</summary>
    /// <remarks>
    /// This suits a library with signature files, because its XML file then describes only the public API.
    /// </remarks>
    public static IReadOnlyList<string> FindLostMembers(string documentation, IEnumerable<string> pages)
    {
        var found = pages
            .SelectMany(static page => CommentId.Matches(page))
            .Select(static match => match.Groups["id"].Value.Trim().Trim('\'', '"'))
            .ToHashSet(StringComparer.Ordinal);
        return [.. XDocument.Load(documentation).Descendants("member")
            .Select(static member => member.Attribute("name")!.Value)
            .Where(id => !found.Contains(id))];
    }

    /// <summary>Lists the warnings and errors in the output of docfx.</summary>
    public static IReadOnlyList<string> FindProblems(string output)
    {
        return [.. output.Split('\n', StringSplitOptions.TrimEntries)
            .Where(static line => Problem.IsMatch(line) && !InheritedParameter.IsMatch(line)
                && !MethodLink.IsMatch(line))];
    }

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
