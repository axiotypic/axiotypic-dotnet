// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Syntax;

namespace Axiotypic.Causal;

/// <summary>
/// Reads back the diagram in a Markdown document. It refuses every line that is not a variable, an arrow or the style of the
/// latent variables, and every character in a label that Mermaid or Markdown could give a meaning.
/// </summary>
internal static partial class MermaidReader
{
    /// <summary>The label of each variable, whether its outline is dashed, and the positions of the ends of each arrow.</summary>
    public static (List<(string Label, bool IsDashed)> Variables, List<(int From, int To)> Arrows) Read(string markdown)
    {
        var code = Assert.IsType<FencedCodeBlock>(Assert.Single(Markdown.Parse(markdown)));
        Assert.Equal("mermaid", code.Info);
        Assert.Equal(3, code.ClosingFencedCharCount);
        var lines = code.Lines.ToString().Split('\n');
        Assert.Equal("flowchart LR", lines[0]);

        List<(string, bool)> variables = [];
        List<(int, int)> arrows = [];
        var hasStyle = false;
        foreach (var line in lines[1..])
        {
            Assert.False(hasStyle);
            if (VariableLine().Match(line) is { Success: true } variable)
            {
                Assert.Equal(variables.Count, Number(variable.Groups["id"]));
                Assert.Empty(arrows);
                variables.Add((Label(variable.Groups["label"].Value), variable.Groups["class"].Success));
            }
            else if (ArrowLine().Match(line) is { Success: true } arrow)
            {
                arrows.Add((Number(arrow.Groups["from"]), Number(arrow.Groups["to"])));
            }
            else
            {
                Assert.Equal("    classDef latent stroke-dasharray: 5 5", line);
                hasStyle = true;
            }
        }

        Assert.Equal(hasStyle, variables.Exists(variable => variable.Item2));
        return (variables, arrows);
    }

    private static int Number(Group group) => int.Parse(group.Value, CultureInfo.InvariantCulture);

    private static string Label(string text) => Code().Replace(text, match =>
        char.ConvertFromUtf32(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)));

    [GeneratedRegex("""^    v(?<id>[0-9]+)\["(?<label>(?:[A-Za-z0-9 _-]|#[0-9]+;)+)"\](?<class>:::latent)?\z""")]
    private static partial Regex VariableLine();

    [GeneratedRegex(@"^    v(?<from>[0-9]+) --> v(?<to>[0-9]+)\z")]
    private static partial Regex ArrowLine();

    [GeneratedRegex("#([0-9]+);")]
    private static partial Regex Code();
}
