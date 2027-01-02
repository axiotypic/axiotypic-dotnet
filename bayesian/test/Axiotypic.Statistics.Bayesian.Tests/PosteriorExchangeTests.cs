// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The C# half of a check that draws saved in one language give the same results in the other.</summary>
/// <remarks>
/// The F# test project starts each test here in a new process, and gives both languages one folder. The files in it are
/// <c>*.posterior</c>, <c>*.bits</c> for results before the save, a <c>*.predictor</c> with its <c>*.means</c>, the plans and the
/// two precision study records.
/// Run alone, each test uses its own folder and does both halves.
/// </remarks>
public sealed class PosteriorExchangeTests
{
    private const string FolderVariable = "AXIOTYPIC_POSTERIOR_EXCHANGE";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Save() => InFolder(folder =>
    {
        SaveAll(folder);
        Assert.Equal(27, Directory.GetFiles(folder).Length);
    });

    [Fact]
    public void Load() => InFolder(folder =>
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is null)
        {
            SaveAll(folder);
        }

        PopulationPredictionTests.CheckPlan(folder);
        StudyPrecisionExchange.Check(folder);
        Check<Posterior>("process", draws => PredictCurve(DeclareProcess(), draws));
        Check<Posterior>("scored", Scores);
        Check<PriorDraws>("prior", Results);
        Check<UpdatedPosterior>("weighted", Results);
        Check<ResampledPosterior>("moved", Results);
        Check<ImportedPosterior>("imported", Results);
        Check<UpdatedPosterior>("continued", Results);
        Check<Posterior>("hierarchical", draws => PredictSchools(DeclareSchools(), draws));
        Check<Posterior>("trend", draws => PredictTrend(DeclareTrend(), draws));
        using (var file = File.OpenRead(Path.Combine(folder, "schools.predictor")))
        {
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, "schools.means")), Means(RegressionPredictor.Load(file)));
        }

        void Check<TDraws>(string name, Func<TDraws, byte[]> results) where TDraws : ParameterDraws
        {
            using var file = File.OpenRead(Path.Combine(folder, name + ".posterior"));
            var draws = ParameterDraws.Load<TDraws>(file);
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), results(draws));
        }
    });

    private static void SaveAll(string folder)
    {
        PopulationPredictionTests.SavePlan(folder);
        StudyPrecisionExchange.Save(folder);
        var process = DeclareProcess();
        var fit = Fit(process);
        SaveDraws("process", fit, draws => PredictCurve(process, draws));
        SaveDraws("scored", fit.WithLogLikelihoods(process.LogLikelihood(fit, "y", Token)), Scores);
        SaveDraws("prior", process.SamplePrior(30, 4, Token), Results);

        // One draw has no weight, so it has no value for the new parameter.
        var weighted = fit.Reweight(draw => draw is { Chain: 0, Draw: 0 } ? double.NegativeInfinity : draw["length"],
            cancellationToken: Token);
        var batch = weighted.BeginUpdate();
        batch.RetainAll();
        var added = batch.Parameter("added", new Normal(0, batch.Fitted("length")));
        batch.Observe("z", new Normal(added, 1), [0.3]);
        var updated = batch.Update(2, cancellationToken: Token);
        SaveDraws("weighted", updated, Results);
        SaveDraws("moved", batch.ResampleAndMove(updated, 1, 0.2, cancellationToken: Token), Results);

        using (var netmc = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "netmc", "weighted.json")))
        {
            var imported = ImportedPosterior.FromNetMC(netmc, PhiloxStreams.Scheme);
            SaveDraws("imported", imported, Results);
            SaveDraws("continued", imported.Reweight(draw => draw["p"], cancellationToken: Token), Results);
        }

        var schools = DeclareSchools();
        var schoolDraws = Fit(schools);
        SaveDraws("hierarchical", schoolDraws, draws => PredictSchools(schools, draws));
        var predictor = schools.Compile().ToPredictor(schoolDraws, "successes", cancellationToken: Token);
        File.WriteAllBytes(Path.Combine(folder, "schools.means"), Means(predictor));
        using (var file = File.Create(Path.Combine(folder, "schools.predictor")))
        {
            predictor.Save(file);
        }

        var trend = DeclareTrend();
        SaveDraws("trend", Fit(trend), draws => PredictTrend(trend, draws));

        void SaveDraws<TDraws>(string name, TDraws draws, Func<TDraws, byte[]> results) where TDraws : ParameterDraws
        {
            using (var file = File.Create(Path.Combine(folder, name + ".posterior")))
            {
                draws.Save(file);
            }

            File.WriteAllBytes(Path.Combine(folder, name + ".bits"), results(draws));
        }
    }

    // The reader declares each model again. It shares no objects with the one that made the draws.
    private static Model DeclareProcess()
    {
        var process = new Model();
        process.ObserveGaussianProcess("y", [-1, 0, 0.5, 2], [0.2, -0.3, 0.1, 0.8],
            process.Parameter("length", new HalfNormal(1)),
            process.Parameter("variance", new HalfNormal(1)), process.Parameter("noise", new HalfNormal(0.5)));
        return process;
    }

    private static Model DeclareSchools()
    {
        var age = Series.Create([-1d, -1, 0, 1, 1, 0], name: "age");
        var school = Series.Create(["B", "A", "C", "B", "C", "A"], name: "school",
            categories: new CategorySet<string>(["C", "A", "B"], ordered: true));
        var line = Intercept + age;
        var spec = Binomial(Series.Create([3, 4, 5, 7, 8, 5], name: "successes"), 10).On(line + (line | school));
        var hierarchical = new Model();
        var beta = hierarchical.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var effects = hierarchical.GroupEffects("school", spec.Varying[0],
            GaussianGroupPrior.Correlated([new HalfNormal(1), new HalfNormal(0.5)], CorrelationPrior.Lkj(2)));
        hierarchical.Observe("successes", spec, beta, varying: [effects]);
        return hierarchical;
    }

    private static Model DeclareTrend()
    {
        var model = new Model();
        var height = model.Parameter("height", new HalfNormal(1));
        var trend = model.ApproximateGaussianProcess("trend", [2.0, 0, 2, -1], new HilbertSpaceBasis(1, 4, 9),
            model.Parameter("length", new LogNormal(0, 0.25)), height * height);
        model.Observe("y", new Normal(trend.Values, 0.5), [0.8, -0.3, 0.6, 0.2]);
        model.Deterministic("grid", trend.At([0.25, 3]));
        return model;
    }

    private static Posterior Fit(Model model) =>
        model.Sample(new NutsOptions(7) { Chains = 2, Warmup = 30, Draws = 20 }, cancellationToken: Token);

    // The draws, then an update, a selection and a simulation from them. The F# half does the same steps.
    private static byte[] Results(ParameterDraws draws)
    {
        var first = draws.Variables[0].Name;
        var updated = draws.Reweight(draw => 0.1 * draw[first], cancellationToken: Token);
        var batch = updated.BeginUpdate();
        batch.Outcome("next", new Normal(batch.Fitted(first), 1), 1);
        return [.. Bits(draws), .. Bits(updated), .. Bits(updated.Resample(cancellationToken: Token)),
            .. Bits(batch.Simulate(updated, 71, Token))];
    }

    private static byte[] Scores(Posterior draws)
    {
        var score = draws.LogLikelihood("y").Loo(Token);
        return [.. BitConverter.GetBytes(score.Elpd), .. BitConverter.GetBytes(score.EffectiveParameters)];
    }

    private static byte[] PredictCurve(Model model, ParameterDraws draws) =>
    [
        .. Results(draws),
        .. Bits(model.PredictGaussianProcess("y", draws, [0.25, 3], seed: 5, cancellationToken: Token)),
    ];

    // The training rows from the model, then new rows in another order and without one of the schools.
    private static byte[] PredictSchools(Model model, ParameterDraws draws)
    {
        var schema = draws["beta"].Schema!;
        ReadOnlyDataFrame rows = [ReadOnlySeries.Create([2, -1, 0.5], name: "age")];
        var design = schema.Transform(rows);
        var effect = draws["school.slope.effect"];
        var varying = effect.EffectSchema!.Transform(rows);
        var schools = ((GroupIndex<string>)draws["school.intercept.effect"].Dimension!.Groups!).Map(["B", "C", "B"]);
        var batch = draws.BeginUpdate();
        var slope = Functions.ByRow(schools, batch.Fitted("school.slope.effect"));
        batch.Deterministic("eta", Functions.Dot(design, batch.FittedCoefficients("beta")) +
            Functions.ByRow(schools, batch.Fitted("school.intercept.effect")) +
            (slope * Functions.DesignColumn(varying, effect.EffectColumn!)));
        return [.. Bits(model.PredictExpectedResponse(draws, Token)), .. Bits(model.Simulate(draws, 71, Token)), .. Bits(batch.PredictExpectedResponse(draws, Token))];
    }

    // The average for each row, then its value in every draw, then the limits of an 80% interval.
    private static byte[] Means(RegressionPredictor predictor)
    {
        ReadOnlyDataFrame rows =
            [ReadOnlySeries.Create([2, -1, 0.5], name: "age"), ReadOnlySeries.Create(["B", "C", "B"], name: "school")];
        var draws = predictor.PredictDraws(rows);
        var intervals = predictor.PredictIntervals(rows, level: 0.8);
        double[] values =
            [.. predictor.Predict(rows), .. draws.Row(0), .. draws.Row(1), .. draws.Row(2), .. intervals.Lower, .. intervals.Upper];
        return [.. values.SelectMany(BitConverter.GetBytes)];
    }

    // The curve from the model, from the coefficients alone, and in an update.
    private static byte[] PredictTrend(Model model, ParameterDraws draws)
    {
        var batch = draws.BeginUpdate();
        batch.Deterministic("rebuilt", batch.FittedCurve("trend", [4.5, -2, 4.5]).Values);
        return [.. Results(draws), .. Bits(model.PredictExpectedResponse(draws, Token)),
            .. Bits(draws.PredictCurve("trend", [0.25, 3], Token)), .. Bits(batch.PredictExpectedResponse(draws, Token))];
    }

    private static byte[] Bits(DrawSet draws) =>
    [
        .. draws.Weights().SelectMany(BitConverter.GetBytes),
        .. draws.Variables.SelectMany(variable => Enumerable.Range(0, variable.Length).SelectMany(variable.Draws))
            .SelectMany(BitConverter.GetBytes),
        .. draws.Variables.SelectMany(variable =>
        {
            var interval = variable.ShortestInterval(0.5, 0);
            return new[] { interval.Lower, interval.Upper, interval.CoveredMass };
        }).SelectMany(BitConverter.GetBytes),
    ];

    private static void InFolder(Action<string> test)
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is { } shared)
        {
            test(shared);
            return;
        }

        var folder = Directory.CreateTempSubdirectory("axiotypic-posterior-");
        try
        {
            test(folder.FullName);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
