// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian.TuningReuse;

/// <summary>One simulated data set: the model of all rows, a fold for each row, and the model to fit without a fold.</summary>
internal sealed class Problem
{
    internal const int FoldCount = 10;
    internal static readonly string[] Names = ["logistic", "groups", "whole-groups", "correlated", "centered"];

    private const int Groups = 40;
    private readonly ScoringTarget _target;

    private Problem(Model full, ScoringTarget target, int[] folds, Func<ValidationSplit, ValidationModel> rebuild) =>
        (Full, _target, Folds, Rebuild) = (full, target, folds, rebuild);

    internal Model Full { get; }
    internal int[] Folds { get; }
    internal Func<ValidationSplit, ValidationModel> Rebuild { get; }

    /// <summary>Builds the training model of one fold, and one scoring unit for each row that it leaves out.</summary>
    internal (ValidationModel Model, ValidationUnit[] Units) LeaveOut(int fold)
    {
        var heldOut = Enumerable.Range(0, Folds.Length).Where(row => Folds[row] == fold).ToArray();
        var positions = new int[Folds.Length];
        for (var i = 0; i < heldOut.Length; i++)
        {
            positions[heldOut[i]] = i;
        }

        return (Rebuild(new ValidationSplit(_target, fold, heldOut)),
            Array.ConvertAll(heldOut, row => new ValidationUnit(row, fold, [row], _target.Data!, positions)));
    }

    internal static Problem Generate(string name, Philox random) => name switch
    {
        "logistic" => Logistic(random),
        "groups" => VaryingLines(random, correlated: false, wholeGroups: false),
        "whole-groups" => VaryingLines(random, correlated: false, wholeGroups: true),
        "correlated" => VaryingLines(random, correlated: true, wholeGroups: false),
        "centered" => Centered(random),
        _ => throw new ArgumentException($"There is no model named '{name}'.", nameof(name)),
    };

    // A yes or no outcome with eight predictors on three scales. Two of the slopes are not zero.
    private static Problem Logistic(Philox random)
    {
        const int Rows = 500;
        const int Predictors = 8;
        var x = Enumerable.Range(0, Predictors).Select(j => Normals(random, Rows, Math.Pow(3, j % 3))).ToArray();
        var y = Enumerable.Range(0, Rows).Select(i =>
            random.NextDouble() < 1 / (1 + Math.Exp((0.2 * x[1][i]) - (0.5 * x[0][i]))) ? 1 : 0).ToArray();
        return Build(y, Shuffle(random, Rows), model =>
        {
            var a = model.Parameter("a", new Normal(0, 1.5));
            var b = model.Parameter("b", new Normal(0, 1), new Dimension("predictor", Predictors));
            return rows =>
            {
                Expr eta = a;
                for (var j = 0; j < Predictors; j++)
                {
                    eta += b[j] * Column(x[j], rows);
                }

                return new Binomial(Functions.Logistic(eta));
            };
        });
    }

    // A line for each of 40 groups, with 20 rows. A fold holds out rows at random, or every row of four groups. A group
    // without rows stays in the model, so its two values then follow only their prior.
    private static Problem VaryingLines(Philox random, bool correlated, bool wholeGroups)
    {
        const int Rows = 20 * Groups;
        const double Correlation = -0.6;
        var x = Normals(random, Rows, 1);
        var u = Normals(random, Groups, 1);
        var v = Normals(random, Groups, 0.5);
        if (correlated)
        {
            for (var g = 0; g < Groups; g++)
            {
                v[g] = (0.5 * Correlation * u[g]) + (Math.Sqrt(1 - (Correlation * Correlation)) * v[g]);
            }
        }

        var noise = Normals(random, Rows, 1);
        var group = Enumerable.Range(0, Rows).Select(i => i % Groups).ToArray();
        var y = Enumerable.Range(0, Rows).Select(i => 1 + u[group[i]] + ((0.5 + v[group[i]]) * x[i]) + noise[i]).ToArray();
        var folds = wholeGroups ? null : Shuffle(random, Rows);
        if (folds is null)
        {
            var byGroup = Shuffle(random, Groups);
            folds = Array.ConvertAll(group, g => byGroup[g]);
        }

        return Build(y, folds, model =>
        {
            var a = model.Parameter("a", new Normal(0, 2));
            var b = model.Parameter("b", new Normal(0, 1));
            var interceptScale = model.Parameter("intercept_sd", new HalfNormal(1));
            var slopeScale = model.Parameter("slope_sd", new HalfNormal(1));
            var sigma = model.Parameter("sigma", new HalfNormal(1));
            var factor = correlated ? model.CorrelationMatrix("r", 2, CorrelationPrior.Lkj(2)).Cholesky : null;
            var groups = new Dimension("group", Groups);
            var first = model.Parameter("z_intercept", new Normal(0, 1), groups);
            var second = model.Parameter("z_slope", new Normal(0, 1), groups);
            var intercept = a + (interceptScale * first);
            var slope = b + (slopeScale * (factor is null ? second : (factor[1, 0] * first) + (factor[1, 1] * second)));
            return rows =>
            {
                var index = Array.ConvertAll(rows, row => group[row]);
                return new Normal(intercept[index] + (slope[index] * Column(x, rows)), sigma);
            };
        });
    }

