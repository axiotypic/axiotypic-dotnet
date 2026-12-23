// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;

namespace Axiotypic.Engineering;

/// <summary>A language that the examples are written in, and the contracts project that compiles them.</summary>
internal sealed partial record ExampleLanguage(string Fence, string Project, string Extension, Regex Import)
{
    public static ExampleLanguage CSharp { get; } = new("csharp", "CSharp", "cs", UsingLine);

    public static ExampleLanguage FSharp { get; } = new("fsharp", "FSharp", "fs", OpenLine);

    public static IReadOnlyList<ExampleLanguage> All { get; } = [CSharp, FSharp];

    [GeneratedRegex(@"^using [\w.]+;$")]
    private static partial Regex UsingLine { get; }

    [GeneratedRegex(@"^open [\w.]+$")]
    private static partial Regex OpenLine { get; }
}

/// <summary>A fenced block of code.</summary>
/// <param name="Fence">The word after the opening fence.</param>
/// <param name="Line">The number of the first line of code, counted from 1.</param>
/// <param name="Code">The lines between the fences.</param>
internal sealed record CodeBlock(string Fence, int Line, string[] Code);

/// <summary>A source file that holds one example.</summary>
internal sealed record ExampleFile(string FileName, string Text);

/// <summary>Reads the examples on a design page and writes each one as a source file for the compiler.</summary>
/// <param name="path">The path that compiler errors name, with forward slashes.</param>
/// <param name="lines">The lines of the page.</param>
internal sealed partial class DesignPage(string path, string[] lines)
{
    private const string InputPathHeader = "| Source | C# sketch | F# sketch |";

    private readonly string _name = Path.GetFileName(path);

    /// <summary>Finds an opening or closing fence. It can also be indented, quoted or in a list.</summary>
    [GeneratedRegex(@"^[^\p{L}`~]*(```|~~~)")]
    private static partial Regex AnyFence { get; }

    [GeneratedRegex(@"^```(csharp|fsharp|text)$")]
    private static partial Regex OpeningFence { get; }

    [GeneratedRegex(@"(?<!\\)\|")]
    private static partial Regex CellBorder { get; }

    [GeneratedRegex("`([^`]+)`")]
    private static partial Regex InlineCode { get; }

    public static DesignPage Read(string path)
    {
        return new(path, File.ReadAllLines(path));
    }

    /// <summary>
    /// Reads every fenced block. It accepts one way to write a fence and stops at any other, because a block that it
    /// did not recognize would drop out of the check unnoticed.
    /// </summary>
    /// <exception cref="InvalidDataException">A fence has another form, or a block has no closing fence.</exception>
    public List<CodeBlock> ReadCodeBlocks()
    {
        List<CodeBlock> blocks = [];
        var fence = "";
        var open = -1;
        for (var i = 0; i < lines.Length; i++)
        {
            if (!AnyFence.IsMatch(lines[i]))
            {
                continue;
            }

            if (open < 0)
            {
                var match = OpeningFence.Match(lines[i]);
                if (!match.Success)
                {
                    throw new InvalidDataException(
                        $"{_name}, line {i + 1}: open a code block with ```csharp, ```fsharp or ```text " +
                        "and nothing else on the line.");
                }

                fence = match.Groups[1].Value;
                open = i;
            }
            else if (lines[i] == "```")
            {
                blocks.Add(new(fence, open + 2, lines[(open + 1)..i]));
                open = -1;
            }
            else
            {
                throw new InvalidDataException(
                    $"{_name}, line {open + 1}: the code block has no closing fence before line {i + 1}.");
            }
        }

        return open < 0
            ? blocks
            : throw new InvalidDataException($"{_name}, line {open + 1}: the code block has no closing fence.");
    }

    /// <summary>Writes each block in one language. A later example gets the imports of the earlier ones.</summary>
    /// <exception cref="InvalidDataException">The page has no example in the language.</exception>
    public List<ExampleFile> WriteExamples(ExampleLanguage language)
    {
        var title = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Path.GetFileNameWithoutExtension(_name));
        var prefix = title.Replace("-", "", StringComparison.Ordinal);
        List<ExampleFile> examples = [];
        List<string> imports = [];
        foreach (var block in ReadCodeBlocks().Where(block => block.Fence == language.Fence))
        {
            examples.Add(Write(language, $"{prefix}Line{block.Line - 1}", block.Line, imports, block.Code));
            imports = [.. imports.Union(block.Code.Where(line => language.Import.IsMatch(line)))];
        }

        // A page with no examples means that this code no longer understands the page.
        return examples.Count > 0
            ? examples
            : throw new InvalidDataException($"{_name} has no {language.Fence} examples.");
    }

    /// <summary>Writes the table of typed input paths, which holds one C# and one F# call in each row.</summary>
    /// <exception cref="InvalidDataException">The page has no table, or a row lacks a call.</exception>
    public ExampleFile WriteInputPaths(ExampleLanguage language, out int count)
    {
        var header = Array.IndexOf(lines, InputPathHeader);
        if (header < 0)
        {
            throw new InvalidDataException($"{_name} has no table of typed input paths.");
        }

        var isCSharp = language == ExampleLanguage.CSharp;
        List<string> code = isCSharp
            ? []
            : ["let run () =", "    let view = System.Numerics.Tensors.ReadOnlyTensorSpan<float>(values)"];
        count = 0;
        // A blank line ends the table.
        for (var row = header + 2; row < lines.Length && !string.IsNullOrWhiteSpace(lines[row]); row++)
        {
            var cells = CellBorder.Split(lines[row]);
            var column = isCSharp ? 2 : 3;
            var cell = column < cells.Length ? InlineCode.Match(cells[column]) : Match.Empty;
            if (!cell.Success)
            {
                throw new InvalidDataException($"{_name}, line {row + 1}: a cell has no code.");
            }

            var call = cell.Groups[1].Value.Replace(@"\|", "|", StringComparison.Ordinal);
            code.AddRange(isCSharp
                ? [$"#line {row + 1} \"{path}\"", $"_ = {call};"]
                : [$"# {row + 1} \"{path}\"", $"    {call} |> ignore"]);
            count++;
        }

        var imports = ReadCodeBlocks()
            .Where(block => block.Fence == language.Fence)
            .SelectMany(block => block.Code)
            .Where(line => language.Import.IsMatch(line))
            .Distinct();
        return Write(language, "InputPaths", 1, imports, [.. code]);
    }

    private ExampleFile Write(
        ExampleLanguage language, string name, int line, IEnumerable<string> imports, string[] code)
    {
        var earlier = string.Join('\n', imports.Except(code));
        string text;
        if (language == ExampleLanguage.CSharp)
        {
            // Imports go outside the class that holds the statements. F# accepts them where they are.
            var head = code.TakeWhile(text => text.Length == 0 || language.Import.IsMatch(text)).Count();
            text = $$"""
                // <auto-generated/>
                #nullable enable
                {{earlier}}
                #line {{line}} "{{path}}"
                {{string.Join('\n', code[..head])}}
                #line default
                internal sealed class {{name}} : Examples.Context
                {
                    private static void Run()
                    {
                #line {{line + head}} "{{path}}"
                {{string.Join('\n', code[head..])}}
                #line default
                    }
                }

                """;
        }
        else
        {
            text = $"""
                module {name}

                open Context
                {earlier}

                # {line} "{path}"
                {string.Join('\n', code)}

                """;
        }

        return new($"{name}.{language.Extension}", text);
    }
}
