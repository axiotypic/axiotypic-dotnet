// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>
/// Kenward-Roger and Satterthwaite tests against two programs that share no code: pbkrtest and lmerTest in R, and
/// MixedModelsSmallSample.jl. ReferenceValues/README.md gives the models and the limits.
/// </summary>
public sealed class SmallSampleReferenceTests
{
    private static readonly JsonElement s_r = ReferenceFile.Load("mixed_models.json").GetProperty("cases");
    private static readonly JsonElement s_julia = ReferenceFile.Load("mixed_models_julia.json").GetProperty("cases");
    private static readonly JsonElement s_nist = ReferenceFile.Load("gaussian_mixed.json").GetProperty("cases");

    public static TheoryData<string> Names => ReferenceFile.Names(s_julia);

    [Theory]
    [MemberData(nameof(Names))]
    public void TheTestsAgreeWithBothPrograms(string name)
    {
        var r = Numbers(ReferenceFile.Find(s_r, name));
        var julia = Numbers(ReferenceFile.Find(s_julia, name));
        Compare(name, "R and Julia", r, julia, 1);

        var actual = Results(name);
        Compare(name, "R and .NET", r, actual, 10);
        Compare(name, "Julia and .NET", julia, actual.Where(item => julia.ContainsKey(item.Key)), 10);
        Assert.Empty(julia.Keys.Except(actual.Keys));
        // MixedModelTests checks these.
        Assert.Empty(r.Keys.Except(actual.Keys).Except(
            ["slopeDegreesOfFreedom", "firstGroupErrors.0", "firstGroupErrors.1", "firstGroupErrors.2"]));
    }

    private static Dictionary<string, double> Results(string name)
    {
        Dictionary<string, double> results = [];
        switch (name)
        {
            case "kenwardRogerCorrelated":
                Slopes(Covariance.Unstructured, adjusted: true);
                break;
            case "kenwardRogerUncorrelated":
                Slopes(Covariance.Diagonal, adjusted: true);
                break;
            case "satterthwaiteCorrelatedReml":
                Slopes(Covariance.Unstructured, adjusted: false);
                break;
            case "satterthwaiteUncorrelatedMl":
                Slopes(Covariance.Diagonal, adjusted: false, MixedModelMethod.MaximumLikelihood);
                break;
            case "kenwardRogerCrossed":
                Crossed(adjusted: true);
                break;
            case "satterthwaiteCrossed":
                Crossed(adjusted: false);
                break;
            case "smallSampleCalibration":
                Nist("calibration");
                break;
            case "smallSampleProbes":
                Nist("probes");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(name), name, "The test has no model for this case.");
        }

        return results;

        void Slopes(Covariance covariance, bool adjusted,
            MixedModelMethod method = MixedModelMethod.RestrictedMaximumLikelihood)
        {
            var fit = Fit(MixedModelTests.UnbalancedSchools(covariance), method);
            AddCovariance(fit, adjusted);
            AddT("single", fit, Contrast.Linear(fit.Schema, [1, 0.7]).EqualTo([3]), adjusted);
            AddF("joint", fit, All(fit).EqualTo([3, 0.3]), adjusted);
        }

        void Crossed(bool adjusted)
        {
            var fit = Fit(MixedModelTests.CrossedReaders());
            var pair = Contrast.Stack(Contrast.Linear(fit.Schema, [1, 0.5, 0]), Contrast.Linear(fit.Schema, [0, -1, 1]));
            AddCovariance(fit, adjusted);
            AddF("partial", fit, pair.EqualTo([3.15, 0.3]), adjusted);
            AddF("full", fit, All(fit).EqualTo([3, 0.3, 0.6]), adjusted);
        }

        void Nist(string dataset)
        {
            var fit = Fit(GaussianMixedDataTests.Model(dataset, ReferenceFile.Find(s_nist, dataset)));
            var last = Contrast.ForColumn(fit.Schema.Columns[^1]).EqualTo();
            AddCovariance(fit, adjusted: true);
            AddT("kenwardRoger", fit, last, adjusted: true);
            AddF("kenwardRogerJoint", fit, All(fit).EqualTo(), adjusted: true);
            AddT("satterthwaite", fit, last, adjusted: false);
            AddF("satterthwaiteJoint", fit, All(fit).EqualTo(), adjusted: false);
        }

