// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Axiotypic.Localization.Generators.Resources;

/// <summary>
/// Creates the generator's diagnostics with IDs made of a prefix and a four-digit number.
/// </summary>
/// <param name="prefix">The prefix of every ID. <see cref="DefaultPrefix"/> unless the host configures another.</param>
internal sealed class Diagnostics(string prefix)
{
    public const string DefaultPrefix = "AXRG";

    private const string Category = "Axiotypic.Localization.Generators.Resources";

    /// <summary>The diagnostics with the default prefix.</summary>
    public static Diagnostics Default { get; } = new(DefaultPrefix);

    public string Prefix { get; } = prefix;

    /// <summary>
    /// Reports whether a prefix makes IDs that <c>#pragma warning</c>, <c>NoWarn</c> and <c>.editorconfig</c> accept:
    /// an ASCII letter followed by ASCII letters, digits or underscores.
    /// </summary>
    public static bool IsValidPrefix(string prefix)
    {
        if (string.IsNullOrEmpty(prefix) || !IsAsciiLetter(prefix[0]))
        {
            return false;
        }

        foreach (var c in prefix)
        {
            if (!IsAsciiLetter(c) && c is not (>= '0' and <= '9') and not '_')
            {
                return false;
            }
        }

        return true;

        static bool IsAsciiLetter(char c) => c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z');
    }

    private string GetId(int id)
    {
        return $"{Prefix}{id:D4}";
    }

    public string FailedToReadFileDiagnosticId => GetId(1);

    // Number 2 reported a second '=' in a line. It is retired: do not use it for another diagnostic.

    public string EmptyHoleDiagnosticId => GetId(3);

    public string NoNameInHoleDiagnosticId => GetId(4);

    public string NoTypeInHoleDiagnosticId => GetId(5);

    public string DuplicateKeyDiagnosticId => GetId(6);

    public string InvalidKeyDiagnosticId => GetId(7);

    public string ResourceFileNotFoundDiagnosticId => GetId(8);

    public string ConflictingTypeConstraintDiagnosticId => GetId(9);

    public string UnclosedHoleDiagnosticId => GetId(10);

    public string UnescapedClosingBraceDiagnosticId => GetId(11);

    public string InvalidHoleNameDiagnosticId => GetId(12);

    public string InvalidDiagnosticPrefixDiagnosticId => GetId(13);

    public string UnsupportedProviderDiagnosticId => GetId(14);

    public string InvalidHoleTypeDiagnosticId => GetId(15);

    public string UnsupportedResourceDiagnosticId => GetId(16);

    public string InvalidBaseTypeDiagnosticId => GetId(17);

    public Diagnostic FailedToReadFile(string path)
    {
        return Create(
            FailedToReadFileDiagnosticId,
            "Failed to read file",
            "Could not read the additional file '{0}'.",
            DiagnosticSeverity.Warning,
            Location.None,
            path);
    }

    public Diagnostic EmptyHole(string path, TextLine line, int start, int end)
    {
        return Create(
            EmptyHoleDiagnosticId,
            "Empty resource string value hole",
            "A hole in a resource string value must not be empty.",
            DiagnosticSeverity.Error,
            CreateLocation(path, line, start, end));
    }

    public Diagnostic NoNameInHole(string path, TextLine line, int start, int end)
    {
        return Create(
            NoNameInHoleDiagnosticId,
            "Resource string value hole is missing an identifier",
            "All holes in resource string values must have a valid (non-empty and not \":\") identifier.",
            DiagnosticSeverity.Error,
            CreateLocation(path, line, start, end));
    }

    public Diagnostic NoTypeInHole(string path, TextLine line, int start, int end)
    {
        return Create(
            NoTypeInHoleDiagnosticId,
            "Resource string value hole is missing a type",
            "Resource string value is missing a type. Either add one, or remove the \":\" delimiter.",
            DiagnosticSeverity.Error,
            CreateLocation(path, line, start, end));
    }

    public Diagnostic DuplicateKey(string path, TextLine line, string key)
    {
        return Create(
            DuplicateKeyDiagnosticId,
            "Duplicate resource key",
            "Duplicate key '{0}' found. Keys that differ only by case are duplicates.",
            DiagnosticSeverity.Error,
            CreateLocation(path, line, 0, key.Length),
            key);
    }

    public Diagnostic InvalidKey(string path, TextLine line, string key)
    {
        return Create(
            InvalidKeyDiagnosticId,
            "Invalid resource key",
            "Key '{0}' must be a valid C# identifier distinct from the provider name and its reserved members.",
            DiagnosticSeverity.Error,
            CreateLocation(path, line, 0, key.Length),
            key);
    }

