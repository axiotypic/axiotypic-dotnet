// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace Axiotypic.Content;

/// <summary>Reads the part of TeX that an equation can have. It never leaves out what it does not know.</summary>
internal sealed class EquationParser
{
    // Each level uses the stack here and in each writer, and a full stack would end the process.
    private const int MostLevels = 32;

    private readonly string _tex;
    private int _position;
    private int _level;

    private EquationParser(string tex) => _tex = tex;

    /// <summary>Reads an equation.</summary>
    /// <param name="tex">The TeX.</param>
    /// <exception cref="ArgumentException">The TeX has something that an equation cannot have. The message says what and where.</exception>
    public static EquationRow Parse(string tex) => new EquationParser(tex).ReadRow(end: null, start: 0);

    /// <summary>Reads parts up to the bracket that ends them, or to the end of the equation.</summary>
    private EquationRow ReadRow(char? end, int start)
    {
        if (++_level > MostLevels)
        {
            throw Invalid($"The '{_tex[start]}' at {Place(start)} is more than {MostLevels} levels deep.");
        }

        var parts = new List<EquationPart>();
        while (true)
        {
            SkipSpaces();
            if (_position == _tex.Length)
            {
                if (end is null)
                {
                    break;
                }

                throw Invalid($"The '{_tex[start]}' at {Place(start)} has no end.");
            }

            if (_tex[_position] == end)
            {
                _position++;
                break;
            }

            if (_tex[_position] is '_' or '^')
            {
                ReadScript(parts);
            }
            else
            {
                parts.Add(ReadPart());
            }
        }

        if (parts.Count is 0)
        {
            throw Invalid(end is null ? "The equation is empty." : $"Nothing is between the '{_tex[start]}' at {Place(start)} and its end.");
        }

        _level--;
        FindRoles(parts);
        return new([.. parts]);
    }

    private EquationPart ReadPart()
    {
        var character = _tex[_position];
        if (char.IsAsciiDigit(character) || (character is '.' && IsDigit(_position + 1)))
        {
            return ReadNumber();
        }

        if (character is '\\')
        {
            return ReadCommand();
        }

        if (character is '{')
        {
            // Braces around one value change nothing. Around a sign they take away the space beside it.
            var group = ReadRow('}', _position++);
            return group.Parts is [{ Kind: SymbolKind.Word or SymbolKind.Letter or SymbolKind.Upright or SymbolKind.Number } only] ? only : group;
        }

        if (character is '}')
        {
            throw Invalid($"The '}}' at {Place(_position)} has no start.");
        }

        var symbol = char.IsAsciiLetter(character)
            ? new EquationSymbol(character.ToString(), character.ToString(), character.ToString(), SymbolKind.Letter)
            : EquationSymbols.Sign(character) ?? throw UnknownCharacter(_position);
        _position++;
        return symbol;
    }

    /// <summary>Reads a number. As in TeX, <c>{,}</c> is a decimal comma.</summary>
    private EquationSymbol ReadNumber()
    {
        var start = _position;
        SkipDigits();
        var separator = _tex.AsSpan(_position) is ['.', ..] ? 1 : _tex.AsSpan(_position).StartsWith("{,}") ? 3 : 0;
        if (separator > 0 && IsDigit(_position + separator))
        {
            _position += separator;
            SkipDigits();
        }

        var tex = _tex[start.._position];
        var number = tex.Replace("{,}", ",", StringComparison.Ordinal);
        return new(tex, number, number, SymbolKind.Number);
    }

    private EquationPart ReadCommand()
    {
        var start = _position++;
        if (_position == _tex.Length)
        {
            throw Invalid($@"The '\' at {Place(start)} has no command after it.");
        }

        while (_position < _tex.Length && char.IsAsciiLetter(_tex[_position]))
        {
            _position++;
        }

        // A command that is not a word is one character, such as \{.
        var length = Math.Max(_position - start - 1, CharacterLength(start + 1));
        _position = start + 1 + length;
        var name = _tex.Substring(start + 1, length);
        return name switch
        {
            "frac" => new EquationFraction(ReadArgument(name, start), ReadArgument(name, start)),
            "sqrt" => ReadRoot(start),
            "text" => ReadText(OpenArgument(name, start)),
            "operatorname" => ReadFunction(OpenArgument(name, start)),
            _ => EquationSymbols.Command(name) ?? throw UnknownCommand(name, start),
        };
    }

