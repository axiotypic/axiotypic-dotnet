// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Xml.Linq;
using Markdig.Extensions.Mathematics;
using Markdig.Extensions.Tables;
using Markdig.Syntax;

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.

namespace Axiotypic.Content.Tests;

/// <summary>Equations on their own line and inside other text, in each format.</summary>
public sealed class EquationWriterTests
{
    private static readonly RichText s_beta = RichText.Equation(@"\beta_1");
    private static readonly RichText s_less = RichText.Equation("a < b");

    [Fact]
    public void OneEquationHasItsOwnFormInEachFormat()
    {
        var model = new EquationBlock(@"y_i = \beta_1 x_i");
        var content = RichContent.Create(new ParagraphBlock("The model is:"), model, new ParagraphBlock($"The slope is {s_beta}."));

        Assert.Equal("The model is:\n\n$$y_{i} = \\beta_{1} x_{i}$$\n\nThe slope is $\\beta_{1}$.\n", MarkdownContentWriter.Render(content));
        Assert.Equal("The model is:\n\ny[i] = beta[1] x[i]\n\nThe slope is beta[1].\n", TextContentWriter.Render(content));
        Assert.Equal("y[i] = beta[1] x[i]\n", model.ToString());
        Assert.Equal(
            """
            <p>The model is:</p>
            <p class="content-equation"><math display="block"><msub><mi>y</mi><mi>i</mi></msub><mo>=</mo><msub><mi>β</mi><mn>1</mn></msub><msub><mi>x</mi><mi>i</mi></msub></math></p>
            <p>The slope is <math><msub><mi>β</mi><mn>1</mn></msub></math>.</p>

            """.ReplaceLineEndings("\n"),
            HtmlContentWriter.Render(content));
    }

    [Fact]
    public void AnEquationCanBeInAnyText()
    {
        var content = RichContent.Create(
            new HeadingBlock(2, "The value of " + s_beta),
            new ListBlock(ListKind.Bulleted, s_beta, s_less + "."),
            new CalloutBlock(CalloutKind.Note, s_less),
            new TableBlock([new(s_beta), new(RichText.Equation("|x|"))], [[s_less, RichText.Link(s_beta, new Uri("https://example.com/"))]]) { Title = s_beta });

        Assert.Equal(
            """
            ## The value of $\beta_{1}$

            - $\beta_{1}$
            - $a < b$.

            > **Note:** $a < b$

            $\beta_{1}$

            | $\beta_{1}$ | $\vert x\vert$ |
            | --- | --- |
            | $a < b$ | [$\beta_{1}$](https://example.com/) |

            """.ReplaceLineEndings("\n"),
            MarkdownContentWriter.Render(content));

        const string Beta = "<math><msub><mi>β</mi><mn>1</mn></msub></math>", Less = "<math><mi>a</mi><mo>&lt;</mo><mi>b</mi></math>";
        var html = HtmlContentWriter.Render(content);
        Assert.Contains($"<h2>The value of {Beta}</h2>\n<ul>\n<li>{Beta}</li>\n<li>{Less}.</li>\n</ul>\n", html, StringComparison.Ordinal);
        Assert.Contains($"<strong>Note:</strong> {Less}</p>", html, StringComparison.Ordinal);
        Assert.Contains($"<caption>{Beta}</caption>", html, StringComparison.Ordinal);
        Assert.Contains($"<tr><td>{Less}</td><td><a href=\"https://example.com/\">{Beta}</a></td></tr>", html, StringComparison.Ordinal);
        Assert.Equal(9, XElement.Parse($"<div>{html}</div>").Descendants("math").Count());

        Assert.Equal(
            """
            The value of beta[1]
            --------------------

            - beta[1]
            - a < b.

            Note: a < b

            beta[1]

            beta[1]  |x|
            -------  ------------------------------
            a < b    beta[1] (https://example.com/)

            """.ReplaceLineEndings("\n"),
            TextContentWriter.Render(content));
    }

