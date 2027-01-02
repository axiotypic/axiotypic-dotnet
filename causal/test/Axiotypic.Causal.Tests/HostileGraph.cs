// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.

namespace Axiotypic.Causal;

/// <summary>A random graph with names that try to act as part of a diagram or of the document around it.</summary>
internal sealed class HostileGraph
{
    private static readonly string[] s_pieces =
    [
        " ", "  ", "\t", "\n", "\r\n", "\r", "\u001B[31m", "\u202E", "\u2028", "\0", "\uD800", "a", "age", "snake_case", "follow-up", "é", "e\u0301", "東", "👨‍👩‍👧",
        "```", "`", "~~~", "\"", "\"]", "\"`**b**`\"", "'", "<", ">", "<br>", "<b>", "</pre>", "<script>alert(1)</script>", "<!--", "&", "&lt;", "&#35;",
        "#", "#35;", "#quot;", ";", "ﬂ°°35¶ß", "ﬂ°lt¶ß", "%%", "%%{init: {'theme': 'dark'}}%%", "---", "-->", " -> ", " <- ", "---\ntitle: x\n---", "end", "subgraph x",
        "style v0 fill:#f00;", "classDef latent fill:#f00;", ":::latent", "click v0 \"https://a.example\"", "v0 --> v1", "\n    v1 --> v0\n", "[", "]", "(", ")", "{", "}",
        "{{< env HOME >}}", "@{ shape: circle }", "$$x^2$$", "fa:fa-car", "1. ", "- ", "+ ", "* ", "> ", "**b**", "_i_", "\\", "\\n", "|", "https://a.example", "@user", "(latent)",
    ];

    private HostileGraph(Dag graph, List<(int From, int To)> arrows) => (Graph, Arrows) = (graph, arrows);

    public Dag Graph { get; }

    /// <summary>The positions of the ends of each arrow, as they were declared.</summary>
    public List<(int From, int To)> Arrows { get; }

    public static HostileGraph Next(Random random)
    {
        var builder = new DagBuilder();
        HashSet<string> names = new(StringComparer.Ordinal);
        List<DagVariable> variables = [];
        var count = random.Next(1, 9);
        while (variables.Count < count)
        {
            var name = NextName(random);
            if (!string.IsNullOrWhiteSpace(name) && names.Add(name))
            {
                variables.Add(random.Next(3) == 0 ? builder.AddLatentVariable(name) : builder.AddObservedVariable(name));
            }
        }

        // Arrows follow a random order of the variables, so they cannot form a cycle.
        int[] order = [.. Enumerable.Range(0, count)];
        random.Shuffle(order);
        var density = random.NextDouble();
        List<(int, int)> arrows = [];
        for (var from = 0; from < count; from++)
        {
            for (var to = from + 1; to < count; to++)
            {
                if (random.NextDouble() < density)
                {
                    arrows.Add((order[from], order[to]));
                    builder.AddArrow(variables[order[from]], variables[order[to]]);
                }
            }
        }

        return new(builder.Build(), arrows);
    }

    private static string NextName(Random random)
    {
        var name = new StringBuilder();
        for (var pieces = random.Next(1, 6); pieces > 0; pieces--)
        {
            _ = random.Next(4) switch
            {
                0 => name.Append((char)random.Next(' ', 0x7F)),
                1 => name.Append((char)random.Next(0x10000)),
                _ => name.Append(s_pieces[random.Next(s_pieces.Length)]),
            };
        }

        return name.ToString();
    }
}