    // Few rows for each of ten groups that differ little. The model moves the group means themselves, which leaves the
    // sampler a narrow neck where their spread is small. Most users should write this model with standard normal values.
    private static Problem Centered(Philox random)
    {
        const int Count = 10;
        const int Rows = 8 * Count;
        var effects = Normals(random, Count, 0.8);
        var noise = Normals(random, Rows, 1);
        var group = Enumerable.Range(0, Rows).Select(i => i % Count).ToArray();
        var y = Enumerable.Range(0, Rows).Select(i => effects[group[i]] + noise[i]).ToArray();
        return Build(y, Shuffle(random, Rows), model =>
        {
            var mean = model.Parameter("mean", new Normal(0, 1));
            var scale = model.Parameter("scale", new HalfNormal(1));
            var sigma = model.Parameter("sigma", new HalfNormal(1));
            var theta = model.Parameter("theta", new Normal(mean, scale), new Dimension("group", Count));
            return rows => new Normal(theta[Array.ConvertAll(rows, row => group[row])], sigma);
        });
    }

    private static Problem Build(double[] y, int[] folds, Func<Model, Func<int[], RealDistribution>> declare)
    {
        var full = new Model();
        full.Observe("y", declare(full)([.. Enumerable.Range(0, y.Length)]), y);
        return new(full, new ScoringTarget("y", LikelihoodKind.Density, y, null, null), folds, split =>
        {
            var model = new Model();
            var law = declare(model);
            return split.Prepare(model, law([.. split.TrainingRows]), law([.. split.HeldOutRows]));
        });
    }

    private static Problem Build(int[] y, int[] folds, Func<Model, Func<int[], SuccessDistribution>> declare)
    {
        var full = new Model();
        full.Observe("y", declare(full)([.. Enumerable.Range(0, y.Length)]), Response.Bernoulli(y));
        var trials = Enumerable.Repeat(1, y.Length).ToArray();
        var values = Array.ConvertAll(y, value => (double)value);
        return new(full, new ScoringTarget("y", LikelihoodKind.Probability, values, trials, null), folds, split =>
        {
            var model = new Model();
            var law = declare(model);
            return split.Prepare(model, law([.. split.TrainingRows]), law([.. split.HeldOutRows]));
        });
    }

    private static Expr Column(double[] values, int[] rows) => Expr.Constant(Array.ConvertAll(rows, row => values[row]));

    private static double[] Normals(Philox random, int count, double scale)
    {
        var values = new double[count];
        for (var i = 0; i < count; i++)
        {
            values[i] = scale * NormalDistribution.Standard.Sample(random);
        }

        return values;
    }

    // Equal folds in a random order (Fisher and Yates).
    private static int[] Shuffle(Philox random, int count)
    {
        var folds = Enumerable.Range(0, count).Select(i => i % FoldCount).ToArray();
        for (var i = count - 1; i > 0; i--)
        {
            var j = (int)(random.NextDouble() * (i + 1));
            (folds[i], folds[j]) = (folds[j], folds[i]);
        }

        return folds;
    }
}