    // GitHub, Pandoc 3 and Markdig read each of these as an equation beside the text. Without the tag, some would be dollar signs.
    [Theory]
    [InlineData("a ", " b", "a $x$ b")]
    [InlineData("(", ")", "($x$)")]
    [InlineData("", "-a", "$x$-a")]
    [InlineData("a", "b", "a<span></span>$x$<span></span>b")]
    [InlineData("1", "2", "1<span></span>$x$<span></span>2")]
    [InlineData("é", "東", "é<span></span>$x$<span></span>東")]
    [InlineData("\u20F0", "\u201D", "\u20F0<span></span>$x$<span></span>\u201D")]
    [InlineData("\u00A0", "\u00A0", "&#160;<span></span>$x$<span></span>&#160;")]
    [InlineData("[", "]", @"\[<span></span>$x$\]")]
    [InlineData("a_", "_b", @"a\_<span></span>$x$<span></span>\_b")]
    [InlineData("$", "$5", @"\$<span></span>$x$<span></span>\$5")]
    [InlineData(@"\", @"\", @"\\<span></span>$x$<span></span>\\")]
    [InlineData(" ", " ", "&#32;$x$&#32;")]
    [InlineData("It costs $5 or ", " and $6", @"It costs \$<span></span>5 or $x$ and \$6")]
    public void TheTextBesideAnEquationDoesNotChangeIt(string before, string after, string expected)
    {
        var markdown = MarkdownContentWriter.Render(before + RichText.Equation("x") + after);

        Assert.Equal(expected + "\n", markdown);
        Assert.Equal(["x"], GitHubEquations.In(markdown));
    }

    // GitHub would draw the text between two dollar signs as an equation, although each has a backslash.
    [Theory]
    [InlineData("The cost ($a or b$)", @"The cost (\$<span></span>a or b\$)")]
    [InlineData("$a$b$", @"\$<span></span>a\$<span></span>b\$")]
    [InlineData("From $5 to $6", @"From \$5 to \$6")]
    [InlineData("The cost in $", @"The cost in \$")]
    public void DollarSignsInTextAreNotAnEquation(string text, string expected)
    {
        var markdown = MarkdownContentWriter.Render(text);

        Assert.Equal(expected + "\n", markdown);
        Assert.Empty(GitHubEquations.In(markdown));
        Assert.Equal($"**{expected}**\n", MarkdownContentWriter.Render(RichText.Strong(text)).Replace("<strong>", "**", StringComparison.Ordinal).Replace("</strong>", "**", StringComparison.Ordinal));
    }

    [Fact]
    public void GitHubGetsTheSameEquationAsPandoc()
    {
        // Without the spaces, the two subscripts would make the text between them italic. The word "select" stops GitHub.
        var text = RichText.Equation(@"\text{a}_i + |b|_j + c_k") + " and " + RichText.Equation(@"x_{select} + \operatorname{Selected}(\text{preselection})");
        var markdown = MarkdownContentWriter.Render(text);

        Assert.Equal(
            @"${\text{a}}_ {i} + \vert b\vert_{j} + c_{k}$ and $x_{se lect} + \mathop{\mathrm{Se lected}}(\text{prese}\text{lection})$" + "\n",
            markdown);
        Assert.Equal(text.Runs.Where(run => run.Equation is not null).Select(run => run.Equation!.ToMarkdown(Encoding.UTF8)), GitHubEquations.In(markdown));
    }

    // Each has what GitHub's REST API gave for it in a Markdown file.
    [Theory]
    [InlineData("a $x$, $y$; ($z$).", "x", "y", "z")]
    [InlineData("2<span></span>$x$<span></span>3", "x")]
    [InlineData("2<!-- -->$x$<!-- -->3")]
    [InlineData("$x$<span></span>$y$", "x", "y")]
    [InlineData("$x$<!-- -->$y$", "x")]
    [InlineData(@"a \[$x$ b")]
    [InlineData(@"a $x$\] b", "x")]
    [InlineData("a -$x$ b")]
    [InlineData("a $x$- b", "x")]
    [InlineData(@"a $x$\_ b")]
    [InlineData("a\u00A0$x$ b")]
    [InlineData("a $x$\u00A0b", "x")]
    [InlineData("&#32;$x$&#32;b", "x")]
    [InlineData("**a**$x$**b**", "x")]
    [InlineData("**a $x$ b**", "x")]
    [InlineData("`a`$x$`b`", "x")]
    [InlineData("a `$x$` b")]
    [InlineData("a <code>$x$</code> b")]
    [InlineData("[a $x$ b](https://a.example/) c")]
    [InlineData("[a](https://a.example/)$x$[b](https://a.example/)", "x")]
    [InlineData("a\\\n$x$\\\nb", "x")]
    [InlineData(@"costs \$5 and $x$ b", "x")]
    [InlineData(@"x $\beta$ costs \$5 or \$6, and ($\beta$) b", @"\beta", "6, and (")]
    [InlineData(@"x $\beta$ costs \$<span></span>5 or \$<span></span>6, and ($\beta$) b", @"\beta", @"\beta")]
    [InlineData(@"a (\$b c\$) d", "b c")]
    [InlineData(@"a (\$<span></span>b c\$) d")]
    [InlineData("a (\\$b\\\nc\\$) d")]
    [InlineData("${a}_{i} + {b}_{j} + c_{k}$")]
    [InlineData("${a} _{i} + {b} _{j} + c_{k}$")]
    [InlineData("${a}_ {i} + {b}_ {j} + c_{k} + d_{l}$", "{a}_ {i} + {b}_ {j} + c_{k} + d_{l}")]
    [InlineData(@"$\beta_{\text{hours}{\_}\text{slept}}$", @"\beta_{\text{hours}{_}\text{slept}}")]
    [InlineData("$a < b > c$", "a < b > c")]
    [InlineData("$ x $ b")]
    [InlineData(@"$\text{Preselection}$")]
    [InlineData(@"$\text{se}\text{lect}$", @"\text{se}\text{lect}")]
    public void TheReaderFindsWhatGitHubFinds(string markdown, params string[] equations) =>
        Assert.Equal(equations, GitHubEquations.In(markdown));

    [Fact]
    public void OtherStylesBesideAnEquationDoNotChangeIt()
    {
        var x = RichText.Equation("x");

        Assert.Equal("$x$<span></span>$x$\n", MarkdownContentWriter.Render(x + x));
        Assert.Equal("`a`<span></span>$x$<span></span>`b`\n", MarkdownContentWriter.Render(RichText.Code("a") + x + RichText.Code("b")));
        Assert.Equal("**a**$x$*b*\n", MarkdownContentWriter.Render(RichText.Strong("a") + x + RichText.Emphasis("b")));
        Assert.Equal("<strong>a:</strong>$x$<em>(b</em>\n", MarkdownContentWriter.Render(RichText.Strong("a:") + x + RichText.Emphasis("(b")));

        // The text of this equation starts with a space, but its dollar sign is what comes after the mark.
        Assert.Equal("<strong>a:</strong>$\\text{ b}$\n", MarkdownContentWriter.Render(RichText.Strong("a:") + RichText.Equation(@"\text{ b}")));
        Assert.Equal("[$x$](https://a.example/)$x$\n", MarkdownContentWriter.Render(RichText.Link(x, new Uri("https://a.example/")) + x));
    }

    [Fact]
    public void AnEquationStaysOneWhateverIsDoneToTheTextAroundIt()
    {
        var target = new Uri("https://example.com/");
        var run = Assert.Single(s_beta.Runs);

        Assert.Equal(@"\beta_1", run.Equation?.Tex);
        Assert.Equal("beta[1]", run.Text);
        Assert.Equal(s_beta, RichText.Strong(s_beta));
        Assert.Equal(s_beta, RichText.Code(s_beta));
        Assert.Equal(s_beta, "" + s_beta + "" + "");
        Assert.Equal(s_beta, RichText.FromRuns(new TextRun(""), run, new TextRun(""), new TextRun("", RunStyle.Code)));
        Assert.Equal([run, run], (s_beta + s_beta).Runs);
        Assert.Equal([run, new("a"), run], new ParagraphBlock($"{s_beta}{"a"}{s_beta}").Lines[0].Runs);
        Assert.Equal([run with { Target = target }], RichText.Link(s_beta, target).Runs);
        Assert.NotNull((run with { Target = target }).Equation);

        // The text of a run with other text is not the equation.
        Assert.Equal(new TextRun("a"), run with { Text = "a" });
        Assert.Equal(new TextRun("beta[1]"), run with { Text = run.Text });

        // The two equations have the same plain text.
        Assert.NotEqual(s_beta, "beta[1]");
        Assert.NotEqual(RichText.Equation(@"\epsilon"), RichText.Equation(@"\varepsilon"));
        Assert.Equal(RichText.Equation(@"\beta_1").GetHashCode(), s_beta.GetHashCode());
    }

    [Theory]
    [InlineData(CalloutForm.Quotation, "> **Note:** $x$ and $y$\n")]
    [InlineData(CalloutForm.GitHub, "> [!NOTE]\n> $x$ and $y$\n")]
    [InlineData(CalloutForm.Quarto, "::: {.callout-note}\n$x$ and $y$\n:::\n")]
    public void ACalloutCanStartAndEndWithAnEquation(CalloutForm form, string expected)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using (var page = new MarkdownContentWriter(output) { Callouts = form })
        {
            page.WriteBlock(new CalloutBlock(CalloutKind.Note, RichText.Equation("x") + " and " + RichText.Equation("y")));
        }

        Assert.Equal(expected, output.ToString());
        Assert.Equal(["x", "y"], GitHubEquations.In(output.ToString()));
    }

    // The TeX of this equation takes 51 characters, and x[hours_slept] takes 14. A column has two dashes more than its text needs.
    [Fact]
    public void TheWidthOfAColumnDependsOnWhatAnEquationShowsAndNotOnItsTeX()
    {
        var table = new TableBlock(
            [new("Term"), new("Meaning")],
            [[RichText.Equation($"x_{{{Equation.Text("hours_slept")}}}"), string.Concat(Enumerable.Repeat("word ", 30)).TrimEnd()]]);

        var lines = MarkdownContentWriter.Render(table).Split('\n');
        Assert.StartsWith(@"| $x_{\text{hours}\underline{\phantom{n}}\text{slept}}$ | word ", lines[2], StringComparison.Ordinal);
        Assert.StartsWith($"| {new string('-', 16)} | -", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void AnEquationHasNoStyleOfItsOwn()
    {
        var styled = RichText.FromRuns(RichText.Equation("x").Runs[0] with { Style = RunStyle.Strong });

        Assert.Equal("$x$\n", MarkdownContentWriter.Render(styled));
        Assert.Equal("<p><math><mi>x</mi></math></p>\n", HtmlContentWriter.Render(styled));
    }

    [Fact]
    public void ATextFromTheOptionsKeepsItsEquations()
    {
        var text = ContentOptions.Default.Text($"{s_beta} is {2.5:F1}");
        Assert.Equal(s_beta + " is 2.5", text);

        using var output = new StringWriter { NewLine = "\n" };
        using (var page = new MarkdownContentWriter(output))
        {
            page.WriteLine($"{s_beta} is {2.5:F1}.");
            page.Write("Then ");
            page.Write(s_less);
        }

        Assert.Equal("$\\beta_{1}$ is 2.5.\\\nThen $a < b$\n", output.ToString());
    }

    [Fact]
    public void ATerminalGetsPlainTextThatWraps()
    {
        using var output = new StringWriter { NewLine = "\n" };
        using (var page = new ConsoleContentWriter(output) { Terminal = new() { Width = 20, UsesEscapes = true } })
        {
            page.WriteBlock(new EquationBlock($"y = \\beta_0 + \\beta_1 {Equation.Text("dose\u001B[31m")}"));
            page.WriteLine($"{RichText.Strong("The slope")} {RichText.FromRuns(s_beta.Runs[0] with { Style = RunStyle.Strong })}");
        }

        Assert.Equal("y = beta[0] +\nbeta[1]\ndose\\u001B[31m\n\n\e[1mThe slope\e[22m beta[1]\n", output.ToString());
    }

    [Fact]
    public void APageHasAStyleForAnEquationThatIsTooWide()
    {
        using var output = new StringWriter { NewLine = "\n" };
        using (var page = new HtmlContentWriter(output) { Page = new HtmlPage("Equation") })
        {
            page.WriteBlock(new EquationBlock("x"));
        }

        Assert.Contains("\n.content-equation { overflow-x: auto; overflow-y: hidden; }\n", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("\n<p class=\"content-equation\"><math display=\"block\"><mi>x</mi></math></p>\n", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void RandomTextAndEquationsComeBackUnchanged()
    {
        const int Seed = 1767;
        var random = new Random(Seed);
        for (var round = 0; round < 3_000; round++)
        {
            var texts = Enumerable.Range(0, 5).Select(_ => HostileText.NextWithEquations(random)).ToArray();
            var block = new EquationBlock($"x_{{{Equation.Text(HostileText.Next(random))}}}");
            var markdown = MarkdownContentWriter.Render(RichContent.Create(
                new HeadingBlock(2, texts[0]),
                block,
                new ParagraphBlock(texts[1]),
                new ListBlock(ListKind.Numbered, texts[2]),
                new TableBlock([new(texts[3])], [[texts[4]]])));
            try
            {
                var blocks = MarkdownReader.Blocks(markdown);
                Assert.Equal(5, blocks.Count);
                AssertText(texts[0], MarkdownReader.Text(Assert.IsType<Markdig.Syntax.HeadingBlock>(blocks[0])));
                var math = Assert.IsType<MathInline>(Assert.Single(Assert.IsType<Markdig.Syntax.ParagraphBlock>(blocks[1]).Inline!));
                Assert.Equal(2, math.DelimiterCount);
                Assert.Equal(block.Equation.ToMarkdown(Encoding.UTF8), math.Content.ToString());
                AssertText(texts[1], MarkdownReader.Text(blocks[2]));
                AssertText(texts[2], MarkdownReader.OnlyText((ListItemBlock)Assert.Single(Assert.IsType<Markdig.Syntax.ListBlock>(blocks[3]))));
                var cells = MarkdownReader.Cells(Assert.IsType<Table>(blocks[4]));
                AssertText(texts[3], Assert.Single(cells[0]));
                AssertText(texts[4], Assert.Single(cells[1]));
                foreach (var text in texts)
                {
                    // GitHub draws no equation in a link.
                    Assert.Equal(
                        text.Runs.Where(run => run is { Equation: not null, Target: null }).Select(run => run.Equation!.ToMarkdown(Encoding.UTF8)),
                        GitHubEquations.In(MarkdownContentWriter.Render(text)));
                }
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException($"Seed {Seed}, round {round}:\n{markdown}", exception);
            }
        }

        static void AssertText(RichText expected, RichText actual) => Assert.Equal(HostileText.Shown(expected).Runs.AsEnumerable(), actual.Runs);
    }
}
