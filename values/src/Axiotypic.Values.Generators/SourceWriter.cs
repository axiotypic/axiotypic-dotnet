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

        // Append directly from the source string to avoid allocating a substring for each line.
        var start = 0;
        while (true)
        {
            var newline = text.IndexOf('\n', start);
            var end = newline < 0 ? text.Length : newline;
            if (end > start && text[end - 1] == '\r')
            {
                end--;
            }

            AddIndentation();
            _ = _sb.Append(text, start, end - start).AppendLine();
            if (newline < 0)
            {
                return;
            }

            start = newline + 1;
        }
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

    public void OpenContainingTypes(string namespaceName, ParentClass? parent)
    {
        if (!string.IsNullOrEmpty(namespaceName))
        {
            WriteBlock($"namespace {namespaceName};");
        }

        for (; parent is not null; parent = parent.Child)
        {
            WriteLine($"partial {parent.Keyword} {parent.Name}");
            WriteLine("{");
            Indentation++;
        }
    }

    public void CloseContainingTypes()
    {
        while (Indentation > 0)
        {
            Indentation--;
            WriteBlock("}");
        }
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
}
