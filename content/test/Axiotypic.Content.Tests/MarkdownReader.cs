// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Markdig;
using Markdig.Extensions.Mathematics;
using Markdig.Extensions.SmartyPants;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Axiotypic.Content.Tests;

/// <summary>Reads Markdown with Markdig, and refuses everything that the writer never makes.</summary>
internal static class MarkdownReader
{
    /// <summary>
    /// Many extensions, so that a character with a meaning in any of them shows up. The typography extension stands for what
    /// Pandoc does with quotation marks and dashes.
    /// </summary>
    private static readonly MarkdownPipeline s_pipeline =
        new MarkdownPipelineBuilder().UseAdvancedExtensions().UseEmojiAndSmiley(enableSmileys: false).UseSmartyPants().Build();

    /// <summary>Gives each column a width from the dashes under its heading, as Pandoc does for a table with a long line.</summary>
    private static readonly MarkdownPipeline s_widths =
        new MarkdownPipelineBuilder().UsePipeTables(new() { InferColumnWidthsFromSeparator = true }).Build();

    /// <summary>The blocks of a document, without the comments that keep two lists apart.</summary>
    public static IReadOnlyList<Markdig.Syntax.Block> Blocks(string markdown) =>
        [.. Markdown.Parse(markdown, s_pipeline).Where(block =>
            block is not (LinkReferenceDefinitionGroup or HtmlBlock { Type: HtmlBlockType.Comment }))];

    /// <summary>The text of a paragraph or a heading, with its styles and links.</summary>
    public static RichText Text(Markdig.Syntax.Block block) => Text(Assert.IsType<LeafBlock>(block, exactMatch: false).Inline);

    /// <summary>The text of a list item, a quote or a cell, which holds one paragraph or nothing.</summary>
    public static RichText OnlyText(ContainerBlock container) =>
        container.Count is 0 ? RichText.Empty : Text(Assert.IsType<Markdig.Syntax.ParagraphBlock>(Assert.Single(container)));

    /// <summary>The cells of a table, the headings first. Each row has as many as the table has columns.</summary>
    public static RichText[][] Cells(Table table) =>
        [.. table.Cast<TableRow>().Select(row => row.Cast<TableCell>().Select(OnlyText).ToArray())];

    /// <summary>What <see cref="Text(Markdig.Syntax.Block)"/> gives for an equation. The two signs around the TeX are for private use.</summary>
    public static TextRun Equation(string tex, Uri? target = null) => new($"\uE000{tex}\uE001", RunStyle.Plain, target);

    /// <summary>The share of the page that each column of the only table gets, in percent.</summary>
    public static float[] Shares(string markdown) =>
        [.. Assert.Single(Markdown.Parse(markdown, s_widths).OfType<Table>()).ColumnDefinitions.Select(column => column.Width)];

    private static RichText Text(ContainerInline? inlines)
    {
        var runs = new List<TextRun>();
        Read(inlines ?? [], RunStyle.Plain, null);
        return RichText.FromRuns([.. runs]);

        void Read(IEnumerable<Inline> parts, RunStyle style, Uri? target)
        {
            var outer = style;
            foreach (var part in parts)
            {
                switch (part)
                {
                    case LiteralInline literal:
                        Add(literal.Content.ToString());
                        break;
                    case HtmlEntityInline entity:
                        Add(entity.Transcoded.ToString());
                        break;
                    case SmartyPant { Type: SmartyPantType.Quote or SmartyPantType.RightQuote, OpeningCharacter: '\'' }:
                        Add("'");
                        break;
                    case MathInline { DelimiterCount: 1 } math:
                        runs.Add(Equation(math.Content.ToString(), target));
                        break;
                    case CodeInline code:
                        runs.Add(new(code.Content, RunStyle.Code, target));
                        break;
                    case EmphasisInline { DelimiterChar: '*', DelimiterCount: 1 or 2 } emphasis when style is RunStyle.Plain:
                        Read(emphasis, emphasis.DelimiterCount is 2 ? RunStyle.Strong : RunStyle.Emphasis, target);
                        break;
                    case LinkInline { IsImage: false, IsAutoLink: false, Title: null or "" } link when target is null && style is RunStyle.Plain:
                        Read(link, style, new Uri(link.Url!));
                        break;
                    case HtmlInline { Tag: "<!-- -->" or "<span>" or "</span>" }:
                        break;
                    case HtmlInline { Tag: "<strong>" or "<em>" or "<code>" } tag when style is RunStyle.Plain:
                        style = tag.Tag switch { "<strong>" => RunStyle.Strong, "<em>" => RunStyle.Emphasis, _ => RunStyle.Code };
                        break;
                    case HtmlInline { Tag: "</strong>" or "</em>" or "</code>" } when style is not RunStyle.Plain:
                        style = RunStyle.Plain;
                        break;
                    default:
                        throw new InvalidOperationException($"The text holds markup: {part.GetType().Name} {part}");
                }
            }

            Assert.Equal(outer, style);

            void Add(string text) => runs.Add(new(text, style, target));
        }
    }
}
