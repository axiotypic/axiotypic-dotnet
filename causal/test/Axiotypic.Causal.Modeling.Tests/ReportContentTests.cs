// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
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
            Passed. The report has no failures.

            Note: TreatmentInteraction: On the Logit scale the treatment main effect uses prior = 0. Include the interaction when predicting at other values. Variables: tutoring, prior.

            Note: ConditionalOddsRatio: The treatment coefficient is a conditional log odds ratio in the fitted coding. Reference values are tutoring = 0, prior = 0. Average predictions to compare probabilities. Variable: tutoring.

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
            Failed. The report has 3 failures.

            Warning: SetMismatch: Reconcile the declared set with the predictor sources. Variables: practice, reply.

            Warning: OutcomeDescendant: Remove this descendant of the outcome. Variable: reply. Path: passed -> reply.

            Warning: OpenedCollider: Remove the inputs that open this path and check the remaining set. Variable: reply. Path: tutoring -> reply <- passed.

            Note: ConditionalOddsRatio: The treatment coefficient is a conditional log odds ratio in the fitted coding. Reference values are tutoring = 0, prior = 0, reply = 0. Average predictions to compare probabilities. Variable: tutoring.

            """, check.ToString(), ignoreLineEndingDifferences: true);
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
        Assert.StartsWith("Passed. The report has no failures.\n", binding.Report.ToString(), StringComparison.Ordinal);
        Assert.Equal(
            """
            Failed. The report has 1 failure.

            Warning: EmptyStratum: Both treatment levels must occur for this combination of baseline inputs. Variable: prior. Source: tutoring. Row: 2.

            """, binding.DataReport.ToString(), ignoreLineEndingDifferences: true);
    }

    [Fact]
    public void APassingBindingHasNoFindings()
    {
        var binding = Question().Question.BindOutcome(
            Formula.Bernoulli("passed").On(Formula.Intercept + Tutoring + Prior), Students());

        Assert.True(binding.DataReport.Passed);
        Assert.Equal("Passed. The report has no failures.\n", binding.DataReport.ToString());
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
            Unverified. The report has no failures and 1 unverified finding.

            Warning: UnverifiedInput (unverified): The sources of 'height' are unknown. Include its inputs in the formula and check it again. Source: height.

            """, unverified.ToString(), ignoreLineEndingDifferences: true);

        var both = question.CheckOutcome(recipe.On(Formula.Intercept + Tutoring).Bind(Students()))
            .WithUnverifiedInput("height").WithUnverifiedInput("age");
        Assert.Equal(ModelResult.Fail, both.Result);
        Assert.StartsWith(
            "Failed. The report has 1 failure and 2 unverified findings.\n\nWarning: OpenBackDoor: ", both.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ASourceIsShownWhenNoVariableHasItsName()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("t");
        var y = builder.Observed("y");
        var question = builder.Arrow(t, y).Build().TotalEffect(t, y);
        // The response is in a column with another name, the predictor `extra` is not in the graph, and a value is missing.
        var design = new DesignMatrixBuilder().Continuous<double>("t", [0, double.NaN]).Continuous<int>("extra", [1, 0]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(Series.Create([1d, 2], name: "score")), Link.Identity);

        Assert.Equal(
            """
            Failed. The report has 3 failures.

            Warning: ResponseMismatch: Map the response to the intended variable. Variable: y. Source: score.

            Warning: UnknownInput: Declare or map this predictor in the graph. Source: extra.

            Warning: MissingValues: Resolve the missing value before comparing outcomes. Variable: t. Row: 1.

            """, question.CheckOutcome(spec).ToString(), ignoreLineEndingDifferences: true);
    }

    [Fact]
    public void EachFindingHasOneCalloutAndTheVerdictAgreesWithTheResult()
    {
        var (question, variables) = Question();
        MainEffect[] inputs = [Tutoring, Prior, Practice, Reply];
        HashSet<ModelResult> results = [];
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
                Agrees(check.Result, check.Diagnostics, check);
            }

            var data = question.BindOutcome(Formula.Bernoulli("passed").On(terms), Students()).DataReport;
            Agrees(data.Passed ? ModelResult.Pass : ModelResult.Fail, data.Diagnostics, data);
        }

        Assert.Equal(Enum.GetValues<ModelResult>(), results.Order());

        static void Agrees(ModelResult result, IReadOnlyList<ModelDiagnostic> findings, IContentSource source)
        {
            var blocks = source.ToContent(ContentOptions.Default).Blocks;
            var verdict = Assert.Single(Assert.IsType<ParagraphBlock>(blocks[0]).Lines).ToString();
            var word = result switch { ModelResult.Pass => "Passed.", ModelResult.Fail => "Failed.", _ => "Unverified." };
            Assert.StartsWith(word, verdict, StringComparison.Ordinal);

            var callouts = blocks.Skip(1).Cast<CalloutBlock>().ToArray();
            Assert.Equal(findings.Select(finding => finding.Severity == ModelSeverity.Advisory ? CalloutKind.Note : CalloutKind.Warning),
                callouts.Select(callout => callout.Kind));
            Assert.All(findings.Zip(callouts), pair =>
            {
                var text = pair.Second.Text.ToString();
                Assert.StartsWith(pair.First.Code.ToString(), text, StringComparison.Ordinal);
                Assert.Contains($": {pair.First.Message}", text, StringComparison.Ordinal);
                Assert.All(pair.First.Variables, variable => Assert.Contains(variable.Id, text, StringComparison.Ordinal));
            });
        }
    }

    [Fact]
    public void MarkdownAndHtmlKeepTheStyleOfEachName()
    {
        var check = Question().Question.CheckOutcome(
            Formula.Gaussian<int>("passed").On(Formula.Intercept + Tutoring).Bind(Students()));

        Assert.Contains("`OpenBackDoor`: ", MarkdownContentWriter.Render(check), StringComparison.Ordinal);
        Assert.Contains("<code>tutoring</code> &lt;- <code>prior</code> -&gt; <code>passed</code>", HtmlContentWriter.Render(check),
            StringComparison.Ordinal);
    }

    [Fact]
    public void ANameCannotStartALine()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("t\n\n# a");
        var y = builder.Observed("y");
        var question = builder.Arrow(t, y).Build().TotalEffect(t, y);
        var design = new DesignMatrixBuilder().Continuous<int>("t\n\n# a", [0, 1]).Continuous<int>("b\u001B[2J\n\n# c", [1, 0]).Build();
        var check = question.CheckOutcome(new RegressionSpec(design, Response.Bernoulli(Series.Create([0, 1], name: "y")), Link.Logit));

        // The first name is in the message of the advisory too, and the second one is only a source.
        var text = check.ToString();
        Assert.Collection(text.Split('\n', StringSplitOptions.RemoveEmptyEntries),
            line => Assert.Equal("Failed. The report has 1 failure.", line),
            line => Assert.StartsWith("Warning: UnknownInput: ", line, StringComparison.Ordinal),
            line => Assert.StartsWith("Note: ConditionalOddsRatio: ", line, StringComparison.Ordinal));
        Assert.Contains(@"Source: b\u001B[2J\n\n# c.", text, StringComparison.Ordinal);
        Assert.Contains(@"Reference values are t\n\n# a = 0.", text, StringComparison.Ordinal);
        Assert.EndsWith("Variable: t\\n\\n# a.\n", text, StringComparison.Ordinal);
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
        var prior = builder.Observed("prior");
        var tutoring = builder.Observed("tutoring");
        var practice = builder.Observed("practice");
        var passed = builder.Observed("passed");
        var reply = builder.Observed("reply");
        var graph = builder.Arrow(prior, tutoring).Arrow(prior, passed).Arrow(tutoring, practice).Arrow(practice, passed)
            .Arrow(tutoring, passed).Arrow(tutoring, reply).Arrow(passed, reply).Build();
        return (graph.TotalEffect(tutoring, passed), graph.Variables.ToDictionary(variable => variable.Id));
    }
}