    private EquationRow ReadArgument(string command, int start) => ReadRow('}', OpenArgument(command, start));

    /// <summary>Goes past the brace that starts an argument, and gives its place.</summary>
    private int OpenArgument(string command, int start)
    {
        SkipSpaces();
        return _position < _tex.Length && _tex[_position] is '{' ? _position++
            : throw Invalid($@"The command \{command} at {Place(start)} needs braces around what it applies to.");
    }

    private EquationRoot ReadRoot(int start)
    {
        SkipSpaces();
        var degree = _position < _tex.Length && _tex[_position] is '[' ? ReadRow(']', _position++) : null;
        return new(ReadArgument("sqrt", start), degree);
    }

    private EquationSymbol ReadFunction(int brace)
    {
        var start = _position;
        while (_position < _tex.Length && char.IsAsciiLetterOrDigit(_tex[_position]))
        {
            _position++;
        }

        return _position == _tex.Length ? throw Invalid($"The '{{' at {Place(brace)} has no end.")
            : _tex[_position] is not '}' ? throw UnknownCharacter(_position)
            : _position == start ? throw Invalid($"Nothing is between the '{{' at {Place(brace)} and its end.")
            : EquationSymbols.Function(_tex[start.._position++]);
    }

    /// <summary>Reads text, in which TeX gives a few characters a meaning. A line break there is a space.</summary>
    private EquationText ReadText(int brace)
    {
        var text = new StringBuilder();
        while (_position < _tex.Length)
        {
            var character = _tex[_position];
            switch (character)
            {
                case '}':
                    _position++;
                    return new(text.ToString());
                case '\\':
                    _ = text.Append(ReadTextCommand());
                    break;
                case '{' or '$' or '%' or '&' or '#' or '_':
                    throw Invalid($@"The character '{character}' at {Place(_position)} needs a backslash before it, because it is in \text.");
                case '^' or '~':
                    throw UnknownCharacter(_position);
                default:
                    _ = text.Append(character is '\t' or '\r' or '\n' ? ' ' : character);
                    _position++;
                    break;
            }
        }

        throw Invalid($"The '{{' at {Place(brace)} has no end.");
    }

    private char ReadTextCommand()
    {
        var start = _position++;
        if (_position < _tex.Length && _tex[_position] is '{' or '}' or '$' or '%' or '&' or '#' or '_')
        {
            return _tex[_position++];
        }

        while (_position < _tex.Length && char.IsAsciiLetter(_tex[_position]))
        {
            _position++;
        }

        if (_position == start + 1)
        {
            throw _position == _tex.Length ? Invalid($@"The '\' at {Place(start)} has no command after it.")
                : UnknownCommand(_tex.Substring(_position, CharacterLength(_position)), start);
        }

        var name = _tex[(start + 1).._position];
        var character = name switch
        {
            "textbackslash" => '\\',
            "textasciitilde" => '~',
            "textasciicircum" => '^',
            _ => throw UnknownCommand(name, start),
        };

        // TeX takes the spaces after a word as its end. Empty braces keep them.
        if (_tex.AsSpan(_position).StartsWith("{}"))
        {
            _position += 2;
        }
        else
        {
            SkipSpaces();
        }

        return character;
    }

