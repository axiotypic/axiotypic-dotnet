// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>One angler's fishing trips and the fish landed on all of them.</summary>
internal sealed record Angler(string Name, double Age, int Trips, int Fish);

internal static class CatchModel
{
    // Points for averaging over one standard normal effect, in steps of 0.1 from -8 to 8.
    private static readonly double[] s_grid = [.. Enumerable.Range(-80, 161).Select(i => i / 10.0)];

    internal static Angler[] Read(string path) => [.. File.ReadLines(path).Skip(1).Select(line =>
    {
        var fields = line.Split(',');
        return new Angler(fields[0], double.Parse(fields[1], CultureInfo.InvariantCulture),
            int.Parse(fields[2], CultureInfo.InvariantCulture), int.Parse(fields[3], CultureInfo.InvariantCulture));
    })];

    // Center age at the mean over anglers, so that the intercept describes an angler of that age.
    internal static double MeanAge(Angler[] anglers) => anglers.Average(angler => angler.Age);

    // The sampler starts each coefficient between -2 and 2. Decades keep the squares small enough for such a start.
    internal static double[] Columns(double yearsFromMean)
    {
        var decades = yearsFromMean / 10;
        return [1, decades, decades * decades];
    }

    // The rate is fish per trip. LogExposure takes the logarithm of the trips and refuses a row without any.
    internal static RegressionSpec Rates(Angler[] anglers)
    {
        var center = MeanAge(anglers);
        double[][] rows = [.. anglers.Select(angler => Columns(angler.Age - center))];
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous<double>("decades", [.. rows.Select(row => row[1])])
            .Continuous<double>("decadesSquared", [.. rows.Select(row => row[2])])
            .Build();
        int[] fish = [.. anglers.Select(angler => angler.Fish)];
        int[] trips = [.. anglers.Select(angler => angler.Trips)];
        return new RegressionSpec(design, Response.Poisson(fish), Link.Log, Offset.LogExposure<int>(trips));
    }

    // A normal effect on the log rate of each angler. Both forms describe the same model.
    internal static Model LogNormalRates(RegressionSpec spec, bool centered)
    {
        var (model, beta) = Start(spec);

        // The precision is one over the variance, so the standard deviation is one over its square root.
        var precision = model.Parameter("precision", new Gamma(0.001, 0.001));
        var sd = model.Deterministic("sd", Functions.Exp(-0.5 * Functions.Log(precision)));
        var anglers = new Dimension("angler", spec.Design.RowCount);
        var effect = centered
            ? model.Parameter("effect", new Normal(0, sd), anglers)
            : model.Deterministic("effect", sd * model.Parameter("z", new Normal(0, 1), anglers));
        model.Observe("fish", spec, beta, additionalPredictor: effect);
        return model;
    }

    // A gamma multiplier with mean one on the rate of each angler. The negative binomial has already averaged over it.
    internal static Model GammaRates(RegressionSpec spec)
    {
        var (model, beta) = Start(spec);
        var precision = model.Parameter("precision", new Gamma(0.001, 0.001));
        model.Observe("fish", new NegativeBinomial(spec.PredictMean(beta), precision), (PoissonResponse)spec.Response);
        return model;
    }

    // Anglers of the same age share one rate.
    internal static Model EqualRates(RegressionSpec spec)
    {
        var (model, beta) = Start(spec);
        model.Observe("fish", spec, beta);
        return model;
    }

    /// <summary>The log probability of each count for an angler whose effect is unknown.</summary>
    /// <remarks>
    /// Average the Poisson probability over the normal effect, not the rate. The sum is accurate while the standard
    /// deviation times the square root of the count is below about 10.
    /// </remarks>
    internal static Expr LogProbabilities(Expr logMeans, Expr sd, IReadOnlyList<int> counts)
    {
        var z = Expr.Constant(s_grid);
        var logDensity = -0.5 * z * z;
        var logWeights = logDensity - Functions.LogSumExp(logDensity);
        return Functions.Concat([.. counts.Select((count, i) =>
        {
            var law = new Poisson(Functions.Exp(logMeans[i] + (sd * z)));
            var same = Response.Poisson([.. Enumerable.Repeat(count, s_grid.Length)]);
            return Functions.LogSumExp(logWeights + law.LogProbabilities(same));
        })]);
    }

    private static (Model Model, CoefficientExpr Beta) Start(RegressionSpec spec)
    {
        // A variance of 1000 for each coefficient with age in years. A slope per decade is 10 times the slope per year,
        // and the coefficient of the square is 100 times as large. The standard deviations grow by the same factors.
        var columns = spec.Design.Schema.Columns;
        var sd = Math.Sqrt(1000);
        var model = new Model();
        var beta = model.CoefficientsByColumn("beta", spec.Design.Schema, [
            (columns[0], new Normal(0, sd)), (columns[1], new Normal(0, 10 * sd)), (columns[2], new Normal(0, 100 * sd))]);
        double[] perYear = [1, 0.1, 0.01];
        model.Deterministic("betaInYears", beta.Values * perYear);
        return (model, beta);
    }
}
