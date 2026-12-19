// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.CodeAnalysis;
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

    public string MultipleEqualsDelimitersDiagnosticId => GetId(2);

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

    public Diagnostic FailedToReadFile(string path)
    {
        var d = new DiagnosticDescriptor(
            FailedToReadFileDiagnosticId,
            "Failed to read file",
            "Failed to read file '{0}'. Are you missing an AdditionalFile in your project file? Some operating systems are case-sensitive.",
            Category,
            DiagnosticSeverity.Warning,
            isEnabledByDefault: true
        );

        return Diagnostic.Create(d, Location.None, path);
    }

    internal Diagnostic MultipleEqualsDelimiters(Location location)
    {
        var d = new DiagnosticDescriptor(
            MultipleEqualsDelimitersDiagnosticId,
            "Multiple key value delimiters",
            "Multiple key value delimiters ('=') found.",
            Category,
            DiagnosticSeverity.Warning,
            isEnabledByDefault: true
        );

        return Diagnostic.Create(d, location);
    }

    internal Diagnostic MultipleEqualsDelimiters(string path, TextLine line, int position)
    {
        var location = CreateLocation(path, line, position, position + 1);
        return MultipleEqualsDelimiters(location);
    }

    internal Diagnostic EmptyHole(Location location)
    {
        var d = new DiagnosticDescriptor(
            EmptyHoleDiagnosticId,
            "Empty resource string value hole",
            "A hole in a resource string value must not be empty.",
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true
        );

        return Diagnostic.Create(d, location);
    }

    internal Diagnostic EmptyHole(string path, TextLine line, int start, int end)
    {
        var location = CreateLocation(path, line, start, end);
        return EmptyHole(location);
    }

    internal Diagnostic NoNameInHole(Location location)
    {
        var d = new DiagnosticDescriptor(
            NoNameInHoleDiagnosticId,
            "Resource string value hole is missing an identifier",
            "All holes in resource string values must have a valid (non-empty and not \":\") identifier.",
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true
        );

        return Diagnostic.Create(d, location);
    }

    internal Diagnostic NoNameInHole(string path, TextLine line, int start, int end)
    {
        var location = CreateLocation(path, line, start, end);
        return NoNameInHole(location);
    }

    internal Diagnostic NoTypeInHole(Location location)
    {
        var d = new DiagnosticDescriptor(
            NoTypeInHoleDiagnosticId,
            "Resource string value hole is missing a type",
            "Resource string value is missing a type. Either add one, or remove the \":\" delimiter.",
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true
        );

        return Diagnostic.Create(d, location);
    }

    internal Diagnostic NoTypeInHole(string path, TextLine line, int start, int end)
    {
        var location = CreateLocation(path, line, start, end);
        return NoTypeInHole(location);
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

    internal Diagnostic DuplicateKey(Location location, string key)
    {
        var d = new DiagnosticDescriptor(
            DuplicateKeyDiagnosticId,
            "Duplicate resource key",
            "Duplicate key '{0}' found.",
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true
        );

        return Diagnostic.Create(d, location, key);
    }

    internal Diagnostic DuplicateKey(string path, TextLine line, string key)
    {
        var location = CreateLocation(path, line, 0, key.Length);
        return DuplicateKey(location, key);
    }

    internal Diagnostic InvalidKey(Location location, string key)
    {
        var d = new DiagnosticDescriptor(
            InvalidKeyDiagnosticId,
            "Invalid resource key",
            "Key '{0}' must be a valid C# identifier distinct from the provider name and its reserved members.",
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true
        );

        return Diagnostic.Create(d, location, key);
    }

    internal Diagnostic InvalidKey(string path, TextLine line, int start, string key)
    {
        var location = CreateLocation(path, line, start, start + key.Length);
        return InvalidKey(location, key);
    }

    internal Diagnostic ResourceFileNotFound(string path)
    {
        var d = new DiagnosticDescriptor(
            ResourceFileNotFoundDiagnosticId,
            "No suitable resource file found",
            "No suitable resource file found for '{0}'.",
            Category,
            DiagnosticSeverity.Warning,
            isEnabledByDefault: true
        );

        return Diagnostic.Create(d, Location.None, path);
    }

    public Diagnostic ConflictingTypeConstraint(Location location, string name)
    {
        var d = new DiagnosticDescriptor(
            ConflictingTypeConstraintDiagnosticId,
            "Conflicting type constraint",
            "Conflicting type constraint for resource hole with name '{0}'.",
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true
        );

        return Diagnostic.Create(d, location, name);
    }

    public Diagnostic ConflictingTypeConstraint(string path, TextLine line, int start, int end, string name)
    {
        var location = CreateLocation(path, line, start, end);
        return ConflictingTypeConstraint(location, name);
    }

    public Diagnostic UnclosedHole(Location location)
    {
        var d = new DiagnosticDescriptor(
            UnclosedHoleDiagnosticId,
            "Unclosed resource string value hole",
            "A hole in a resource string value is missing a closing '}'.",
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true
        );

        return Diagnostic.Create(d, location);
    }

    public Diagnostic UnclosedHole(string path, TextLine line, int start, int end)
    {
        var location = CreateLocation(path, line, start, end);
        return UnclosedHole(location);
    }

    public Diagnostic UnescapedClosingBrace(Location location)
    {
        var d = new DiagnosticDescriptor(
            UnescapedClosingBraceDiagnosticId,
            "Unescaped closing brace in resource string value",
            "Closing '}' in a resource string value must be escaped as '}}'.",
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true
        );

        return Diagnostic.Create(d, location);
    }

    public Diagnostic UnescapedClosingBrace(string path, TextLine line, int start, int end)
    {
        var location = CreateLocation(path, line, start, end);
        return UnescapedClosingBrace(location);
    }

    public Diagnostic InvalidHoleName(Location location, string name)
    {
        var d = new DiagnosticDescriptor(
            InvalidHoleNameDiagnosticId,
            "Invalid resource string value hole identifier",
            "Hole identifier '{0}' is not a valid C# identifier or non-negative integer index.",
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true
        );

        return Diagnostic.Create(d, location, name);
    }

    public Diagnostic InvalidHoleName(string path, TextLine line, int start, int end, string name)
    {
        var location = CreateLocation(path, line, start, end);
        return InvalidHoleName(location, name);
    }

    public Diagnostic InvalidDiagnosticPrefix(string prefix)
    {
        var d = new DiagnosticDescriptor(
            InvalidDiagnosticPrefixDiagnosticId,
            "Invalid diagnostic prefix",
            "The diagnostic prefix '{0}' set by ResourceProviderDiagnosticPrefix is not an ASCII letter followed by letters, digits or underscores. The default prefix is used instead.",
            Category,
            DiagnosticSeverity.Warning,
            isEnabledByDefault: true
        );

        return Diagnostic.Create(d, Location.None, prefix);
    }

    public Diagnostic UnsupportedProvider(Location location, string name)
    {
        var descriptor = new DiagnosticDescriptor(
            UnsupportedProviderDiagnosticId,
            "Unsupported resource provider declaration",
            "Declare '{0}' as a non-generic partial class. Providers cannot be records, abstract, static or file-local.",
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        return Diagnostic.Create(descriptor, location, name);
    }
}
