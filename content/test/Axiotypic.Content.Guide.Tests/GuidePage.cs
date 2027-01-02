// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Guides;

/// <summary>Reads the code blocks of a page, such as <c>content/Guide.md</c>, and looks for them in the source of the tests.</summary>
internal static class GuidePage
{
    /// <summary>A block of code or of output.</summary>
    /// <param name="Fence">The word after the opening fence.</param>
    /// <param name="Line">The number of the line with the opening fence, counted from 1.</param>
    /// <param name="Lines">The lines between the fences.</param>
    internal sealed record Block(string Fence, int Line, string[] Lines)
    {
        public string Text => string.Concat(Lines.Select(line => line + "\n"));

        public bool Has(string text) => Lines.Any(line => line.Contains(text, StringComparison.Ordinal));
    }

    /// <summary>All the blocks of <c>Guide.md</c>, in order. The tests of Values link this file and have no such page.</summary>
    public static IReadOnlyList<Block> Blocks => field ??= Read("Guide.md");

    /// <summary>Whether a source file holds an example word for word. Its imports can be anywhere in the file.</summary>
    /// <param name="source">The lines of the file, which can have more indentation than the example.</param>
    /// <param name="example">The lines of the example.</param>
    public static bool Holds(string[] source, string[] example)
    {
        var imports = example.Where(IsImport).ToArray();
        string[] code = [.. example.Where(line => !IsImport(line)).SkipWhile(string.IsNullOrEmpty)];
        return imports.All(source.Contains)
            && (code.Length is 0 || Enumerable.Range(0, source.Length).Any(start => IsAt(source, start, code)));
    }

    public static string[] ReadLines(string file) => File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, file));

    private static bool IsImport(string line) =>
        line.StartsWith("open ", StringComparison.Ordinal)
        || (line.StartsWith("using ", StringComparison.Ordinal) && !line.Contains('=', StringComparison.Ordinal));

    private static bool IsAt(string[] source, int start, string[] code)
    {
        if (start + code.Length > source.Length || !source[start].EndsWith(code[0], StringComparison.Ordinal))
        {
            return false;
        }

        var indent = source[start][..^code[0].Length];
        return string.IsNullOrWhiteSpace(indent)
            && code.Index().All(line => source[start + line.Index] == (line.Item.Length is 0 ? "" : indent + line.Item));
    }

    /// <summary>Reads all the blocks of a page, in order.</summary>
    public static List<Block> Read(string page)
    {
        var lines = ReadLines(page);
        List<Block> blocks = [];
        for (var index = 0; index < lines.Length; index++)
        {
            if (lines[index].TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                var end = Array.IndexOf(lines, "```", index + 1);
                Assert.True(end > index, $"The block at line {index + 1} of {page} has no end.");
                blocks.Add(new(lines[index].Trim()[3..], index + 1, lines[(index + 1)..end]));
                index = end;
            }
        }

        return blocks;
    }
}
