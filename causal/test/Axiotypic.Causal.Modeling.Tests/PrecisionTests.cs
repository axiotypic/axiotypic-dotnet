// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Testing;

namespace Axiotypic.Causal.Modeling;

/// <summary>Checks the advice on precision against a published catalog and two independent calculations.</summary>
public sealed class PrecisionTests
{
    private static readonly MainEffect Tutoring = Formula.Continuous<int>("tutoring");
    private static readonly MainEffect Offered = Formula.Continuous<int>("offered");

    /// <summary>Gets the name of each graph from the catalog of good and bad controls.</summary>
    public static TheoryData<string> Controls =>
        [.. ReferenceGraphs.File.Graphs.Where(graph => graph.Control is not null).Select(graph => graph.Name)];

    /// <summary>Gets the name of each graph in the file.</summary>
    public static TheoryData<string> Names => [.. ReferenceGraphs.File.Graphs.Select(graph => graph.Name)];

    [Theory]
    [MemberData(nameof(Controls))]
    public void TheAdviceMatchesTheCatalogOfGoodAndBadControls(string name)
    {
        // Cinelli, Forney and Pearl (2022), https://doi.org/10.1177/00491241221099552, comment on the precision of these
        // models. In Model 15 they add W to a model that already has Z.
        var (alone, with) = name switch
        {
            "controlsModel8" or "controlsModel13" => ("PrecisionGain Z", ""),
            "controlsModel9" or "controlsModel14" => ("", "PrecisionCost Z"),
            "controlsModel15" => ("", "PrecisionCost Z, PrecisionGain W"),
            _ => ("", ""),
        };
        var graph = ReferenceGraphs.Find(name).Graph;
        var question = Ask(graph, "X", "Y");

        Assert.Equal(alone, Advice(question.CheckOutcome(Gaussian("Y", "X"))));
        Assert.Equal(with, Advice(question.CheckOutcome(Gaussian("Y", "X", "Z"))));
    }

