// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text;
using Microsoft.CodeAnalysis.Text;

namespace Axiotypic.Values.Generators;

// Adapted from https://github.com/dotnet/runtime/blob/main/src/libraries/System.Text.Json/gen/Helpers/SourceWriter.cs
// Copyright (c) .NET Foundation and Contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.
// The original file's notice:
// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

internal sealed class SourceWriter
{
    private readonly StringBuilder _sb = new();
    private int _indentation;

    public SourceWriter()
    {
        IndentationChar = ' ';
        CharsPerIndentation = 4;
    }

    public SourceWriter(char indentationChar, int charsPerIndentation)
    {
        if (!char.IsWhiteSpace(indentationChar))
        {
            throw new ArgumentOutOfRangeException(nameof(indentationChar));
        }

        if (charsPerIndentation < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(charsPerIndentation));
        }

        IndentationChar = indentationChar;
        CharsPerIndentation = charsPerIndentation;
    }

    public char IndentationChar { get; }

    public int CharsPerIndentation { get; }

    public int Length => _sb.Length;

    public int Indentation
    {
        get => _indentation;
        set
        {
            if (value < 0)
            {
                Throw();

                static void Throw()
                {
                    throw new ArgumentOutOfRangeException(nameof(value));
                }
            }

            _indentation = value;
        }
    }

    public void WriteLine(char value)
    {
        AddIndentation();
        _ = _sb.Append(value);
        _ = _sb.AppendLine();
    }

    public void WriteLine(string text)
    {
        if (_indentation == 0)
        {
            _ = _sb.AppendLine(text);
            return;
        }

        bool isFinalLine;
        var remainingText = text.AsSpan();

        do
        {
            var nextLine = GetNextLine(ref remainingText, out isFinalLine);

            AddIndentation();
            AppendSpan(_sb, nextLine);
            _ = _sb.AppendLine();
        } while (!isFinalLine);
    }

    /// <summary>
    /// Writes a line of text to the output buffer followed by a second newline character.
    /// </summary>
    public void WriteBlock(string text)
    {
        WriteLine(text);
        _ = _sb.AppendLine();
    }

    public void WriteLine()
    {
        _ = _sb.AppendLine();
    }

    public SourceText ToSourceText()
    {
        Debug.Assert(_indentation == 0 && _sb.Length > 0);
        return SourceText.From(_sb.ToString(), Encoding.UTF8);
    }

    private void AddIndentation()
    {
        _ = _sb.Append(IndentationChar, CharsPerIndentation * _indentation);
    }

    private static ReadOnlySpan<char> GetNextLine(ref ReadOnlySpan<char> remainingText, out bool isFinalLine)
    {
        if (remainingText.IsEmpty)
        {
            isFinalLine = true;
            return default;
        }

        ReadOnlySpan<char> next;
        ReadOnlySpan<char> rest;

        var lineLength = remainingText.IndexOf('\n');

        if (lineLength == -1)
        {
            lineLength = remainingText.Length;
            isFinalLine = true;
            rest = default;
        }
        else
        {
            rest = remainingText.Slice(lineLength + 1);
            isFinalLine = false;
        }

        if ((uint)lineLength > 0 && remainingText[lineLength - 1] == '\r')
        {
            lineLength--;
        }

        next = remainingText.Slice(0, lineLength);
        remainingText = rest;
        return next;
    }

    // netstandard2.0's StringBuilder has no span overload. Copying the span runs only at generation time
    // and keeps the generator free of unsafe code.
    private static void AppendSpan(StringBuilder builder, ReadOnlySpan<char> span)
        => _ = builder.Append(span.ToString());
}
