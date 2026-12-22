// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.ObjectModel;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Axiotypic.Localization.Generators.Resources.Parsing;

internal static class ResourceValueParser
{
    public static bool TryParseLine(
        TextLine line,
        string filePath,
        Action<Diagnostic> reportDiagnostic,
        out ResourceItem? resourceItem)
    {
        return TryParseLine(line, filePath, null, Diagnostics.Default, reportDiagnostic, out resourceItem);
    }

    internal static bool TryParseLine(
        TextLine line,
        string filePath,
        string? providerName,
        Diagnostics diagnostics,
        Action<Diagnostic> reportDiagnostic,
        out ResourceItem? resourceItem)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentNullException(nameof(filePath));
        }

        if (reportDiagnostic is null)
        {
            throw new ArgumentNullException(nameof(reportDiagnostic));
        }

        var span = line.ToString().AsSpan();
        var trimmedStart = span.TrimStart();

        if (trimmedStart.IsEmpty || trimmedStart[0] is '#' or ';')
        {
            resourceItem = null;
            return false;
        }

        // As in the build, the first '=' ends the key and any other is part of the value.
        var delimiterIndex = span.IndexOf('=');

        if (delimiterIndex < 0)
        {
            // Not a key-value pair.
            resourceItem = null;
            return false;
        }

        // MSBuild removes one space before the delimiter and skips a line that starts with a space or a tab. Any other
        // whitespace stays in the key, where it is invalid, so a method always has a resource to read.
        var keyLength = delimiterIndex > 0 && span[delimiterIndex - 1] == ' ' ? delimiterIndex - 1 : delimiterIndex;
        var key = span.Slice(0, keyLength).ToString();

        if (!IsValidResourceKey(key) || key == providerName)
        {
            reportDiagnostic(diagnostics.InvalidKey(filePath, line, key));
            resourceItem = null;
            return false;
        }

        var offset = delimiterIndex + 1;
        var valueSpan = span.Slice(offset);

        // Keep diagnostic offsets relative to the original line after trimming.
        var withoutLeadingWhitespace = valueSpan.TrimStart();
        var trimmedLeadingCharCount = valueSpan.Length - withoutLeadingWhitespace.Length;
        offset += trimmedLeadingCharCount;

        var trimmedValue = withoutLeadingWhitespace.TrimEnd();

        if (!TryParseValue(trimmedValue, filePath, line, offset, diagnostics, reportDiagnostic, out var holes))
        {
            resourceItem = null;
            return false;
        }

        resourceItem = ResourceItem.Create(key, holes);
        return true;
    }

    public static bool TryParseValue(
        ReadOnlySpan<char> source,
        string path,
        TextLine line,
        int offset,
        Action<Diagnostic> reportDiagnostic,
        out ReadOnlyCollection<Hole> holes)
    {
        return TryParseValue(source, path, line, offset, Diagnostics.Default, reportDiagnostic, out holes);
    }

    internal static bool TryParseValue(
        ReadOnlySpan<char> source,
        string path,
        TextLine line,
        int offset,
        Diagnostics diagnostics,
        Action<Diagnostic> reportDiagnostic,
        out ReadOnlyCollection<Hole> holes)
    {
        if (reportDiagnostic is null)
        {
            throw new ArgumentNullException(nameof(reportDiagnostic));
        }

        List<Hole> holesList = [];

        var sourceIndex = 0;
        var anyErrors = false;

        while (sourceIndex < source.Length)
        {
            var braceOffset = source.Slice(sourceIndex).IndexOfAny('{', '}');
            if (braceOffset < 0)
            {
                break;
            }

            sourceIndex += braceOffset;
            var braceChar = source[sourceIndex];

            if (sourceIndex + 1 < source.Length && source[sourceIndex + 1] == braceChar)
            {
                sourceIndex += 2;
                continue;
            }

            if (braceChar == '}')
            {
                var start = sourceIndex + offset;
                reportDiagnostic(diagnostics.UnescapedClosingBrace(path, line, start, start + 1));
                anyErrors = true;
                sourceIndex++;
                continue;
            }

            var slice = source.Slice(sourceIndex);
            var afterOpen = slice.Slice(1);
            var nextBraceOffset = afterOpen.IndexOfAny('{', '}');

            if (nextBraceOffset < 0)
            {
                var start = sourceIndex + offset;
                var end = source.Length + offset;
                reportDiagnostic(diagnostics.UnclosedHole(path, line, start, end));
                anyErrors = true;
                break;
            }

            if (afterOpen[nextBraceOffset] == '{')
            {
                var start = sourceIndex + offset;
                var end = start + nextBraceOffset + 1;
                reportDiagnostic(diagnostics.UnclosedHole(path, line, start, end));
                anyErrors = true;
                sourceIndex += nextBraceOffset + 1;
                continue;
            }

            var closeIndex = nextBraceOffset + 1;
            var step = closeIndex + 1;

            if (closeIndex == 1)
            {
                // Empty hole "{}"
                var start = sourceIndex + offset;
                var end = start + step;
                reportDiagnostic(diagnostics.EmptyHole(path, line, start, end));
                anyErrors = true;
                sourceIndex += step;
                continue;
            }

            // Slice over the innards of the hole (excluding the enclosing brackets)
            var holeContents = slice.Slice(1, closeIndex - 1);

            var separatorIndex = holeContents.IndexOf(':');

            if (separatorIndex == 0)
            {
                // No name before the separator "{:"
                var start = sourceIndex + offset;
                var end = start + step;
                reportDiagnostic(diagnostics.NoNameInHole(path, line, start, end));
                anyErrors = true;
                sourceIndex += step;
                continue;
            }

            var type = separatorIndex < 0 ? null : holeContents.Slice(separatorIndex + 1).Trim().ToString();

            if (type is "")
            {
                // No type after the separator "{name:}"
                var start = sourceIndex + offset;
                var end = start + step;
                reportDiagnostic(diagnostics.NoTypeInHole(path, line, start, end));
                anyErrors = true;
                sourceIndex += step;
                continue;
            }

            var rawName = (separatorIndex < 0 ? holeContents : holeContents.Slice(0, separatorIndex)).ToString();
            if (!TryGetNormalizedHoleName(rawName, out var name))
            {
                var start = sourceIndex + offset;
                var end = start + step;
                reportDiagnostic(diagnostics.InvalidHoleName(path, line, start, end, rawName));
                anyErrors = true;
                sourceIndex += step;
                continue;
            }

            if (type is not null && !IsTypeName(type))
            {
                var start = sourceIndex + offset;
                var end = start + step;
                reportDiagnostic(diagnostics.InvalidHoleType(path, line, start, end, type));
                anyErrors = true;
                sourceIndex += step;
                continue;
            }

            if (anyErrors)
            {
                // If we've emitted an error, do not emit information about the line
                // which contained error-producing holes so we don't generate code.
                //
                // We do, however, want to continue, so we can report all errors for
                // a given line.
                sourceIndex += step;
                continue;
            }

            if (holesList.Any(h => h.Name == name && !string.Equals(h.Type, type, StringComparison.OrdinalIgnoreCase)))
            {
                var start = sourceIndex + offset;
                var end = start + step;
                reportDiagnostic(diagnostics.ConflictingTypeConstraint(path, line, start, end, name));
                anyErrors = true;
                sourceIndex += step;
                continue;
            }

            holesList.Add(new Hole
            {
                Name = name,
                TokenName = rawName,
                Type = type
            });

            sourceIndex += step;
        }

        if (anyErrors)
        {
            holes = new ReadOnlyCollection<Hole>([]);
            return false;
        }

        holes = new ReadOnlyCollection<Hole>(holesList);
        return true;
    }

    private static bool IsValidResourceKey(string key)
    {
        return !string.IsNullOrEmpty(key)
            && key[0] != '@'
            && key is not ("Default" or "ResourceManager" or "LookupCulture" or "PresentationCulture" or "SetLookupCulture"
                or "GetString" or "GetStream" or "GetFormattedString" or "s_stringsResourceManager")
            && SyntaxFacts.IsValidIdentifier(key)
            && !SyntaxFacts.IsReservedKeyword(SyntaxFacts.GetKeywordKind(key));
    }

    private static bool IsTypeName(string text)
    {
        var type = SyntaxFactory.ParseTypeName(text, consumeFullText: true);

        // The type goes into a parameter list, where a comment after it could hide the rest of the line.
        return !type.ContainsDiagnostics && type.Span == type.FullSpan;
    }

    private static bool TryGetNormalizedHoleName(string rawName, out string name)
    {
        if (string.IsNullOrEmpty(rawName))
        {
            name = string.Empty;
            return false;
        }

        if (int.TryParse(rawName, NumberStyles.None, CultureInfo.InvariantCulture, out var index))
        {
            name = $"arg{index}";
            return true;
        }

        var identifier = rawName[0] == '@' ? rawName.Substring(1) : rawName;

        if (string.IsNullOrEmpty(identifier) || !SyntaxFacts.IsValidIdentifier(identifier))
        {
            name = string.Empty;
            return false;
        }

        identifier = char.IsUpper(identifier[0])
            ? $"{char.ToLower(identifier[0], CultureInfo.InvariantCulture)}{identifier.Substring(1)}"
            : identifier;

        name = SyntaxFacts.IsReservedKeyword(SyntaxFacts.GetKeywordKind(identifier))
            ? $"@{identifier}"
            : identifier;

        return true;
    }

}
