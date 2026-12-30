// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using System.Reflection;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace DiagnosisTrial;

/// <summary>What one fit and its model graph say, and the causes that the rules name.</summary>
internal sealed class Signals
{
    internal const string Header = "passed,findings,divergences,depthHits,ebfmi,rhat,bulkEss,tailEss,stepsPerDraw,essPerThousandGradients,"
        + "separateModes,condition,learned,structure,dataShare,scaleRankAtDivergence,heavyPrior,lowestEssPerDraw,priorMeanTail,spreadTail,"
        + "largestTail,smallestTail,looWarnings,priorSensitivity,likelihoodSensitivity,causes";

    private bool _passed;
    private string _findings = "";
    private int _divergences;
    private int _depthHits;
    private double _ebfmi;
    private double _rhat;
    private double _bulk = double.PositiveInfinity;
    private double _tail = double.PositiveInfinity;
    private double _steps;
    private double _perThousand;
    private double _perDraw;
    private bool _separateModes;
    private double _condition = 1;
    private double _learned = double.NaN;
    private string _structure = "none";
    private double _dataShare = double.NaN;
    private double _scaleRank = double.NaN;
    private bool _heavyPrior;
    private double _priorMean = double.NaN;
    private double _spread = double.NaN;
    private double _largest = double.NaN;
    private double _smallest = double.NaN;
    private int _looWarnings;
    private double _priorSensitivity = double.NaN;
    private double _likelihoodSensitivity = double.NaN;

    internal bool Passed => _passed;

    internal static Signals Measure(Model model, NutsOptions options, string response,
        Func<Model, CompiledModel, NutsOptions, double[][]>? starts = null)
    {
        var compiled = model.Compile();
        var sample = NutsSampler.Sample(compiled, options, starts?.Invoke(model, compiled, options));
        var fit = sample.ToPosterior();
        int chains = options.Chains, draws = options.Draws;
        var check = fit.CheckSampling();
        var s = new Signals
        {
            _passed = check.Passed,
            _findings = string.Join('+', check.Findings.Select(f => f.Diagnostic).Distinct().Order()),
            _divergences = fit.Divergences,
            _depthHits = fit.MaximumDepthHits,
            _ebfmi = Enumerable.Range(0, chains).Min(fit.Ebfmi),
        };

        long steps = 0;
        for (var c = 0; c < chains; c++)
        {
            foreach (var row in fit.Statistics(c))
            {
                steps += row.LeapfrogSteps;
            }
        }

        s.ReadChains(fit, chains, draws);
        s._steps = (double)steps / (chains * draws);
        s._perThousand = 1000 * s._bulk / steps;
        s._perDraw = Math.Min(s._bulk, s._tail) / (chains * draws);

        var x = new double[compiled.CoordinateCount][];
        for (var j = 0; j < x.Length; j++)
        {
            x[j] = new double[chains * draws];
            for (var i = 0; i < x[j].Length; i++)
            {
                x[j][i] = sample.Chains[i / draws].Positions[i % draws, j];
            }
        }

        s.ReadGeometry(model, compiled, x);
        s.ReadGraph(compiled, x, sample, draws);
        if (response.Length > 0)
        {
            s.CheckData(model, fit, response);
        }

        return s;
    }

    private void ReadChains(Posterior fit, int chains, int draws)
    {
        foreach (var quantity in fit.Quantities)
        {
            var v = quantity.Draws();
            var ranks = ChainDiagnostics.EvaluateRanks(new ReadOnlyTensorSpan<double>(v, [chains, draws]));
            _rhat = Math.Max(_rhat, ranks.RankNormalizedRHat);
            _bulk = Math.Min(_bulk, ranks.BulkEffectiveSampleSize);
            _tail = Math.Min(_tail, ranks.TailEffectiveSampleSize);
            _separateModes |= Separate(v, chains, draws);
        }
    }

    // Each chain looks settled alone, yet the chains disagree.
    internal static bool Separate(double[] v, int chains, int draws) =>
        ChainDiagnostics.EvaluateRanks(new ReadOnlyTensorSpan<double>(v, [chains, draws])).RankNormalizedRHat > 1.1
        && Enumerable.Range(0, chains).All(c =>
        {
            var own = ChainDiagnostics.EvaluateRanks(new ReadOnlyTensorSpan<double>(v[(c * draws)..((c + 1) * draws)], [1, draws]));
            return own.RankNormalizedRHat < 1.05 && own.BulkEffectiveSampleSize > draws / 10.0;
        });

