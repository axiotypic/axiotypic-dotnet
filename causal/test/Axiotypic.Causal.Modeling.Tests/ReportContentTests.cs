// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

/// <summary>What the check of a model and the check of its data say about themselves.</summary>
public sealed class ReportContentTests
{
    private static readonly MainEffect Tutoring = Formula.Continuous<int>("tutoring");
    private static readonly MainEffect Prior = Formula.Continuous<int>("prior");
    private static readonly MainEffect Practice = Formula.Continuous<int>("practice");
    private static readonly MainEffect Reply = Formula.Continuous<int>("reply");

    [Fact]
    public void APassingCheckSaysSoAndGivesEachAdvisoryAsANote()
    {
        var (question, _) = Question();
        var check = question.CheckOutcome(Bind(Formula.Intercept + (Tutoring * Prior)));

        Assert.True(check.Passed);
        Assert.Equal(
            """
            The model passed the check.

            Note: Advisory (TreatmentInteraction). On the Logit scale the treatment main effect uses prior = 0. Include the interaction when predicting at other values. Affected variables tutoring, prior.

            Note: Advisory (ConditionalOddsRatio). The treatment terms describe conditional log odds in the fitted coding. Reference values are tutoring = 0, prior = 0. Average predictions to compare probabilities. Affected variable tutoring.

            """, check.ToString(), ignoreLineEndingDifferences: true);
    }

    [Fact]
    public void AFailingCheckListsEveryFindingWithItsVariablesAndPath()
    {
        var (question, variables) = Question();
        var check = question.AdjustFor(variables["prior"], variables["practice"])
            .CheckOutcome(Bind(Formula.Intercept + Tutoring + Prior + Reply));

        Assert.Equal(ModelResult.Fail, check.Result);
        Assert.Equal(
            """
            The model failed the check.

            Warning: Failure (SetMismatch). Reconcile the declared set with the predictor sources. Affected variables practice, reply.

            Warning: Failure (OutcomeDescendant). Remove this descendant of the outcome. Affected variable reply. Path passed -> reply.

            Warning: Failure (OpenedCollider). Remove the inputs that open this path and check the remaining set. Affected variable reply. Path tutoring -> reply <- passed.

            Note: Advisory (ConditionalOddsRatio). The treatment terms describe conditional log odds in the fitted coding. Reference values are tutoring = 0, prior = 0, reply = 0. Average predictions to compare probabilities. Affected variable tutoring.

            """, check.ToString(), ignoreLineEndingDifferences: true);
    }

