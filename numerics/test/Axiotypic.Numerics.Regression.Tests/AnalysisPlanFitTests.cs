// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

public sealed class AnalysisPlanFitTests
{
    private static readonly double[] s_steps = [0, 1000, 60_000, 86_400_000];

    [Fact]
    public void ASavedPlanGivesTheReferenceEstimatesInBothStudies()
    {
        // GLM fits in R give these values. bayesian/test/reference holds the script, and
        // bayesian/test/Axiotypic.Bayesian.Tests/ReferenceValues/replication.csv holds the output.
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "study.plan.json"));
        var plan = AnalysisPlan.Load(file);
        var original = Estimate(ReplicationStudy.Original, ReplicationStudy.OriginalRequest);
        var replication = Estimate(ReplicationStudy.Replication, ReplicationStudy.ReplicationRequest);
        Assert.Equal(1.2390774317791506, original.Value, 1e-9);
        Assert.Equal(0.86290404375521956, original.StandardError, 1e-9);
        Assert.Equal(1.1359569146548285, replication.Value, 1e-9);
        Assert.Equal(0.40352676981509022, replication.StandardError, 1e-9);

        // The studies are independent, so their variances add. The interval does not decide whether the studies agree.
        Assert.Equal(-0.10312051712432213, replication.Value - original.Value, 1e-9);
        Assert.Equal(0.95259500454627133, double.Hypot(original.StandardError, replication.StandardError), 1e-9);

        (double Value, double StandardError) Estimate(ReplicationStudy.Cell[] cells, RunRequest request)
        {
            var bound = plan.Bind(ReplicationStudy.Data(cells), request);
            var estimate = GeneralizedLinearModel.FitBinomial(bound.Specification, 50, 1e-9).GetFitOrThrow()
                .Estimate(bound.Resolve(ReplicationStudy.Effect).Contrast)[0];
            return (estimate.Estimate, estimate.StandardError);
        }
    }

    [Fact]
    public void ACoefficientThatTheEstimandDoesNotNeedCanBeMissing()
    {
        // Nobody in C was observed, so its coefficients have no estimate. The A and B rows give the same effect with or
        // without the C rows, because each group has its own intercept and slope.
        var cells = ReplicationStudy.Original.Where(cell => cell.Group != "C").ToArray();
        var request = RunRequest.Original(1).WithExpectedGrid(BinomialGrid.Create(["A", "B"], [8, 10, 12], 10));
        var bound = ReplicationStudy.Plan().Bind(ReplicationStudy.Data(cells), request);
        var rank = DesignRank.Find(bound.Specification.Design);
        Assert.Equal((4, 6), (rank.Rank, bound.Specification.Design.ColumnCount));
        Assert.True(rank.IsEstimable(bound.Resolve(ReplicationStudy.Effect).Contrast));
    }

    /// <summary>
    /// The plan decides with a solution of the equations for the weights, and <see cref="DesignRank"/> with factors of the
    /// design. The two must agree for designs that lack cells, repeat a column, or have large or small units.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void TheCheckAgreesWithTheRankOfTheDesign(int seed)
    {
        var random = new Philox(seed);
        var (supported, unsupported) = (0, 0);
        for (var example = 0; example < 500; example++)
        {
            var cells = Enumerable.Range(0, random.NextInt32(1, 14)).Select(row => new ReplicationStudy.Cell(
                $"r{row}", "ABC".Substring(random.NextInt32(3), 1), 8 + (2 * random.NextInt32(4)), 1, random.NextInt32(5) == 0 ? 0 : 5)).ToArray();
            cells = [.. cells.Select(cell => cell with { Successes = Math.Min(cell.Trials, 1) })];

            // The second number is a multiple of the first in some designs, one step away from it in others, and otherwise
            // free. The size of its unit must not matter. In the last kind it is a time in milliseconds since 1970, and the
            // rows are a second, a minute or a day apart, or all at one time.
            var kind = random.NextInt32(5);
            var origin = kind == 4 ? 1_766_000_000_000 : 0;
            var unit = kind == 4 ? s_steps[random.NextInt32(s_steps.Length)] : Math.Pow(10, random.NextInt32(-9, 10));
            var dose = Array.ConvertAll(cells, cell => origin + (unit * (kind is 0 or 4 ? random.NextInt32(1, 4) : (3 * cell.Age) + (kind == 1 ? random.NextInt32(2) : 0))));
            var frame = ReplicationStudy.Frame(cells);
            frame.Add(Series.Create(dose, name: "dose"));
            var data = StudyData.FromFrame("s", "v1", frame).WithUnit("age", "year").WithUnit("dose", "mg");

            var age = Formula.Continuous<double>("age", Center.At(random.NextInt32(3) == 0 ? 0 : 10));
            var group = Formula.Categorical("group", random.NextInt32(2) == 0 ? Coding.Treatment("A") : Coding.Sum(), ["A", "B", "C"]);
            var amount = Formula.Continuous<double>("dose");
            var terms = random.NextInt32(3) switch { 0 => age + group + amount, 1 => (age * group) + amount, _ => age + (group * amount) };
            var effect = Estimand.LogOddsRatio("e", Profile(random), Profile(random)).AllowExtrapolation();
            if (effect.First.ToString() == effect.Second.ToString())
            {
                continue;
            }

            var plan = AnalysisPlan.Create("p", Formula.Binomial("successes", "trials").On(Formula.Intercept + terms))
                .WithUnit("age", "year").WithUnit("dose", "mg").WithSample(SampleRule.RequireComplete("cell")).WithEstimand(effect);
            var issues = plan.Check(data, RunRequest.Original(1)).Issues;
            if (issues.Any(issue => issue.Code == RunIssueCode.RequiredGroupMissing))
            {
                continue;
            }

            var actual = !issues.Any(issue => issue.Code == RunIssueCode.EstimandUnsupported);
            Assert.Equal(actual, !issues.Any(issue => issue.IsBlocking));

            // Bind the rows with trials without a plan, and ask DesignRank.
            var used = Enumerable.Range(0, cells.Length).Where(row => cells[row].Trials > 0).ToArray();
            var part = ReplicationStudy.Frame([.. used.Select(row => cells[row])]);
            part.Add(Series.Create(used.Select(row => dose[row]).ToArray(), name: "dose"));
            var design = plan.Formula.Bind(part).Design;
            var profiles = design.Schema.Transform(DataFrame.Create(
            [
                Series.Create([Number(effect.First, "age"), Number(effect.Second, "age")], name: "age"),
                Series.Create([Text(effect.First), Text(effect.Second)], name: "group"),
                Series.Create([Number(effect.First, "dose"), Number(effect.Second, "dose")], name: "dose"),
            ]));
            var expected = DesignRank.Find(design).IsEstimable(Contrast.Difference(profiles, 0, 1, "e"));
            Assert.True(expected == actual, $"Example {example}: the rank says {expected}, and the check says {actual}.");
            _ = expected ? supported++ : unsupported++;

            Profile Profile(Philox source) => Modeling.Profile.Empty.With("age", 8d + (2 * source.NextInt32(4)))
                .With("group", "ABC".Substring(source.NextInt32(3), 1)).With("dose", origin + (unit * source.NextInt32(1, 4)));
        }

        // Each answer must be common, or the comparison would show little.
        Assert.True(supported > 50 && unsupported > 50, $"{supported} supported, {unsupported} not.");

        static double Number(Profile profile, string name) => profile.TryGetValue<double>(name, out var value) ? value : double.NaN;
        static string Text(Profile profile) => profile.TryGetValue<string>("group", out var value) ? value : "";
    }
}