    // The condition number of the correlations between coordinates, and how far the data narrowed the direction they
    // narrowed least.
    private void ReadGeometry(Model model, CompiledModel compiled, double[][] x)
    {
        var p = x.Length;
        if (p < 2)
        {
            return;
        }

        var sd = x.Select(v => StandardDeviation(v)).ToArray();
        var eigen = SymmetricEigenDecomposition.Create<double>(new ReadOnlyTensorSpan<double>(Correlations(x, sd), [p, p]));
        var values = eigen.Eigenvalues.ToArray();
        var top = Array.IndexOf(values, values.Max());
        _condition = values.Max() / Math.Max(values.Min(), 1e-15);
        var axes = eigen.GetEigenvectors();

        // Keep the parameters that take part in the strongest correlation. Compare them with their priors, so all of
        // them must be on their declared scale.
        var linked = Enumerable.Range(0, p).Where(j => Math.Abs(axes[j, top]) > 0.1).ToArray();
        var priorSpread = new double[p];
        var prior = model.SamplePrior(2000, 9);
        foreach (var block in compiled.Parameters.Where(b => b.Transform == ParameterTransform.Identity))
        {
            for (var e = 0; e < block.Length; e++)
            {
                var sorted = prior[block.Name].Draws(e).Order().ToArray();
                priorSpread[block.Offset + e] = (sorted[1500] - sorted[500]) / 1.349;
            }
        }

        if (linked.Any(j => priorSpread[j] == 0))
        {
            return;
        }

        // The largest ratio of posterior to prior variance over all directions, for independent priors.
        var correlations = Correlations(x, sd);
        var n = linked.Length;
        var ratios = new double[n * n];
        for (var i = 0; i < ratios.Length; i++)
        {
            int j = linked[i / n], k = linked[i % n];
            ratios[i] = correlations[j * p + k] * (sd[j] / priorSpread[j]) * (sd[k] / priorSpread[k]);
        }

        _learned = 1 - SymmetricEigenDecomposition.ComputeEigenvalues(new ReadOnlyTensorSpan<double>(ratios, [n, n]), Triangle.Lower)[^1];
    }

    // A vector prior whose scale is a parameter is centered. A standard vector times a parameter is noncentered.
    private void ReadGraph(CompiledModel compiled, double[][] x, NutsSample sample, int draws)
    {
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        if (typeof(CompiledModel).GetField("_priors", Hidden)!.GetValue(compiled) is not ParameterPrior[] priors)
        {
            return;
        }

        _heavyPrior = priors.Any(q => q.Distribution is StudentT or HalfStudentT
            && q.Distribution.Inputs[0] is { Operation: Operation.Constant, Data: [<= 2, ..] });
        var factors = (ObservedFactor[])typeof(CompiledModel).GetField("_observations", Hidden)!.GetValue(compiled)!;
        Expr[] roots = [.. compiled.Outputs.Select(o => o.Expression.Unnamed), .. factors.Select(f => f.Terms.Unnamed)];
        for (var i = 0; i < priors.Length; i++)
        {
            var block = compiled.Parameters[i];
            if (block.Length < 3 || priors[i].Distribution is not { } prior || prior is not (Normal or StudentT))
            {
                continue;
            }

            bool IsBlock(Expr e) => e.Operation == Operation.Parameter && e.Offset == block.Offset;
            var scale = CompiledModel.Order([prior.Inputs[^1].Unnamed]).FirstOrDefault(e => e.Operation == Operation.Parameter);
            var centered = scale is not null;
            if (!centered)
            {
                var product = CompiledModel.Order(roots).FirstOrDefault(e => e.Operation == Operation.Multiply && (IsBlock(e.Left!) ^ IsBlock(e.Right!)));
                scale = product is null ? null : CompiledModel.Order([IsBlock(product.Left!) ? product.Right! : product.Left!])
                    .FirstOrDefault(e => e.Operation == Operation.Parameter);
            }

            if (scale is null)
            {
                continue;
            }

            _structure = centered ? "centered" : "noncentered";
            var logScale = x[scale.Offset];
            var effects = Enumerable.Range(block.Offset, block.Length)
                .Select(j => centered ? x[j] : [.. x[j].Zip(logScale, (z, t) => z * Math.Exp(t))]).ToArray();
            var center = Enumerable.Range(0, logScale.Length).Select(k => effects.Average(e => e[k])).ToArray();

            // One minus the uncertainty left in each effect, as a share of the variance between groups.
            _dataShare = 1 - effects.Average(e => Math.Pow(StandardDeviation([.. e.Zip(center, (a, b) => a - b)]), 2))
                / logScale.Average(t => Math.Exp(2 * t));
            var sorted = logScale.Order().ToArray();
            _scaleRank = Enumerable.Range(0, logScale.Length)
                .Where(k => sample.Chains[k / draws].Diagnostics[k % draws].Termination == NutsTermination.Divergence)
                .Select(k => (double)Math.Abs(Array.BinarySearch(sorted, logScale[k])) / sorted.Length).DefaultIfEmpty(double.NaN).Average();
        }
    }