    [Fact]
    public void ALongPathGivesACountInPlaceOfItsMiddle()
    {
        var (question, variables) = Question();
        var check = question.AdjustFor(variables["prior"]).CheckOutcome(Bind(Formula.Intercept + Tutoring + Prior + Reply));

        var text = TextContentWriter.Render(check.ToContent(ContentOptions.Default with { MaxRows = 2 }));
        Assert.Contains(" Path passed -> reply.\n", text, StringComparison.Ordinal);
        Assert.Contains(" Path tutoring -> (1 more variable not shown) <- passed.\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedBindingNamesTheTreatmentAndTheRowWithoutSupport()
    {
        var (question, variables) = Question();
        // The two students with high prior attainment had no tutoring. The first of them is row 2, counting from zero.
        var students = Students();
        students["tutoring"] = Series.Create([0, 1, 0, 0]);
        var binding = question.AdjustFor(variables["prior"])
            .BindOutcome(Formula.Bernoulli("passed").On(Formula.Intercept + Tutoring + Prior), students);

        Assert.False(binding.TryGetPlan(out _));
        Assert.StartsWith("The model passed the check.\n", binding.Report.ToString(), StringComparison.Ordinal);
        Assert.Equal(
            """
            The data failed the checks.

            Warning: Failure (EmptyStratum). Both treatment levels must occur for this combination of baseline inputs. Affected variable prior. Source 'tutoring'. Row 2 (zero-based).

            """, binding.DataReport.ToString(), ignoreLineEndingDifferences: true);
    }

    [Fact]
    public void TheExceptionForAMissingPlanExplainsTheFindingsOfBothReports()
    {
        // The set is wrong for the graph, and the data has no tutored student with high prior attainment.
        var students = Students();
        students["tutoring"] = Series.Create([0, 1, 0, 0]);
        var binding = Question().Question.AdjustFor()
            .BindOutcome(Formula.Bernoulli("passed").On(Formula.Intercept + Tutoring + Prior), students);

        // The graph report also has an advisory about odds ratios, which does not rule out a plan.
        Assert.Contains(binding.Report.Diagnostics, finding => finding.Severity == ModelSeverity.Advisory);
        Assert.Equal(
            """
            No comparison plan. Check the graph and data reports for SetMismatch, EmptyStratum.

            Warning: Failure (SetMismatch). Reconcile the declared set with the predictor sources. Affected variable prior.

            Warning: Failure (EmptyStratum). Both treatment levels must occur for this combination of baseline inputs. Affected variable prior. Source 'tutoring'. Row 2 (zero-based).
            """, Assert.Throws<OutcomeBindingException>(binding.RequirePlan).Message, ignoreLineEndingDifferences: true);
    }

    [Theory]
    [InlineData(5, null)]
    [InlineData(6, "1 more finding is in the reports of the binding.")]
    [InlineData(1_000, "995 more findings are in the reports of the binding.")]
    public void TheExceptionShowsFiveFindingsOfACodeAndCountsTheRest(int missing, string? rest)
    {
        // Both reports have the finding for each missing row, and the graph report has the open path after all of them.
        int[] rows = [.. Enumerable.Range(0, missing)];
        DataFrame students = [
            Series.Create([.. rows.Select(row => row % 2)], name: "tutoring"),
            Series.Create([.. rows.Select(_ => NaInt<int>.Na)], name: "practice"),
            Series.Create([.. rows.Select(_ => 1)], name: "passed"),
        ];
        var binding = Question().Question.BindOutcome(
            Formula.Gaussian<int>("passed").On(Formula.Intercept + Tutoring + Formula.Continuous<NaInt<int>>("practice")), students);
        Assert.Equal(missing, binding.DataReport.Diagnostics.Count(finding => finding.Code == ModelCode.MissingValues));

        var lines = Assert.Throws<OutcomeBindingException>(binding.RequirePlan).Message
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(
            Enumerable.Range(0, 5).Select(row =>
                $"Warning: Failure (MissingValues). Resolve the missing value before comparing outcomes. Affected variable practice. Row {row} (zero-based)."),
            lines.Where(line => line.StartsWith("Warning: Failure (MissingValues)", StringComparison.Ordinal)));
        Assert.Single(lines, line => line.StartsWith("Warning: Failure (OpenBackDoor). ", StringComparison.Ordinal));
        Assert.Equal(rest, lines[^1].StartsWith("Warning: ", StringComparison.Ordinal) ? null : lines[^1]);
    }

    [Fact]
    public void APassingBindingHasNoFindings()
    {
        var binding = Question().Question.BindOutcome(
            Formula.Bernoulli("passed").On(Formula.Intercept + Tutoring + Prior), Students());

        Assert.True(binding.DataReport.Passed);
        Assert.Equal("The data passed the checks.\n", binding.DataReport.ToString());
    }

    [Fact]
    public void AnUnverifiedFindingDiffersFromAFailure()
    {
        var (question, _) = Question();
        var recipe = Formula.Gaussian<int>("passed");
        var unverified = question.CheckOutcome(recipe.On(Formula.Intercept + Tutoring + Prior).Bind(Students()))
            .WithUnverifiedInput("height");
        Assert.Equal(ModelResult.Unverified, unverified.Result);
        Assert.Equal(
            """
            The model could not be verified.

            Warning: Unverified (UnverifiedInput). The additional predictor has unknown sources. Include them in the formula and check again. Source 'height'.

            """, unverified.ToString(), ignoreLineEndingDifferences: true);

        var both = question.CheckOutcome(recipe.On(Formula.Intercept + Tutoring).Bind(Students()))
            .WithUnverifiedInput("height").WithUnverifiedInput("age");
        Assert.Equal(ModelResult.Fail, both.Result);
        Assert.StartsWith(
            "The model failed the check.\n\nWarning: Failure (OpenBackDoor). ", both.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ASourceIsShownWhenNoVariableHasItsName()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        // The response is in a column with another name, the predictor `extra` is not in the graph, and a value is missing.
        var design = new DesignMatrixBuilder().Continuous<double>("t", [0, double.NaN]).Continuous<int>("extra", [1, 0]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(Series.Create([1d, 2], name: "score")), Link.Identity);

        Assert.Equal(
            """
            The model failed the check.

            Warning: Failure (ResponseMismatch). Map the response to the intended variable. Affected variable y. Source 'score'.

            Warning: Failure (UnknownInput). Declare or map this predictor in the graph. Source 'extra'.

            Warning: Failure (MissingValues). Resolve the missing value before comparing outcomes. Affected variable t. Row 1 (zero-based).

            """, question.CheckOutcome(spec).ToString(), ignoreLineEndingDifferences: true);
    }

    [Fact]
    public void EachFindingHasOneCalloutAndTheVerdictAgreesWithTheResult()
    {
        var (question, variables) = Question();
        MainEffect[] inputs = [Tutoring, Prior, Practice, Reply];
        HashSet<ModelResult> results = [];
        HashSet<BindingStatus> statuses = [];
        for (var set = 0; set < 1 << inputs.Length; set++)
        {
            var terms = inputs.Where((_, index) => (set & (1 << index)) != 0)
                .Aggregate(Formula.Intercept, (sum, input) => sum + input);
            var spec = Bind(terms);
            var graph = question.Graph;
            foreach (var check in new[]
            {
                question.CheckOutcome(spec),
                question.CheckOutcome(spec).WithUnverifiedInput("age"),
                graph.CheckMechanism(variables["passed"], spec),
                graph.CheckMechanism(variables["passed"], spec, mode: MechanismMode.Review),
            })
            {
                results.Add(check.Result);
                Agrees(check.Result switch
                {
                    ModelResult.Pass => "The model passed the check.",
                    ModelResult.Fail => "The model failed the check.",
                    _ => "The model could not be verified.",
                }, check.Diagnostics, check);
            }

            var data = question.BindOutcome(Formula.Bernoulli("passed").On(terms), Students()).DataReport;
            // Practice and reply follow tutoring, so holding either fixed stops the check of support.
            statuses.Add(data.Status);
            Agrees(data.Status switch
            {
                BindingStatus.Passed => "The data passed the checks.",
                BindingStatus.Failed => "The data failed the checks. Treatment support was not checked.",
                _ => "The data checks are incomplete. Treatment support was not checked. The graph report gives the reason.",
            }, data.Diagnostics, data);
        }

        Assert.Equal(Enum.GetValues<ModelResult>(), results.Order());
        Assert.Equal([BindingStatus.NotEvaluated, BindingStatus.Passed, BindingStatus.Failed], statuses.Order());

        static void Agrees(string verdict, IReadOnlyList<ModelDiagnostic> findings, IContentSource source)
        {
            var blocks = source.ToContent(ContentOptions.Default).Blocks;
            Assert.Equal(verdict, Assert.Single(Assert.IsType<ParagraphBlock>(blocks[0]).Lines).ToString());

            var callouts = blocks.Skip(1).Cast<CalloutBlock>().ToArray();
            Assert.Equal(findings.Select(finding => finding.Severity == ModelSeverity.Advisory ? CalloutKind.Note : CalloutKind.Warning),
                callouts.Select(callout => callout.Kind));
            Assert.All(findings.Zip(callouts), pair =>
            {
                var text = pair.Second.Text.ToString();
                Assert.StartsWith($"{pair.First.Severity} ({pair.First.Code}). {pair.First.Message}", text, StringComparison.Ordinal);
                Assert.All(pair.First.Variables, variable => Assert.Contains(variable.Id, text, StringComparison.Ordinal));
            });
        }
    }

    [Fact]
    public void MarkdownAndHtmlKeepTheStyleOfEachName()
    {
        var check = Question().Question.CheckOutcome(
            Formula.Gaussian<int>("passed").On(Formula.Intercept + Tutoring).Bind(Students()));

        Assert.Contains("(`OpenBackDoor`). ", MarkdownContentWriter.Render(check), StringComparison.Ordinal);
        Assert.Contains("<code>tutoring</code> &lt;- <code>prior</code> -&gt; <code>passed</code>", HtmlContentWriter.Render(check),
            StringComparison.Ordinal);
    }

    [Fact]
    public void ANameCannotStartALine()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t\n\n# a");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        var design = new DesignMatrixBuilder().Continuous<int>("t\n\n# a", [0, 1]).Continuous<int>("b\u001B[2J\n\n# c", [1, 0]).Build();
        var check = question.CheckOutcome(new RegressionSpec(design, Response.Bernoulli(Series.Create([0, 1], name: "y")), Link.Logit));

        // The first name is in the message of the advisory too, and the second one is only a source.
        var text = check.ToString();
        Assert.Collection(text.Split('\n', StringSplitOptions.RemoveEmptyEntries),
            line => Assert.Equal("The model failed the check.", line),
            line => Assert.StartsWith("Warning: Failure (UnknownInput). ", line, StringComparison.Ordinal),
            line => Assert.StartsWith("Note: Advisory (ConditionalOddsRatio). ", line, StringComparison.Ordinal));
        Assert.Contains(@"Source 'b\u001B[2J\n\n# c'.", text, StringComparison.Ordinal);
        Assert.Contains(@"Reference values are t\u000a\u000a# a = 0.", text, StringComparison.Ordinal);
        Assert.EndsWith("Affected variable t\\n\\n# a.\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void BothTypesNeedOptions()
    {
        var binding = Question().Question.BindOutcome(
            Formula.Bernoulli("passed").On(Formula.Intercept + Tutoring + Prior), Students());

        Assert.Throws<ArgumentNullException>("options", () => binding.Report.ToContent(null!));
        Assert.Throws<ArgumentNullException>("options", () => binding.DataReport.ToContent(null!));
    }

    private static RegressionSpec Bind(TermSet terms) => Formula.Bernoulli("passed").On(terms).Bind(Students());

    private static DataFrame Students() => [
        Series.Create([0, 1, 0, 1], name: "tutoring"),
        Series.Create([0, 0, 1, 1], name: "prior"),
        Series.Create([0, 1, 1, 0], name: "practice"),
        Series.Create([0, 1, 1, 1], name: "passed"),
        Series.Create([1, 0, 0, 1], name: "reply")
    ];

    /// <summary>The graph of tutoring from the README.</summary>
    private static (TotalEffectQuestion Question, Dictionary<string, DagVariable> Variables) Question()
    {
        var builder = new DagBuilder();
        var prior = builder.AddObservedVariable("prior");
        var tutoring = builder.AddObservedVariable("tutoring");
        var practice = builder.AddObservedVariable("practice");
        var passed = builder.AddObservedVariable("passed");
        var reply = builder.AddObservedVariable("reply");
        builder.AddArrow(prior, tutoring);
        builder.AddArrow(prior, passed);
        builder.AddArrow(tutoring, practice);
        builder.AddArrow(practice, passed);
        builder.AddArrow(tutoring, passed);
        builder.AddArrow(tutoring, reply);
        builder.AddArrow(passed, reply);
        var graph = builder.Build();
        return (graph.TotalEffect(tutoring, passed), graph.Variables.ToDictionary(variable => variable.Id));
    }
}