        void AddCovariance(MixedModelFit fit, bool adjusted)
        {
            // The Satterthwaite cases record none, because that method keeps the covariance of the fit.
            for (var i = 0; adjusted && i < fit.Rank; i++)
            {
                for (var j = 0; j < fit.Rank; j++)
                {
                    results.Add($"covariance.{i}.{j}", fit.KenwardRoger.Covariance[i, j]);
                }
            }
        }

        void AddT(string path, MixedModelFit fit, LinearHypothesis hypothesis, bool adjusted)
        {
            double estimate, standardError, statistic, degreesOfFreedom, pValue;
            (double Lower, double Upper) interval;
            if (adjusted)
            {
                var test = fit.KenwardRoger.TTest(hypothesis);
                (estimate, standardError, statistic, degreesOfFreedom, pValue) = test;
                interval = test.GetConfidenceInterval();
            }
            else
            {
                var test = fit.TTest(hypothesis);
                (estimate, standardError, statistic, degreesOfFreedom, pValue) = test;
                interval = test.GetConfidenceInterval();
            }

            results.Add($"{path}.estimate", estimate);
            results.Add($"{path}.standardError", standardError);
            results.Add($"{path}.degreesOfFreedom", degreesOfFreedom);
            results.Add($"{path}.statistic", statistic);
            results.Add($"{path}.pValue", pValue);
            results.Add($"{path}.lower", interval.Lower);
            results.Add($"{path}.upper", interval.Upper);
        }

        void AddF(string path, MixedModelFit fit, LinearHypothesis hypothesis, bool adjusted)
        {
            double statistic, degreesOfFreedom, pValue;
            if (adjusted)
            {
                (statistic, _, degreesOfFreedom, pValue, var scaling) = fit.KenwardRoger.WaldTest(hypothesis);
                results.Add($"{path}.scaling", scaling);
            }
            else
            {
                (statistic, _, degreesOfFreedom, pValue) = fit.WaldTest(hypothesis);
            }

            results.Add($"{path}.degreesOfFreedom", degreesOfFreedom);
            results.Add($"{path}.statistic", statistic);
            results.Add($"{path}.pValue", pValue);
        }
    }

    private static MixedModelFit Fit(RegressionSpec spec,
        MixedModelMethod method = MixedModelMethod.RestrictedMaximumLikelihood) =>
        GeneralizedLinearMixedModel.Fit(spec, method, tolerance: 1e-8).GetFitOrThrow();

    private static Contrast All(MixedModelFit fit) =>
        Contrast.Stack(fit.Schema.Columns.Select(Contrast.ForColumn).ToArray());

    private static void Compare(string name, string programs, Dictionary<string, double> expected,
        IEnumerable<KeyValuePair<string, double>> actual, double multiplier)
    {
        foreach (var (path, value) in actual)
        {
            // Two results for the wafers are more sensitive to where the search for the variances stops.
            var relative = (name, path) switch
            {
                ("smallSampleProbes", "satterthwaiteJoint.degreesOfFreedom") => 1e-4,
                ("smallSampleProbes", "covariance.0.0") => 5e-6,
                _ => 2e-7,
            };
            // A p-value can be tiny, so its limit is absolute. Only R records one.
            var size = path.EndsWith("pValue", StringComparison.Ordinal) ? 1 : Math.Abs(expected[path]);
            var limit = multiplier * relative * size;
            Assert.True(Math.Abs(value - expected[path]) <= limit,
                $"{name}, {path}, {programs}: {expected[path]:R} and {value:R}. Largest difference allowed: {limit:E2}.");
        }
    }

    /// <summary>Lists each number in a case under its path, such as <c>covariance.0.1</c>.</summary>
    private static Dictionary<string, double> Numbers(JsonElement entry)
    {
        Dictionary<string, double> numbers = [];
        Add(entry, "");
        return numbers;

        void Add(JsonElement value, string path)
        {
            switch (value.ValueKind)
            {
                case JsonValueKind.Number:
                    numbers.Add(path, value.GetDouble());
                    break;
                case JsonValueKind.Object:
                    foreach (var property in value.EnumerateObject())
                    {
                        Add(property.Value, path.Length == 0 ? property.Name : $"{path}.{property.Name}");
                    }

                    break;
                case JsonValueKind.Array:
                    foreach (var (index, item) in value.EnumerateArray().Index())
                    {
                        Add(item, $"{path}.{index}");
                    }

                    break;
            }
        }
    }
}