    /// <summary>Adds a subscript or a superscript to the part before it.</summary>
    private void ReadScript(List<EquationPart> parts)
    {
        var start = _position++;
        var isLower = _tex[start] is '_';
        if (parts.Count is 0)
        {
            throw Invalid($"Nothing comes before the '{_tex[start]}' at {Place(start)}.");
        }

        // TeX shows {a + b}^2 as a + b^2, so a reader would take it for something else.
        if (parts[^1] is EquationRow { Parts.Length: > 1 })
        {
            throw Invalid($"The '{_tex[start]}' at {Place(start)} applies to more than one symbol. Put parentheses around them, because braces do not show.");
        }

        var scripts = parts[^1] as EquationScripts ?? new EquationScripts(parts[^1], null, null);
        if ((isLower ? scripts.Lower : scripts.Upper) is not null)
        {
            throw Invalid($"The '{_tex[start]}' at {Place(start)} is the second one for the same symbol.");
        }

        SkipSpaces();
        var script = ReadScriptArgument(start);
        parts[^1] = isLower ? scripts with { Lower = script } : scripts with { Upper = script };
    }

    private EquationRow ReadScriptArgument(int start)
    {
        if (_position == _tex.Length || _tex[_position] is '}' or '_' or '^')
        {
            throw Invalid($"Nothing comes after the '{_tex[start]}' at {Place(start)}.");
        }

        if (_tex[_position] is '{')
        {
            return ReadRow('}', _position++);
        }

        // TeX reads x^10 as x^1 followed by 0, which nobody means.
        List<EquationPart> script = [ReadPart()];
        if (script[0] is not (EquationText or EquationSymbol { Kind: not SymbolKind.Number } or EquationSymbol { Tex.Length: 1 }))
        {
            throw Invalid($"The '{_tex[start]}' at {Place(start)} needs braces around what it applies to.");
        }

        FindRoles(script);
        return new([.. script]);
    }

    /// <summary>
    /// Finds each plus or minus that belongs to the value after it, and each bar that opens. TeX looks at the neighbors of a sign
    /// in the same way. See rules 5 and 6 of appendix G of The TeXbook.
    /// </summary>
    private static void FindRoles(List<EquationPart> parts)
    {
        for (var index = 0; index < parts.Count; index++)
        {
            if (parts[index] is not EquationSymbol symbol)
            {
                continue;
            }

            var startsValue = index is 0 || parts[index - 1].Kind is SymbolKind.Additive or SymbolKind.Multiplicative or SymbolKind.Sign
                or SymbolKind.Relation or SymbolKind.Open or SymbolKind.Comma or SymbolKind.Function or SymbolKind.Limit or SymbolKind.Sum;
            var endsValue = index == parts.Count - 1 || parts[index + 1].Kind is SymbolKind.Relation or SymbolKind.Close or SymbolKind.Comma or SymbolKind.End;
            parts[index] = symbol.Kind switch
            {
                SymbolKind.Additive when startsValue || endsValue => symbol with { Role = SymbolKind.Sign },
                SymbolKind.Multiplicative when startsValue || endsValue => symbol with { Role = SymbolKind.Mark },
                SymbolKind.Mark when symbol.Plain is "|" && startsValue => symbol with { Role = SymbolKind.Open },
                _ => symbol,
            };
        }
    }

    private void SkipSpaces()
    {
        while (_position < _tex.Length && _tex[_position] is ' ' or '\t' or '\r' or '\n')
        {
            _position++;
        }
    }

    private void SkipDigits()
    {
        while (IsDigit(_position))
        {
            _position++;
        }
    }

    private bool IsDigit(int position) => position < _tex.Length && char.IsAsciiDigit(_tex[position]);

    private int CharacterLength(int position) => char.IsSurrogatePair(_tex, position) ? 2 : 1;

    // A reader counts from 1.
    private static string Place(int position) => string.Create(CultureInfo.InvariantCulture, $"position {position + 1}");

    private static ArgumentException UnknownCommand(string name, int position) =>
        Invalid($@"An equation cannot have the command \{DisplayText.Escape(name)} at {Place(position)}.");

    private ArgumentException UnknownCharacter(int position) =>
        Invalid($"An equation cannot have the character '{DisplayText.Escape(_tex.Substring(position, CharacterLength(position)))}' at {Place(position)}.");

    // Each caller of the library gives the TeX in a parameter with this name.
    private static ArgumentException Invalid(string message, string parameterName = "tex") => new(message, parameterName);
}
