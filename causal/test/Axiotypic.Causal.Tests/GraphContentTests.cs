// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;

namespace Axiotypic.Causal;

/// <summary>What a graph, an adjustment report and a list of independencies say about themselves.</summary>
public sealed class GraphContentTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheDiagramAndTheListHoldTheSameArrowsWhateverTheNames()
    {
        const int Seed = 913;
        var random = new Random(Seed);
        for (var example = 0; example < 1_000; example++)
        {
            var hostile = HostileGraph.Next(random);
            var content = hostile.Graph;
            var (variables, arrows) = MermaidReader.Read(MarkdownContentWriter.Render(content));

            // The diagram has the graph that was declared.
            Assert.Equal(hostile.Arrows.Order(), arrows.Order());
            Assert.Equal(hostile.Graph.Variables.Select(variable => variable.IsLatent), variables.Select(variable => variable.IsDashed));

            // The list has the arrows of the diagram, with the same text for each name.
            var ends = arrows.SelectMany(arrow => new[] { arrow.From, arrow.To }).ToHashSet();
            string[] expected =
            [
                .. arrows.Select(arrow => $"- {variables[arrow.From].Label} -> {variables[arrow.To].Label}\n"),
                .. variables.Where((_, index) => !ends.Contains(index)).Select(variable => $"- {variable.Label}\n"),
            ];
            Assert.True(string.Concat(expected) == TextContentWriter.Render(content), $"Seed {Seed}, example {example}");
        }
    }

    [Fact]
    public void ALatentVariableIsMarkedInTheDiagramAndTheList()
    {
        var builder = new DagBuilder();
        var invitation = builder.AddObservedVariable("invitation");
        var interest = builder.AddLatentVariable("interest");
        var reply = builder.AddObservedVariable("survey reply");
        builder.AddObservedVariable("follow-up_1");
        builder.AddArrow(invitation, reply);
        builder.AddArrow(interest, reply);
        var content = builder.Build();

        Assert.Equal(
            """
            ```mermaid
            flowchart LR
                v0["invitation"]
                v1["interest#32;#40;latent#41;"]:::latent
                v2["survey reply"]
                v3["follow-up_1"]
                v0 --> v2
                v1 --> v2
                classDef latent stroke-dasharray: 5 5
            ```

            """, MarkdownContentWriter.Render(content), ignoreLineEndingDifferences: true);
        Assert.Equal(
            "- invitation -> survey reply\n- interest (latent) -> survey reply\n- follow-up_1\n",
            TextContentWriter.Render(content));
        Assert.Contains("<code>interest</code> (latent) -&gt; <code>survey reply</code>", HtmlContentWriter.Render(content), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("```", "#96;#96;#96;", "```")]
    [InlineData("a\"b", "a#34;b", "a\"b")]
    [InlineData("a<b>&#35;", "a#60;b#62;#38;#35;35#59;", "a<b>&#35;")]
    [InlineData("a\nb", "a#92;nb", "a\\nb")]
    [InlineData("%%{init: {}}%%", "#37;#37;#123;init#58;#32;#123;#125;#125;#37;#37;", "%%{init: {}}%%")]
    [InlineData("1. age", "1#46;#32;age", "1. age")]
    [InlineData("é 👍", "#233;#32;#128077;", "é 👍")]
    [InlineData(" -a_", "#32;#45;a#95;", " -a_")]
    [InlineData("\u202E", "#92;u202E", "\\u202E")]
    public void AnIdCannotActAsMarkup(string id, string label, string shown)
    {
        var builder = new DagBuilder();
        builder.AddObservedVariable(id);
        var content = builder.Build();

        var markdown = MarkdownContentWriter.Render(content);
        Assert.Equal($"```mermaid\nflowchart LR\n    v0[\"{label}\"]\n```\n", markdown);
        Assert.Equal([(shown, false)], MermaidReader.Read(markdown).Variables);
        Assert.Equal($"- {shown}\n", TextContentWriter.Render(content));
    }

    [Fact]
    public void AGraphWithNoArrowsListsItsVariables()
    {
        var builder = new DagBuilder();
        builder.AddObservedVariable("age");
        builder.AddLatentVariable("skill");
        var content = builder.Build();

        Assert.Equal("- age\n- skill (latent)\n", TextContentWriter.Render(content));
        Assert.Equal([("age", false), ("skill (latent)", true)], MermaidReader.Read(MarkdownContentWriter.Render(content)).Variables);
    }

    [Fact]
    public void AGraphWithNoVariablesSaysSo()
    {
        var content = new DagBuilder().Build();

        Assert.Equal("The graph has no variables.\n", TextContentWriter.Render(content));
        Assert.Equal("The graph has no variables.\n", MarkdownContentWriter.Render(content));
    }

    [Fact]
    public void AGraphThatMermaidWouldRefuseIsAListInMarkdownToo()
    {
        // 32 variables give 496 arrows, and four more reach the limit of 500.
        Assert.StartsWith("```mermaid\n", MarkdownContentWriter.Render(Dense(extra: 4)), StringComparison.Ordinal);
        var list = MarkdownContentWriter.Render(Dense(extra: 5));
        Assert.StartsWith("- `x0` -> `x1`\n", list.Replace(@"\>", ">", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Equal(501, list.Count(character => character == '\n'));

        // Each quotation mark takes four characters.
        foreach (var (length, isDiagram) in new[] { (12_400, true), (12_500, false) })
        {
            var builder = new DagBuilder();
            builder.AddObservedVariable(new string('"', length));
            Assert.Equal(isDiagram, MarkdownContentWriter.Render(builder.Build()).StartsWith("```mermaid\n", StringComparison.Ordinal));
        }

        static Dag Dense(int extra)
        {
            var builder = new DagBuilder();
            DagVariable[] variables = [.. Enumerable.Range(0, 32).Select(index => builder.AddObservedVariable($"x{index}"))];
            for (var from = 0; from < variables.Length; from++)
            {
                for (var to = from + 1; to < variables.Length; to++)
                {
                    builder.AddArrow(variables[from], variables[to]);
                }
            }

            var last = builder.AddObservedVariable("last");
            foreach (var variable in variables[..extra])
            {
                builder.AddArrow(variable, last);
            }

            return builder.Build();
        }
    }

    [Fact]
    public void AnIdTooLongForADiagramSurvivesInTheFallbackList()
    {
        var builder = new DagBuilder();
        var id = new string('a', 50_001);
        builder.AddObservedVariable(id);
        Assert.Equal($"- `{id}`\n", MarkdownContentWriter.Render(builder.Build()));
    }

    [Fact]
    public void AReportGivesItsVerdictAndACalloutForEachFinding()
    {
        var (question, variables) = Tutoring();
        var report = question.CheckAdjustment(variables["practice"], variables["reply"]).Report;
        var content = report;

        Assert.Equal(
            """
            Failed. The report has 4 failures.

            Warning: BlockedCausalPath: Remove this mediator to keep the indirect effect. Variable: practice. Path: tutoring -> practice -> passed.

            Warning: OutcomeDescendant: Remove this descendant of the outcome. Variable: reply. Path: passed -> reply.

            Warning: OpenBackDoor: Try blocking this path with an observed variable and check the entire set again. Variable: prior. Path: tutoring <- prior -> passed.

            Warning: OpenedCollider: Remove the inputs that open this path and check the remaining set. Variable: reply. Path: tutoring -> reply <- passed.

            """, TextContentWriter.Render(content), ignoreLineEndingDifferences: true);
    }

    [Fact]
    public void AnAdvisoryIsANoteAndLeavesTheVerdict()
    {
        var builder = new DagBuilder();
        var treatment = builder.AddObservedVariable("treatment");
        var outcome = builder.AddObservedVariable("outcome");
        var report = builder.Build().TotalEffect(treatment, outcome).Report;

        Assert.Equal(
            """
            Passed. The report has no failures.

            Note: NoCausalPath: The graph implies zero total effect. Check the arrow directions before interpreting the comparison. Variables: treatment, outcome.

            """, TextContentWriter.Render(report), ignoreLineEndingDifferences: true);
    }

    [Fact]
    public void EachFindingHasOneCalloutOfItsKind()
    {
        var (question, variables) = Tutoring();
        DagVariable[] inputs = [variables["prior"], variables["practice"], variables["reply"], variables["skill"]];
        for (var set = 0; set < 1 << inputs.Length; set++)
        {
            var report = question.CheckAdjustment(inputs.Where((_, index) => (set & (1 << index)) != 0)).Report;
            var blocks = report.ToContent(ContentOptions.Default).Blocks;

            var verdict = Assert.Single(Assert.IsType<ParagraphBlock>(blocks[0]).Lines).ToString();
            Assert.StartsWith(report.Passed ? "Passed." : "Failed.", verdict, StringComparison.Ordinal);
            var callouts = blocks.Skip(1).Cast<CalloutBlock>().ToArray();
            Assert.Equal(report.Diagnostics.Select(finding => finding.IsAdvisory ? CalloutKind.Note : CalloutKind.Warning),
                callouts.Select(callout => callout.Kind));
            Assert.All(report.Diagnostics.Zip(callouts), pair =>
                Assert.StartsWith($"{pair.First.Code}: {pair.First.Message}", pair.Second.Text.ToString(), StringComparison.Ordinal));
        }
    }

    [Fact]
    public void AnIdInAReportCannotStartALineOrMarkup()
    {
        var builder = new DagBuilder();
        var treatment = builder.AddLatentVariable("a\n\n# b `c`");
        var outcome = builder.AddObservedVariable("<b>");
        builder.AddArrow(treatment, outcome);
        var report = builder.Build().TotalEffect(treatment, outcome).Report;

        Assert.EndsWith("Variable: a\\n\\n# b `c` (latent).\n", TextContentWriter.Render(report), StringComparison.Ordinal);
        Assert.Equal(2, Markdig.Markdown.Parse(MarkdownContentWriter.Render(report)).Count);
    }

    [Fact]
    public void AListOfIndependenciesCountsThePairsAndNamesTheVariablesToHoldFixed()
    {
        var builder = new DagBuilder();
        var prior = builder.AddObservedVariable("prior");
        var skill = builder.AddLatentVariable("skill");
        var tutoring = builder.AddObservedVariable("tutoring");
        var practice = builder.AddObservedVariable("practice");
        var passed = builder.AddObservedVariable("passed");
        builder.AddArrow(prior, tutoring);
        builder.AddArrow(prior, practice);
        builder.AddArrow(tutoring, passed);
        builder.AddArrow(practice, passed);
        builder.AddArrow(skill, passed);
        var graph = builder.Build();
        builder.AddObservedVariable("weather");
        var more = builder.Build();

        Assert.Equal(
            """
            The graph implies an independence for 2 pairs of observed variables.

            - prior and passed given tutoring, practice
            - tutoring and practice given prior

            """, graph.ImpliedIndependencies(2, Token).ToString(), ignoreLineEndingDifferences: true);
        Assert.Equal(
            """
            The graph implies an independence for at least 2 pairs of observed variables. The search stopped at its limit of 1.

            - prior and passed given tutoring, practice

            """, graph.ImpliedIndependencies(1, Token).ToString(), ignoreLineEndingDifferences: true);
        Assert.Equal(
            "The graph implies an independence for at least 1 pair of observed variables. The search stopped at its limit of 0.\n",
            graph.ImpliedIndependencies(0, Token).ToString());
        Assert.EndsWith("\n- passed and weather are unconditionally independent\n", more.ImpliedIndependencies(10, Token).ToString(), StringComparison.Ordinal);
        Assert.Contains("\n- `prior` and `passed` given `tutoring`, `practice`\n",
            MarkdownContentWriter.Render(graph.ImpliedIndependencies(2, Token)), StringComparison.Ordinal);
    }

    [Fact]
    public void PlainTextTellsAnEmptySetFromAVariableWhoseIdSaysSo()
    {
        // Plain text does not mark where an ID starts and ends.
        var isolated = new DagBuilder();
        isolated.AddObservedVariable("X");
        isolated.AddObservedVariable("Y");
        var fork = new DagBuilder();
        var x = fork.AddObservedVariable("X");
        var y = fork.AddObservedVariable("Y");
        var z = fork.AddObservedVariable("no other variable");
        fork.AddArrow(z, x);
        fork.AddArrow(z, y);

        Assert.Equal(
            """
            The graph implies an independence for 1 pair of observed variables.

            - X and Y are unconditionally independent

            """, isolated.Build().ImpliedIndependencies(10, Token).ToString(), ignoreLineEndingDifferences: true);
        Assert.Equal(
            """
            The graph implies an independence for 1 pair of observed variables.

            - X and Y given no other variable

            """, fork.Build().ImpliedIndependencies(10, Token).ToString(), ignoreLineEndingDifferences: true);
    }

    [Fact]
    public void AGraphThatImpliesNoIndependenceSaysSo()
    {
        var builder = new DagBuilder();
        var a = builder.AddObservedVariable("a");
        var b = builder.AddObservedVariable("b");
        var cause = builder.AddLatentVariable("cause");
        builder.AddArrow(cause, a);
        builder.AddArrow(cause, b);

        Assert.Equal("The graph implies no independence between observed variables.\n",
            builder.Build().ImpliedIndependencies(10, Token).ToString());
    }

    [Fact]
    public void TheNumberOfRowsShortensTheTextAndNotTheReport()
    {
        // Seven variables without arrows have 21 pairs.
        var builder = new DagBuilder();
        for (var i = 0; i < 7; i++)
        {
            builder.AddObservedVariable($"x{i}");
        }

        var graph = builder.Build();
        var report = graph.ImpliedIndependencies(int.MaxValue, Token);
        Assert.Equal(21, report.Statements.Count);
        Assert.EndsWith("\n\n1 more pair is not shown.\n", report.ToString(), StringComparison.Ordinal);
        var all = TextContentWriter.Render(report, ContentOptions.Default with { MaxRows = null });
        Assert.Equal(21, all.Split('\n').Count(line => line.StartsWith("- ", StringComparison.Ordinal)));
        Assert.DoesNotContain("not shown", all, StringComparison.Ordinal);

        // The text gives the limit of the search and the limit on rows apart.
        Assert.Equal(
            """
            The graph implies an independence for at least 6 pairs of observed variables. The search stopped at its limit of 5.

            - x0 and x1 are unconditionally independent
            - x0 and x2 are unconditionally independent

            3 more pairs are not shown.

            """, TextContentWriter.Render(graph.ImpliedIndependencies(5, Token), ContentOptions.Default with { MaxRows = 2 }),
            ignoreLineEndingDifferences: true);
    }

    [Fact]
    public void AnIdInAListOfIndependenciesCannotStartALineOrMarkup()
    {
        var builder = new DagBuilder();
        builder.AddObservedVariable("a\n\n# b `c`");
        builder.AddObservedVariable("<b>");
        var report = builder.Build().ImpliedIndependencies(1, Token);

        Assert.EndsWith("- a\\n\\n# b `c` and <b> are unconditionally independent\n", report.ToString(), StringComparison.Ordinal);
        Assert.Equal(2, Markdig.Markdown.Parse(MarkdownContentWriter.Render(report)).Count);
    }

    [Fact]
    public void EachTypeNeedsOptions()
    {
        var question = Tutoring().Question;
        Assert.Throws<ArgumentNullException>("options", () => question.Graph.ImpliedIndependencies(1, Token).ToContent(null!));
        Assert.Throws<ArgumentNullException>("options", () => question.Graph.ToContent(null!));
        Assert.Throws<ArgumentNullException>("options", () => question.Report.ToContent(null!));
    }

    [Fact]
    public void TheTextDoesNotDependOnTheCultureOfTheMachine()
    {
        var (question, variables) = Tutoring();
        var report = question.CheckAdjustment(variables["practice"], variables["reply"]).Report;
        var (graph, checks) = (TextContentWriter.Render(question.Graph), TextContentWriter.Render(report));
        var implied = question.Graph.ImpliedIndependencies(10, Token);
        var statements = TextContentWriter.Render(implied);
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            Assert.Equal(graph, question.Graph.ToString());
            Assert.Equal(checks, report.ToString());
            Assert.Equal(statements, implied.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>The graph of tutoring from the README, with a latent variable that affects practice.</summary>
    private static (TotalEffectQuestion Question, Dictionary<string, DagVariable> Variables) Tutoring()
    {
        var builder = new DagBuilder();
        var prior = builder.AddObservedVariable("prior");
        var tutoring = builder.AddObservedVariable("tutoring");
        var practice = builder.AddObservedVariable("practice");
        var passed = builder.AddObservedVariable("passed");
        var reply = builder.AddObservedVariable("reply");
        var skill = builder.AddLatentVariable("skill");
        builder.AddArrow(prior, tutoring);
        builder.AddArrow(prior, passed);
        builder.AddArrow(tutoring, practice);
        builder.AddArrow(practice, passed);
        builder.AddArrow(tutoring, passed);
        builder.AddArrow(tutoring, reply);
        builder.AddArrow(passed, reply);
        builder.AddArrow(skill, practice);
        var graph = builder.Build();
        return (graph.TotalEffect(tutoring, passed), graph.Variables.ToDictionary(variable => variable.Id));
    }
}