    private void CheckData(Model model, Posterior fit, string response)
    {
        var replicated = model.CheckPredictions(fit, response, 5);
        // Ties count on both sides. For counts of zero, the observed spread is zero and so is that of many simulated datasets.
        var spread = replicated.Statistic(StandardDeviation);
        _spread = Math.Min(spread.AtLeastObserved, spread.AtMostObserved);
        _largest = replicated.Statistic(v => TensorPrimitives.Max(v)).AtLeastObserved;
        _smallest = replicated.Statistic(v => TensorPrimitives.Min(v)).AtMostObserved;
        var before = model.CheckPredictions(model.SamplePrior(4000, 9), response, 6).Statistic(v => TensorPrimitives.Sum(v) / v.Length);
        _priorMean = Math.Min(before.AtLeastObserved, before.AtMostObserved);
        _looWarnings = model.LogLikelihood(fit, response).Loo().WarningCount;
        if (_passed)
        {
            var both = model.Sensitivity(fit).Quantities.MaxBy(q => Math.Min(q.Prior, q.Likelihood))!;
            (_priorSensitivity, _likelihoodSensitivity) = (both.Prior, both.Likelihood);
        }
    }

    // These limits came from three development datasets per known fault. They did not change for the runs in the README.
    private List<string> Causes()
    {
        var found = new List<string>();
        void Add(bool matches, string cause)
        {
            if (matches)
            {
                found.Add(cause);
            }
        }

        if (!_passed)
        {
            Add(_separateModes, "separate modes");
            Add(_structure == "centered" && _dataShare < 0.5, "noncenter");
            var center = _structure == "noncentered" && _dataShare > 0.5 && _condition > 100;
            Add(center, "center");
            Add(_heavyPrior, "heavy prior");
            Add(_condition > 1000 && !center, _learned < 0.5 ? "not identified" : "correlated");
            Add(found.Count == 0 && _divergences == 0 && _depthHits == 0 && _ebfmi >= 0.3 && _perDraw > 0.05, "run longer");
            Add(found.Count == 0, "unknown");
            return found;
        }

        Add(_priorMean < 0.005 && _priorSensitivity > 0.05 && _likelihoodSensitivity > 0.05, "prior conflict");
        Add(found.Count == 0 && _spread < 0.01, "wrong spread");
        Add(found.Count == 0 && (_largest < 0.01 || _smallest < 0.01), "extreme values");
        Add(found.Count == 0, "none");
        return found;
    }

    private static double StandardDeviation(ReadOnlySpan<double> v)
    {
        double mean = TensorPrimitives.Sum(v) / v.Length, sum = 0;
        foreach (var a in v)
        {
            sum += (a - mean) * (a - mean);
        }

        return Math.Sqrt(sum / (v.Length - 1));
    }

    private static double[] Correlations(double[][] x, double[] sd)
    {
        int p = x.Length, n = x[0].Length;
        var mean = x.Select(v => v.Average()).ToArray();
        var r = new double[p * p];
        for (var i = 0; i < p; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                double sum = 0;
                for (var k = 0; k < n; k++)
                {
                    sum += (x[i][k] - mean[i]) * (x[j][k] - mean[j]);
                }

                r[i * p + j] = r[j * p + i] = i == j ? 1 : sum / (n - 1) / (sd[i] * sd[j]);
            }
        }

        return r;
    }

    public override string ToString()
    {
        static string F(double v) => v.ToString("G3", CultureInfo.InvariantCulture);
        return string.Join(',', _passed ? 1 : 0, _findings, _divergences, _depthHits, F(_ebfmi), _rhat.ToString("F3", CultureInfo.InvariantCulture),
            F(_bulk), F(_tail), F(_steps), F(_perThousand), _separateModes ? 1 : 0, F(_condition), F(_learned), _structure, F(_dataShare),
            F(_scaleRank), _heavyPrior ? 1 : 0, F(_perDraw), F(_priorMean), F(_spread), F(_largest), F(_smallest), _looWarnings,
            F(_priorSensitivity), F(_likelihoodSensitivity), string.Join('+', Causes()));
    }
}
