// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Modeling;
using Axiotypic.Modeling.Plans;
using Axiotypic.Numerics.RandomNumbers;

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
    public void AReplayFromAFileGivesTheSameNumbers()
    {
        var original = Run(ReplicationStudy.Original, ReplicationStudy.OriginalRequest);
        var replay = Run(ReplicationStudy.Original, RunRequest.Replay(original));
        Assert.True(replay.Request.IsReplay);
        var comparison = ReplayComparison.Compare(original, replay);
        Assert.True(comparison.IsSameEnvironment);

        // Only the first method runs here, so the second leaves the whole open.
        Assert.Equal((ReplayResult.Match, ReplayResult.Inconclusive, ReplayResult.Inconclusive),
            (comparison.Methods[0].Result, comparison.Methods[1].Result, comparison.Result));
        Assert.Equal(0, comparison.Methods[0].Effects[0].LargestDifference);
    }

    [Fact]
    public void TwoSavedRecordsGiveTheChangeWithoutTheRows()
    {
        // The settings come from the plan, and the numbers from the files alone. The standard errors are in the test above.
        // The interval of the change has the rounded values in docs/statistical-replication.md.
        var original = Run(ReplicationStudy.Original, ReplicationStudy.OriginalRequest);
        var replication = Run(ReplicationStudy.Replication, ReplicationStudy.ReplicationRequest);
        Assert.Equal(RunStatus.Partial, original.Status);
        Assert.NotEqual(original.ObservedCellFingerprint, replication.ObservedCellFingerprint);

        var (first, second) = (original.Effect(ReplicationStudy.Wald, ReplicationStudy.Effect), replication.Effect(ReplicationStudy.Wald, ReplicationStudy.Effect));
        Assert.Equal((-0.452, 2.930), (Math.Round(first.Lower, 3), Math.Round(first.Upper, 3)));
        Assert.Equal((0.345, 1.927), (Math.Round(second.Lower, 3), Math.Round(second.Upper, 3)));
        var change = second.Estimate - first.Estimate;
        var margin = 1.959963984540054 * double.Hypot(StandardError(first), StandardError(second));
        Assert.Equal((-0.103, -1.970, 1.764), (Math.Round(change, 3), Math.Round(change - margin, 3), Math.Round(change + margin, 3)));

        static double StandardError(ReportedEffect effect) => effect.Details.TryGetNumber("standardError", out var error) ? error : double.NaN;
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

    /// <summary>
    /// Compares the check with exact arithmetic. The numbers are whole, so rounding does not decide which answer is right.
    /// </summary>
    /// <param name="origin">The size of the numbers. They differ by a few steps of one.</param>
    /// <param name="factor">In some designs, a column is almost this many times another.</param>
    /// <param name="center">The center of each number in the plan.</param>
    [Theory]
    [InlineData(2000, 3, 0)]
    [InlineData(1_000_000, 3, 0)]
    [InlineData(0, 1_000_000, 0)]
    [InlineData(1_766_000_000, 3, 1_766_000_000)]
    public void TheCheckAgreesWithExactArithmetic(long origin, long factor, double center)
    {
        var random = new Philox(5);
        var (supported, unsupported, refused, accepted) = (0, 0, 0, 0);
        for (var example = 0; example < 1000; example++)
        {
            // Each column after the first is free, a copy with an offset, or a multiple of the first, or almost one.
            var kinds = Enumerable.Range(1, random.NextInt32(1, 4)).Select(column => (Kind: random.NextInt32(3), From: random.NextInt32(column))).ToArray();
            var names = Enumerable.Range(0, kinds.Length + 1).Select(column => $"x{column}").ToArray();
            var rows = Enumerable.Range(0, random.NextInt32(2, 6)).Select(_ => Row()).ToArray();

            // Half of the first profiles do not keep to the pattern of the columns.
            var (first, second) = (Row(), Row());
            if (random.NextInt32(2) == 0)
            {
                first = [1, .. first.Skip(1).Select(value => value + random.NextInt32(-3, 4))];
            }

            var difference = first.Zip(second, (left, right) => left - right).ToArray();
            if (difference.All(value => value == 0))
            {
                continue;
            }

            var frame = DataFrame.Create([
                Series.Create(rows.Select((_, row) => $"r{row}").ToArray(), name: "cell"),
                Series.Create(rows.Select(_ => 1).ToArray(), name: "successes"), Series.Create(rows.Select(_ => 2).ToArray(), name: "trials"),
                .. names.Select((name, column) => (Series)Series.Create(rows.Select(row => (double)row[column + 1]).ToArray(), name: name))]);
            var terms = names.Skip(1).Aggregate(Formula.Intercept + Number(names[0]), (sum, name) => sum + Number(name));
            var plan = names.Aggregate(AnalysisPlan.Create("p", Formula.Binomial("successes", "trials").On(terms)), (plan, name) => plan.WithUnit(name, "1"))
                .WithSample(SampleRule.RequireComplete("cell"))
                .WithEstimand(Estimand.LogOddsRatio("e", At(first), At(second)).AllowExtrapolation());
            var data = names.Aggregate(StudyData.FromFrame("s", "v1", frame), (data, name) => data.WithUnit(name, "1"));
            var actual = plan.Check(data, RunRequest.Original(1)).IsValid;
            if (Rank(rows) == Rank([.. rows, difference]))
            {
                supported++;
                refused += actual ? 0 : 1;
            }
            else
            {
                unsupported++;
                accepted += actual ? 1 : 0;
            }

            // The first number is the intercept.
            long[] Row()
            {
                var row = new long[kinds.Length + 2];
                (row[0], row[1]) = (1, origin + random.NextInt32(-3, 4));
                for (var column = 0; column < kinds.Length; column++)
                {
                    var (kind, from) = kinds[column];
                    row[column + 2] = kind switch
                    {
                        0 => origin + random.NextInt32(-3, 4),
                        1 => row[from + 1] + 2,
                        _ => origin + (factor * (row[1] - origin)) + (factor == 3 ? 0 : random.NextInt32(-3, 4)),
                    };
                }

                return row;
            }

            Profile At(long[] row) => names.Select((name, column) => (Name: name, Value: (double)row[column + 1]))
                .Aggregate(Modeling.Profile.Empty, (profile, item) => profile.With(item.Name, item.Value));
        }

        // Two or three hundred of each answer show whether the rule leans one way.
        Assert.True(supported > 200 && unsupported > 200, $"{supported} supported, {unsupported} not.");
        Assert.True(refused == 0 && accepted <= unsupported / 200, $"Refused {refused} of {supported}, and accepted {accepted} of {unsupported}.");

        MainEffect Number(string name) => Formula.Continuous<double>(name, Center.At(center));
    }

    // The rank of a matrix of whole numbers, without rounding.
    private static int Rank(long[][] matrix)
    {
        var rows = Array.ConvertAll(matrix, row => Array.ConvertAll(row, value => (BigInteger)value));
        var rank = 0;
        for (var column = 0; column < rows[0].Length && rank < rows.Length; column++)
        {
            var pivot = Array.FindIndex(rows, rank, row => !row[column].IsZero);
            if (pivot < 0)
            {
                continue;
            }

            (rows[rank], rows[pivot]) = (rows[pivot], rows[rank]);
            var top = rows[rank++];
            foreach (var row in rows.Skip(rank))
            {
                var factor = row[column];
                for (var j = 0; j < row.Length; j++)
                {
                    row[j] = (row[j] * top[column]) - (top[j] * factor);
                }
            }
        }

        return rank;
    }

    private static RunRecord Run(ReplicationStudy.Cell[] cells, RunRequest request)
    {
        var bound = ReplicationStudy.Plan().Bind(ReplicationStudy.Data(cells), request);
        var method = bound.Plan.Methods[0];
        Assert.True(method.Settings.TryGetNumber("maxIterations", out var limit) & method.Settings.TryGetNumber("tolerance", out var tolerance) &
            method.Settings.TryGetNumber("level", out var level));
        var fit = GeneralizedLinearModel.FitBinomial(bound.Specification, (int)limit, tolerance).GetFitOrThrow();
        var estimate = fit.Estimate(bound.Resolve(ReplicationStudy.Effect).Contrast)[0];
        var interval = estimate.GetConfidenceInterval(level);
        var run = bound.StartRun();
        run.Record(MethodOutcome.Succeeded(bound, method.Id, [ReportedEffect.Create(ReplicationStudy.Effect, EstimateKind.MaximumLikelihood,
            estimate.Estimate, level, interval.Lower, interval.Upper, MethodValues.Empty.With("standardError", estimate.StandardError))]));

        using var stream = new MemoryStream();
        run.Finish().Save(stream);
        stream.Position = 0;
        return RunRecord.Load(stream);
    }
}