    public Diagnostic ResourceFileNotFound(string path)
    {
        return Create(
            ResourceFileNotFoundDiagnosticId,
            "No suitable resource file found",
            "No suitable resource file found for '{0}'.",
            DiagnosticSeverity.Warning,
            Location.None,
            path);
    }

    public Diagnostic ConflictingTypeConstraint(string path, TextLine line, int start, int end, string name)
    {
        return Create(
            ConflictingTypeConstraintDiagnosticId,
            "Conflicting type constraint",
            "Conflicting type constraint for resource hole with name '{0}'.",
            DiagnosticSeverity.Error,
            CreateLocation(path, line, start, end),
            name);
    }

    public Diagnostic UnclosedHole(string path, TextLine line, int start, int end)
    {
        return Create(
            UnclosedHoleDiagnosticId,
            "Unclosed resource string value hole",
            "A hole in a resource string value is missing a closing '}'.",
            DiagnosticSeverity.Error,
            CreateLocation(path, line, start, end));
    }

    public Diagnostic UnescapedClosingBrace(string path, TextLine line, int start, int end)
    {
        return Create(
            UnescapedClosingBraceDiagnosticId,
            "Unescaped closing brace in resource string value",
            "Closing '}' in a resource string value must be escaped as '}}'.",
            DiagnosticSeverity.Error,
            CreateLocation(path, line, start, end));
    }

    public Diagnostic InvalidHoleName(string path, TextLine line, int start, int end, string name)
    {
        return Create(
            InvalidHoleNameDiagnosticId,
            "Invalid resource string value hole identifier",
            "Hole identifier '{0}' is not a valid C# identifier or non-negative integer index.",
            DiagnosticSeverity.Error,
            CreateLocation(path, line, start, end),
            name);
    }

    public Diagnostic InvalidHoleType(string path, TextLine line, int start, int end, string type)
    {
        return Create(
            InvalidHoleTypeDiagnosticId,
            "Invalid resource string value hole type",
            "Hole type '{0}' is not a valid C# type name.",
            DiagnosticSeverity.Error,
            CreateLocation(path, line, start, end),
            type);
    }

    public Diagnostic InvalidDiagnosticPrefix(string prefix)
    {
        return Create(
            InvalidDiagnosticPrefixDiagnosticId,
            "Invalid diagnostic prefix",
            "The diagnostic prefix '{0}' set by ResourceProviderDiagnosticPrefix is not an ASCII letter followed by letters, digits or underscores. The default prefix is used instead.",
            DiagnosticSeverity.Warning,
            Location.None,
            SymbolDisplay.FormatLiteral(prefix, quote: false));
    }

    public Diagnostic UnsupportedProvider(Location location, string name)
    {
        return Create(
            UnsupportedProviderDiagnosticId,
            "Unsupported resource provider declaration",
            "Declare '{0}' as a non-generic, concrete partial class with a name distinct from its generated members. All containing types must be partial. No type in the chain can be file-local.",
            DiagnosticSeverity.Error,
            location,
            name);
    }

    public Diagnostic UnsupportedResource(Location location, string name)
    {
        return Create(
            UnsupportedResourceDiagnosticId,
            "Unsupported resource type",
            "The resource type '{0}' and its containing types cannot be generic or file-local.",
            DiagnosticSeverity.Error,
            location,
            name);
    }

    public Diagnostic InvalidBaseType()
    {
        return Create(
            InvalidBaseTypeDiagnosticId,
            "Invalid resource provider base class",
            "Set ResourceProviderBase to a type name with '.' between namespaces and '+' before nested types.",
            DiagnosticSeverity.Error,
            Location.None);
    }

    private static Diagnostic Create(
        string id, string title, string message, DiagnosticSeverity severity, Location location, params object[] arguments)
    {
        var descriptor = new DiagnosticDescriptor(id, title, message, Category, severity, isEnabledByDefault: true);
        return Diagnostic.Create(descriptor, location, arguments);
    }

    private static Location CreateLocation(string path, TextLine line, int start, int end)
    {
        var clampedStart = Math.Max(0, Math.Min(start, line.Span.Length));
        var clampedEnd = Math.Max(clampedStart, Math.Min(end, line.Span.Length));
        var textSpan = new TextSpan(line.Start + clampedStart, clampedEnd - clampedStart);
        var startPos = new LinePosition(line.LineNumber, clampedStart);
        var endPos = new LinePosition(line.LineNumber, clampedEnd);
        var pos = new LinePositionSpan(startPos, endPos);
        return Location.Create(path, textSpan, pos);
    }
}
