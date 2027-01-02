// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.ObjectModel;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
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
            resourceItem = null;
            return false;
        }

        // MSBuild removes one space before the delimiter and skips a line that starts with a space or a tab. Any other
        // whitespace stays in the key, where it is invalid, so a method always has a resource to read.
        var keyLength = delimiterIndex > 0 && span[delimiterIndex - 1] == ' ' ? delimiterIndex - 1 : delimiterIndex;
        var key = span.Slice(0, keyLength).ToString();

        var methodName = SyntaxFacts.IsValidIdentifier(key) ? Identifiers.CSharpName(key) : string.Empty;
        if (!IsValidMethodName(methodName) || methodName == providerName)
        {
            reportDiagnostic(diagnostics.InvalidKey(filePath, line, key));
            resourceItem = null;
            return false;
        }

        var offset = delimiterIndex + 1;
        var value = DecodeValue(span.Slice(offset), out var positions);
        if (!TryParseValue(value, filePath, line, offset, diagnostics, reportDiagnostic, out var holes, positions))
        {
            resourceItem = null;
            return false;
        }

        resourceItem = new ResourceItem(key, methodName, holes);
        return true;
    }

    // MSBuild's GenerateResource.ReadTextResources interprets escapes once, in values only.
    // Map decoded boundaries back to the original line so diagnostics include the entire escape.
    private static ReadOnlySpan<char> DecodeValue(ReadOnlySpan<char> text, out int[]? positions)
    {
        if (text.IndexOf('\\') < 0)
        {
            positions = null;
            return text;
        }

        positions = new int[text.Length + 1];
        var decoded = new char[text.Length];
        var count = 0;
        for (var i = 0; i < text.Length; i++)
        {
            positions[count] = i;
            var c = text[i];
            if (c == '\\' && i + 1 < text.Length)
            {
                var escape = text[++i];
                if (escape == 'u' && text.Length - i > 4
                    && ushort.TryParse(text.Slice(i + 1, 4).ToString(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                {
                    c = (char)code;
                    i += 4;
                }
                else
                {
                    // MSBuild reports malformed escapes when it embeds the file.
                    c = escape switch
                    {
                        'n' => '\n',
                        'r' => '\r',
                        't' => '\t',
                        '\\' or '"' => escape,
                        _ => text[--i],
                    };
                }
            }

            decoded[count++] = c;
        }

        positions[count] = text.Length;
        return decoded.AsSpan(0, count);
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

    private static bool TryParseValue(
        ReadOnlySpan<char> source,
        string path,
        TextLine line,
        int offset,
        Diagnostics diagnostics,
        Action<Diagnostic> reportDiagnostic,
        out ReadOnlyCollection<Hole> holes,
        int[]? positions = null)
    {
        if (reportDiagnostic is null)
        {
            throw new ArgumentNullException(nameof(reportDiagnostic));
        }

        int Position(int index) => offset + (positions?[index] ?? index);

        List<Hole> parsed = [];
        Dictionary<string, Hole>? byName = null;

        Hole? FindParameter(string name)
        {
            // A short scan avoids allocating an index for small messages. Bound the scan for large ones.
            if (parsed.Count <= 4)
            {
                foreach (var parameter in parsed)
                {
                    if (parameter.Name == name)
                    {
                        return parameter;
                    }
                }
                return null;
            }

            byName ??= parsed.ToDictionary(static parameter => parameter.Name, StringComparer.Ordinal);
            return byName.TryGetValue(name, out var match) ? match : null;
        }

        var anyErrors = false;
        var index = 0;
        while (index < source.Length)
        {
            var next = source.Slice(index).IndexOfAny('{', '}');
            if (next < 0)
            {
                break;
            }

            index += next;
            var brace = source[index];
            if (index + 1 < source.Length && source[index + 1] == brace)
            {
                index += 2;
                continue;
            }

            var start = Position(index);
            index++;
            if (brace == '}')
            {
                reportDiagnostic(diagnostics.UnescapedClosingBrace(path, line, start, Position(index)));
                anyErrors = true;
                continue;
            }

            var length = source.Slice(index).IndexOfAny('{', '}');
            if (length < 0 || source[index + length] == '{')
            {
                // Resume at the next opening brace to diagnose the rest of the line.
                index = length < 0 ? source.Length : index + length;
                reportDiagnostic(diagnostics.UnclosedHole(path, line, start, Position(index)));
                anyErrors = true;
                continue;
            }

            var contents = source.Slice(index, length);
            index += length + 1;
            var end = Position(index);
            var separator = contents.IndexOf(':');
            if (contents.IsEmpty)
            {
                reportDiagnostic(diagnostics.EmptyHole(path, line, start, end));
                anyErrors = true;
                continue;
            }

            if (separator == 0)
            {
                reportDiagnostic(diagnostics.NoNameInHole(path, line, start, end));
                anyErrors = true;
                continue;
            }

            var type = separator < 0 ? null : contents.Slice(separator + 1).Trim().ToString();
            if (type is "")
            {
                reportDiagnostic(diagnostics.NoTypeInHole(path, line, start, end));
                anyErrors = true;
                continue;
            }

            var rawName = (separator < 0 ? contents : contents.Slice(0, separator)).ToString();
            if (!TryGetNormalizedHoleName(rawName, out var name))
            {
                reportDiagnostic(diagnostics.InvalidHoleName(path, line, start, end, rawName));
                anyErrors = true;
                continue;
            }

            if (type is not null && !IsTypeName(type))
            {
                reportDiagnostic(diagnostics.InvalidHoleType(path, line, start, end, type));
                anyErrors = true;
                continue;
            }

            var previous = FindParameter(name);
            if (previous is null)
            {
                var hole = new Hole(name, rawName, type);
                byName?.Add(name, hole);
                parsed.Add(hole);
            }
            else if (!string.Equals(previous.Type, type, StringComparison.OrdinalIgnoreCase))
            {
                reportDiagnostic(diagnostics.ConflictingTypeConstraint(path, line, start, end, name));
                anyErrors = true;
            }
            else
            {
                previous.AddAlias(rawName);
            }
        }

        holes = anyErrors ? new ReadOnlyCollection<Hole>([]) : parsed.AsReadOnly();
        return !anyErrors;
    }

    private static bool IsValidMethodName(string name)
    {
        return name.Length != 0 && name[0] != '@'
            && !Identifiers.IsGeneratedMember(name)
            && name is not ("LookupCulture" or "PresentationCulture" or "GetString" or "GetStream" or "GetFormattedString")
            && !SyntaxFacts.IsReservedKeyword(SyntaxFacts.GetKeywordKind(name));
    }

    private static bool IsTypeName(string text)
    {
        if (TypeConstraints.Lookup.ContainsKey(text))
        {
            return true;
        }

        var type = SyntaxFactory.ParseTypeName(text, consumeFullText: true);

        // The formatting handler cannot take pointers or open generic types.
        // Directives can change the type when the host compiles the generated file.
        return !type.ContainsDiagnostics && !type.ContainsDirectives && type.Span == type.FullSpan
            && !type.DescendantNodesAndSelf().Any(static node => node is
                PointerTypeSyntax or FunctionPointerTypeSyntax or OmittedTypeArgumentSyntax
                || node is ArrayRankSpecifierSyntax rank && rank.Sizes.Any(static size => size is not OmittedArraySizeExpressionSyntax))
            && !(type is NullableTypeSyntax nullable && IsCharacterSpan(nullable.ElementType));
    }

    private static bool IsCharacterSpan(TypeSyntax type)
    {
        var span = type as GenericNameSyntax ?? SystemTypeName(type) as GenericNameSyntax;
        if (span is null || span.TypeArgumentList.Arguments.Count != 1)
        {
            return false;
        }

        // Unqualified resource aliases ignore case. C# identifiers can contain escapes.
        if (type is GenericNameSyntax)
        {
            var name = string.Concat(type.DescendantTokens().Select(static token => token.Text));
            if (TypeConstraints.Lookup.TryGetValue(name, out var alias) && alias == GlobalTypes.ReadOnlySpanChar)
            {
                return true;
            }
        }

        var element = span.TypeArgumentList.Arguments[0];
        return span.Identifier.ValueText == "ReadOnlySpan"
            && (element is PredefinedTypeSyntax keyword && keyword.Keyword.IsKind(SyntaxKind.CharKeyword)
                || SystemTypeName(element) is IdentifierNameSyntax { Identifier.ValueText: "Char" });
    }

    private static SimpleNameSyntax? SystemTypeName(TypeSyntax type)
    {
        if (type is not QualifiedNameSyntax name)
        {
            return null;
        }

        var qualifier = name.Left is AliasQualifiedNameSyntax { Alias.Identifier.Text: "global" } alias
            ? alias.Name : name.Left;
        return qualifier is IdentifierNameSyntax { Identifier.ValueText: "System" } ? name.Right : null;
    }

    private static bool TryGetNormalizedHoleName(string rawName, out string name)
    {
        if (string.IsNullOrEmpty(rawName))
        {
            name = string.Empty;
            return false;
        }

        // The numeric parser accepts trailing null characters, which are part of the resource token.
        if (rawName[0] is >= '0' and <= '9' && rawName[rawName.Length - 1] != '\0'
            && int.TryParse(rawName, NumberStyles.None, CultureInfo.InvariantCulture, out var index))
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

        identifier = Identifiers.CSharpName(identifier);
        identifier = char.IsUpper(identifier[0])
            ? $"{char.ToLower(identifier[0], CultureInfo.InvariantCulture)}{identifier.Substring(1)}"
            : identifier;

        name = SyntaxFacts.IsReservedKeyword(SyntaxFacts.GetKeywordKind(identifier))
            ? $"@{identifier}"
            : identifier;

        return true;
    }
}
