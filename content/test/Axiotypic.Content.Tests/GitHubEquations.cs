// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Axiotypic.Content.Tests;

/// <summary>
/// Finds the equations in a line as GitHub does. It reads the Markdown first, so a backslash before a sign is gone when it looks for
/// dollar signs. Then it looks in each piece of text that has no tag inside.
/// </summary>
/// <remarks>
/// GitHub does not say how it finds them. These rules give what its REST API gave in December 2026 for each case in
/// <see cref="EquationWriterTests.TheReaderFindsWhatGitHubFinds"/>.
/// </remarks>
internal static partial class GitHubEquations
{
    private static readonly MarkdownPipeline s_pipeline = new MarkdownPipelineBuilder().Build();

    /// <summary>The TeX of each equation that GitHub draws.</summary>
    public static IReadOnlyList<string> In(string markdown)
    {
        var pieces = new List<StringBuilder> { new() };
        foreach (var block in Markdown.Parse(markdown, s_pipeline).Descendants<LeafBlock>())
        {
            Read(block.Inline ?? []);
            pieces.Add(new());
        }

        return [.. pieces.SelectMany(piece => Equation.Matches(piece.ToString())).Select(match => match.Groups["tex"].Value)];

        // GitHub draws no equation in code or in a link.
        void Read(IEnumerable<Inline> parts)
        {
            var isCode = false;
            foreach (var part in parts)
            {
                switch (part)
                {
                    case HtmlInline { Tag: "<code>" or "</code>" } tag:
                        isCode = tag.Tag is "<code>";
                        pieces.Add(new());
                        break;
                    case not null when isCode:
                        break;
                    case LiteralInline literal:
                        _ = pieces[^1].Append(literal.Content.ToString());
                        break;
                    case HtmlEntityInline entity:
                        _ = pieces[^1].Append(entity.Transcoded.ToString());
                        break;
                    case DelimiterInline delimiter:
                        // A bracket that starts no link is text.
                        _ = pieces[^1].Append(delimiter.ToLiteral());
                        Read(delimiter);
                        break;
                    case HtmlInline { Tag: "<!-- -->" }:
                        break;
                    default:
                        pieces.Add(new());
                        if (part is EmphasisInline emphasis)
                        {
                            Read(emphasis);
                            pieces.Add(new());
                        }

                        break;
                }
            }
        }
    }

    [GeneratedRegex(@"(?<=\A|[ \n(])\$(?=[^\s$])(?![^$]*select)(?<tex>[^$]+)(?<=\S)\$(?![A-Za-z0-9_])", RegexOptions.IgnoreCase)]
    private static partial Regex Equation { get; }
}