    [Fact]
    public void AnInputThatTheSetNeedsGetsNoAdvice()
    {
        var needed = Ask(Graph("U Z T Y", "U", ("U", "Z"), ("Z", "T"), ("T", "Y"), ("U", "Y")), "T", "Y");
        var check = needed.CheckOutcome(Gaussian("Y", "T", "Z"));
        Assert.True(check.Passed);
        Assert.Empty(check.Diagnostics);
        Assert.False(needed.CheckOutcome(Gaussian("Y", "T")).Passed);

        // The same input acts only through the treatment here, and the set does not need it.
        var chain = Ask(Graph("Z T Y", "", ("Z", "T"), ("T", "Y")), "T", "Y");
        Assert.Equal("PrecisionCost Z", Advice(chain.CheckOutcome(Gaussian("Y", "T", "Z"))));
        Assert.Empty(chain.CheckOutcome(Gaussian("Y", "T")).Diagnostics);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void FollowingTheAdviceLowersTheVarianceOnEveryGraphOfFiveOrderedNodes()
    {
        // A specification does not depend on the graph, so each one serves all the graphs.
        Dictionary<(int Outcome, int Inputs), RegressionSpec> specifications = [];
        var costs = 0;
        var gains = 0;
        foreach (var (number, graph) in GraphRecord.FiveNodeGraphs())
        {
            var (cost, gain) = CheckEveryValidSet(graph, $"Graph {number}", specifications);
            costs += cost;
            gains += gain;
        }

        // A trial outside this repository found the same numbers, for questions in which the treatment reaches the outcome.
        Assert.Equal((10_256, 7_753), (costs, gains));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void FollowingTheAdviceLowersTheVarianceOnEveryReferenceGraph(string name)
    {
        // Many of these graphs have latent variables, which no advice can name.
        CheckEveryValidSet(ReferenceGraphs.Find(name).Graph, name, []);
    }

    [Fact]
    public void OnlyAGaussianOutcomeWithoutATreatmentInteractionGetsAdvice()
    {
        var question = Lottery();
        var frame = Students();
        TermSet additive = Formula.Intercept + Tutoring + Offered;
        Assert.Equal("PrecisionCost offered, PrecisionGain prior",
            Advice(question.CheckOutcome(Formula.Gaussian<int>("score").On(additive).Bind(frame))));

        RegressionFormula[] others =
        [
            Formula.Bernoulli("score").On(additive),
            Formula.Poisson("score").On(additive),
            Formula.Gaussian<int>("score").On(Formula.Intercept + Tutoring * Offered),
            Formula.Gaussian<int>("score").On(Formula.Intercept + Offered * Tutoring),
        ];
        foreach (var formula in others)
        {
            var check = question.CheckOutcome(formula.Bind(frame));
            Assert.True(check.Passed);
            Assert.Equal("", Advice(check));
        }
    }

    [Fact]
    public void AModelWithoutAnInterceptGetsNoAdvice()
    {
        // T and W are independent, each 0 or 1 with equal chance, and Y = T + W / 10 + noise of variance 1. With an
        // intercept, adding W lowers the variance of the coefficient of T, times the number of rows, from 401 / 100 to 4.
        // Without one, the columns of T and W are no longer orthogonal, and adding W raises it from 401 / 200 to 8 / 3.
        var question = Ask(Graph("T W Y", "", ("T", "Y"), ("W", "Y")), "T", "Y");
        var treatment = Formula.Continuous<double>("T");
        Assert.Equal("PrecisionGain W", Checked(Formula.Intercept + treatment));
        Assert.Equal("", Checked(treatment));

        // The first rule needs an intercept too. If the mean of Y is not 0, Z can stand in for the one that is missing.
        question = Ask(Graph("Z T Y", "", ("Z", "T"), ("T", "Y")), "T", "Y");
        var input = Formula.Continuous<double>("Z");
        Assert.Equal("PrecisionCost Z", Checked(Formula.Intercept + treatment + input));
        Assert.Equal("", Checked(treatment + input));

        // Indicators for both levels add up to a column of ones, but the check does not look for such a combination.
        Assert.Equal("", Checked(treatment + Formula.Categorical("Z", Coding.Indicators(), [0d, 1])));

        string Checked(TermSet terms)
        {
            var check = question.CheckOutcome(Formula.Gaussian("Y").On(terms).Bind(Frame("Y", "T", "Z")));
            Assert.True(check.Passed);
            return Advice(check);
        }
    }

    [Fact]
    public void AnInputWithSeveralColumnsLeavesTheModelWithoutAdvice()
    {
        // U is latent and is -1 with chance 2 / 3, or else 2. Each noise is -1 or 1 with equal chance. A = U + noise,
        // Z = A + noise, T = Z / 10 + noise and Y = T + U + noise. Z then has the six values below. Both A * Z and a factor
        // of Z help to predict U. Removing Z raises the variance of the coefficient of T, times the number of rows, from
        // 57 / 35 with the product, or from 1 with the factor, to 500 / 303. With linear terms alone it falls from 5 / 3.
        var question = Ask(Graph("U A Z T Y", "U", ("U", "A"), ("A", "Z"), ("Z", "T"), ("T", "Y"), ("U", "Y")), "T", "Y");
        DataFrame frame = [
            Series.Create([-2, -2, 1, 1, 1, 3], name: "A"),
            Series.Create([-3, -1, 0, 1, 2, 4], name: "Z"),
            Series.Create([0, 1, 2, 0, 1, 2], name: "T"),
            Series.Create([1d, 2, 4, 3, 5, 6], name: "Y")
        ];
        var (a, z, t) = (Formula.Continuous<int>("A"), Formula.Continuous<int>("Z"), Formula.Continuous<int>("T"));
        Assert.Equal("PrecisionCost Z", Checked(Formula.Intercept + t + a + z));

        TermSet[] others =
        [
            Formula.Intercept + t + a * z,
            Formula.Intercept + t + a + Formula.Categorical("Z", levels: [-3, -1, 0, 1, 2, 4]),
            // The columns of another input matter as much as those of the input that the advice would name.
            Formula.Intercept + t + Formula.Categorical("A", levels: [-2, 1, 3]) + z,
            // A treatment with three levels has two coefficients.
            Formula.Intercept + Formula.Categorical("T", levels: [0, 1, 2]) + a + z,
        ];
        foreach (var terms in others)
        {
            Assert.Equal("", Checked(terms));
        }

        string Checked(TermSet terms)
        {
            var check = question.CheckOutcome(Formula.Gaussian("Y").On(terms).Bind(frame));
            Assert.True(check.Passed);
            return Advice(check);
        }
    }

    [Fact]
    public void AFactorOfTwoLevelsCountsAsOneLinearTerm()
    {
        var question = Lottery();
        foreach (var coding in new[] { null, Coding.Sum() })
        {
            var terms = Formula.Intercept + Formula.Categorical("tutoring", coding, [0, 1])
                + Formula.Categorical("offered", coding, [0, 1]);
            var check = question.CheckOutcome(Formula.Gaussian<int>("score").On(terms).Bind(Students()));
            Assert.Equal("PrecisionCost offered, PrecisionGain prior", Advice(check));

            // The check cannot see how the reader would add the variable, and a factor of several levels can do harm.
            Assert.Contains("one linear term", check.Diagnostics[1].Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData(ModelCode.PrecisionCost)]
    [InlineData(ModelCode.PrecisionGain)]
    public void TheAdviceTakesMemoryInProportionToTheGraph(ModelCode? code)
    {
        // Four times as many variables would take about sixteen times the memory with a separate search for each.
        int count = code is null ? 500 : 100;
        var (small, large) = (Allocated(count), Allocated(4 * count));
        Assert.True(large < 8 * small, $"{count} variables took {small} bytes and {4 * count} took {large}.");

        long Allocated(int count)
        {
            var builder = new DagBuilder();
            var t = builder.AddObservedVariable("T");
            var y = builder.AddObservedVariable("Y");
            var names = Enumerable.Range(0, count).Select(i => $"V{i}").ToArray();
            foreach (var name in names)
            {
                var variable = builder.AddObservedVariable(name);
                if (code is not null)
                {
                    builder.AddArrow(variable, code == ModelCode.PrecisionCost ? t : y);
                }
            }

            builder.AddArrow(t, y);
            var question = builder.Build().TotalEffect(t, y);
            var specification = code == ModelCode.PrecisionCost ? Gaussian("Y", ["T", .. names]) : Gaussian("Y", "T");
            var check = question.CheckOutcome(specification);
            Assert.Equal(code is null ? 0 : count, check.Diagnostics.Count);
            Assert.All(check.Diagnostics, finding => Assert.Equal(code, finding.Code));
            return AllocationCounter.Allocated(() => question.CheckOutcome(specification));
        }
    }

    [Fact]
    public void AReportThatFailsOrIsUnverifiedGivesNoAdvice()
    {
        var question = Lottery();
        var recipe = Formula.Gaussian<int>("score").On(Formula.Intercept + Tutoring + Offered);
        var passing = question.CheckOutcome(recipe.Bind(Students()));
        Assert.True(passing.Passed);
        Assert.Equal("PrecisionCost offered, PrecisionGain prior", Advice(passing));

        // The set is valid in each case, so only the other finding can hold the advice back.
        var mismatch = question.AdjustFor().CheckOutcome(recipe.Bind(Students()));
        Assert.Equal((ModelResult.Fail, ""), (mismatch.Result, Advice(mismatch)));

        var incomplete = Students();
        incomplete["score"] = Series.Create([1, double.NaN, 3, 4]);
        var missing = question.CheckOutcome(
            Formula.Gaussian("score").On(Formula.Intercept + Tutoring + Offered).Bind(incomplete));
        Assert.Equal((ModelResult.Fail, ""), (missing.Result, Advice(missing)));

        var design = recipe.Bind(Students()).Design;
        var unnamed = question.CheckOutcome(new RegressionSpec(design, Response.Gaussian([1d, 2, 3, 4]), Link.Identity));
        Assert.Equal((ModelResult.Unverified, ""), (unnamed.Result, Advice(unnamed)));

        // An input from outside the specification also belongs to the set, so the earlier advice no longer holds.
        var extended = passing.WithUnverifiedInput("extra");
        Assert.Equal((ModelResult.Unverified, ""), (extended.Result, Advice(extended)));
        Assert.Equal(ModelCode.UnverifiedInput, Assert.Single(extended.Diagnostics).Code);
        Assert.Equal("PrecisionCost offered, PrecisionGain prior", Advice(passing));
    }

    [Fact]
    public void AdviceKeepsThePlanAndNamesTheSourceOfAnInput()
    {
        var question = Lottery();
        var students = Students();
        students.Add(Series.Create([0, 0, 1, 1], name: "ticket"));
        var names = VariableMap.Create().Map(question.Graph.Variables.Single(v => v.Id == "offered"), "ticket");
        var recipe = Formula.Gaussian<int>("score").On(Formula.Intercept + Tutoring + Formula.Continuous<int>("ticket"));
        var binding = question.BindOutcome(recipe, students, names);

        Assert.True(binding.TryGetPlan(out _));
        Assert.True(binding.DataReport.Passed);
        Assert.Equal("PrecisionCost offered, PrecisionGain prior", Advice(binding.Report));
        Assert.Equal(["ticket", null], binding.Report.Diagnostics.Select(finding => finding.SourceName));
    }

    [Fact]
    public void AnotherCheckCatchesTwoChangesThatAreRightOnlyOneAtATime()
    {
        // Model 15 is X -> Z -> W <- U -> Y with X -> Y. Z closes the path that W opens.
        var question = Ask(ReferenceGraphs.Find("controlsModel15").Graph, "X", "Y");
        Assert.Equal("PrecisionCost Z, PrecisionGain W", Advice(question.CheckOutcome(Gaussian("Y", "X", "Z"))));
        Assert.Equal((true, ""), Changed("X"));
        Assert.Equal((true, ""), Changed("X", "Z", "W"));
        Assert.Equal((false, ""), Changed("X", "W"));

        (bool Passed, string Advice) Changed(params string[] inputs)
        {
            var check = question.CheckOutcome(Gaussian("Y", inputs));
            return (check.Passed, Advice(check));
        }
    }

    [Fact]
    public void AModelWithoutAdviceCanStillHaveAMorePreciseSet()
    {
        // The rules look at one change at a time. In X -> Z -> W <- U -> Y with X -> Y, Z alone does not help the model of Y
        // on X, and W alone opens a path.
        var graph = ReferenceGraphs.Find("controlsModel15").Graph;
        var question = Ask(graph, "X", "Y");
        Assert.Empty(question.CheckOutcome(Gaussian("Y", "X")).Diagnostics);
        Assert.Null(question.OptimalAdjustmentSet().Formula);

        // Both arrows from U have coefficient 3 and the others have 1. The noise in Z has variance 9 and the others have 1.
        // The variance of Y given X is 3 * 3 + 1 = 10, and the variance of X is 1. Given Z and W, the variance of U falls to
        // 1 / 10 and that of X to 9 / 10, so the ratio is (9 / 10 + 1) / (9 / 10) = 19 / 9.
        var model = new LinearOracle(graph, [.. graph.Arrows.Select(arrow => arrow.From == "U" ? 3 : 1)],
            [.. graph.Variables.Select(variable => variable.Name == "Z" ? 9 : 1)]);
        var (x, y) = (graph.IndexOf("X"), graph.IndexOf("Y"));
        var alone = model.CoefficientVariance(x, y, 0);
        var both = model.CoefficientVariance(x, y, graph.SetOf(["Z", "W"]));
        Assert.Equal(10 * alone.Denominator, alone.Numerator);
        Assert.Equal(19 * both.Denominator, 9 * both.Numerator);
    }

    [Fact]
    public void ATreatmentThatCannotAffectTheOutcomeCanGetAdviceButNoOptimalSet()
    {
        var question = Ask(Graph("T W Y", "", ("W", "Y")), "T", "Y");
        var check = question.CheckOutcome(Gaussian("Y", "T"));
        Assert.True(check.Passed);
        Assert.Equal([ModelCode.NoCausalPath, ModelCode.PrecisionGain], check.Diagnostics.Select(finding => finding.Code));
        Assert.Null(question.OptimalAdjustmentSet().Formula);
    }

    private static (int Costs, int Gains) CheckEveryValidSet(GraphRecord graph, string description,
        Dictionary<(int Outcome, int Inputs), RegressionSpec> specifications)
    {
        var paths = new PathOracle(graph);
        var models = LinearOracle.Choices(graph);
        var dag = Build(graph);
        var (costs, gains) = (0, 0);
        foreach (var t in GraphRecord.Members(graph.Observed))
        {
            foreach (var y in GraphRecord.Members(graph.Observed & ~(1 << t)))
            {
                var question = dag.TotalEffect(dag.Variables[t], dag.Variables[y]);
                var others = graph.Observed & ~(1 << t) & ~(1 << y);
                var isCausal = (paths.DescendantsAndSelf(t) & (1 << y)) != 0;
                foreach (var set in GraphRecord.Subsets(others).Where(set => paths.IsValidAdjustment(t, y, set)))
                {
                    var inputs = set | (1 << t);
                    if (!specifications.TryGetValue((y, inputs), out var specification))
                    {
                        specification = Gaussian(graph.Variables[y].Name,
                            [.. GraphRecord.Members(inputs).Select(i => graph.Variables[i].Name)]);
                        specifications.Add((y, inputs), specification);
                    }

                    // These are the two rules, applied to every path.
                    var cost = GraphRecord.Members(set).Where(z => paths.AreSeparated(z, y, inputs & ~(1 << z))
                        && !paths.AreSeparated(z, t, set & ~(1 << z))).ToArray();
                    var gain = GraphRecord.Members(others & ~set).Where(w => paths.IsValidAdjustment(t, y, set | (1 << w))
                        && paths.AreSeparated(w, t, set) && !paths.AreSeparated(w, y, inputs)).ToArray();
                    var expected = cost.Select(i => (i, Code: ModelCode.PrecisionCost))
                        .Concat(gain.Select(i => (i, Code: ModelCode.PrecisionGain))).OrderBy(item => item.i)
                        .Select(item => $"{item.Code} {graph.Variables[item.i].Name}");
                    var where = $"{description}, {t} to {y} given {graph.Describe(set)} in {graph}.";
                    var check = question.CheckOutcome(specification);
                    Assert.True(check.Passed, where);
                    Assert.True(string.Join(", ", expected) == Advice(check), $"Wrong advice, {where}");

                    foreach (var changed in cost.Select(z => set & ~(1 << z)).Concat(gain.Select(w => set | (1 << w))))
                    {
                        Assert.True(paths.IsValidAdjustment(t, y, changed), $"{graph.Describe(changed)} is not valid, {where}");
                        foreach (var model in models)
                        {
                            var before = model.CoefficientVariance(t, y, set);
                            var after = model.CoefficientVariance(t, y, changed);
                            Assert.True(after.Numerator * before.Denominator < before.Numerator * after.Denominator,
                                $"{graph.Describe(changed)} does not lower the variance, {where}");
                        }
                    }

                    if (isCausal)
                    {
                        costs += cost.Length;
                        gains += gain.Length;
                    }
                }
            }
        }

        return (costs, gains);
    }

    /// <summary>Writes the code and the variable of each finding on precision, in the order of the report.</summary>
    private static string Advice(ModelCheck check) => string.Join(", ", check.Diagnostics
        .Where(finding => finding.Code is ModelCode.PrecisionCost or ModelCode.PrecisionGain)
        .Select(finding =>
        {
            Assert.Equal(ModelSeverity.Advisory, finding.Severity);
            return $"{finding.Code} {Assert.Single(finding.Variables).Id}";
        }));

    private static RegressionSpec Gaussian(string outcome, params string[] inputs)
    {
        TermSet terms = Formula.Intercept;
        foreach (var input in inputs)
        {
            terms += Formula.Continuous<double>(input);
        }

        return Formula.Gaussian(outcome).On(terms).Bind(Frame([outcome, .. inputs]));
    }

    // The checks read the names of the columns and not their values.
    private static DataFrame Frame(params string[] names)
    {
        DataFrame frame = [];
        foreach (var name in names)
        {
            frame.Add(Series.Create([0d, 1], name: name));
        }

        return frame;
    }

    /// <summary>A lottery decides who is offered tutoring. Prior attainment affects only the score.</summary>
    private static TotalEffectQuestion Lottery() => Ask(Graph("offered prior tutoring score", "",
        ("offered", "tutoring"), ("prior", "score"), ("tutoring", "score")), "tutoring", "score");

    private static DataFrame Students() => [
        Series.Create([0, 0, 1, 1], name: "offered"),
        Series.Create([0, 1, 0, 1], name: "prior"),
        Series.Create([0, 1, 0, 1], name: "tutoring"),
        Series.Create([0, 1, 1, 0], name: "score")
    ];

    private static TotalEffectQuestion Ask(GraphRecord graph, string treatment, string outcome)
    {
        var dag = Build(graph);
        return dag.TotalEffect(dag.Variables[graph.IndexOf(treatment)], dag.Variables[graph.IndexOf(outcome)]);
    }

    private static Dag Build(GraphRecord graph)
    {
        var builder = new DagBuilder();
        var variables = graph.Variables.ToDictionary(item => item.Name,
            item => item.Latent ? builder.AddLatentVariable(item.Name) : builder.AddObservedVariable(item.Name), StringComparer.Ordinal);
        foreach (var arrow in graph.Arrows)
        {
            builder.AddArrow(variables[arrow.From], variables[arrow.To]);
        }

        return builder.Build();
    }

    private static GraphRecord Graph(string variables, string latent, params (string From, string To)[] arrows) => new(
        [.. variables.Split(' ').Select(name => new VariableRecord(name, Latent: latent.Split(' ').Contains(name)))],
        [.. arrows.Select(arrow => new ArrowRecord(arrow.From, arrow.To))]);
}
