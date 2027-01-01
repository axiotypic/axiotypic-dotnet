// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>
/// Compares exact conditioning with scikit-learn. <c>ReferenceValues/README.md</c> derives the tolerances,
/// which come from the condition number of each training covariance.
/// </summary>
public sealed class ScikitLearnReferenceTests
{
    private static readonly JsonElement s_data = ReferenceFile.Load("exact_gaussian_process.json");

    public static TheoryData<string> Cases => ReferenceFile.Names(s_data.GetProperty("cases"));

    [Theory]
    [MemberData(nameof(Cases))]
    public void ExactConditioningMatchesScikitLearn(string name)
    {
        var test = ReferenceFile.Find(s_data.GetProperty("cases"), name);
        var data = ReferenceFile.Find(s_data.GetProperty("datasets"), test.GetProperty("dataset").GetString()!);
        var tolerance = test.GetProperty("tolerance");
        var queries = Rows(data.GetProperty("queries"));
        var model = GaussianProcessRegressors.Exact(ReadKernel(test.GetProperty("kernel")), Number(test, "noiseVariance"))
            .Fit(Rows(data.GetProperty("x")), Numbers(data, "y"),
                cancellationToken: TestContext.Current.CancellationToken);

        Check("log marginal likelihood", [Number(test, "logMarginalLikelihood")], [model.LogMarginalLikelihood],
            [Number(tolerance, "logMarginalLikelihood")]);

        var latent = model.PredictLatent(queries, TestContext.Current.CancellationToken);
        var observations = model.PredictObservations(queries, TestContext.Current.CancellationToken);
        var joint = model.PredictJointLatent(queries, TestContext.Current.CancellationToken);
        var mean = Numbers(test, "mean");
        var meanTolerance = Numbers(tolerance, "mean");
        Check("mean", mean, model.Predict(queries), meanTolerance);
        Check("latent mean", mean, latent.Mean, meanTolerance);
        Check("observation mean", mean, observations.Mean, meanTolerance);
        Check("joint mean", mean, joint.Mean, meanTolerance);

        var varianceTolerance = Numbers(tolerance, "latentVariance");
        Check("latent variance", Numbers(test, "latentVariance"), latent.Variance, varianceTolerance);
        Check("observation variance", Numbers(test, "observationVariance"), observations.Variance,
            Numbers(tolerance, "observationVariance"));

        var covariance = test.GetProperty("jointCovariance");
        Assert.Equal(mean.Length, covariance.GetArrayLength());
        for (var i = 0; i < mean.Length; i++)
        {
            var row = new double[mean.Length];
            var rowTolerance = new double[mean.Length];
            for (var j = 0; j < mean.Length; j++)
            {
                row[j] = joint.Covariance[i, j];
                rowTolerance[j] = Math.Sqrt(varianceTolerance[i] * varianceTolerance[j]);
            }

            Check($"joint covariance row {i}", ReferenceFile.Doubles(covariance[i]), row, rowTolerance);
        }
    }

    private static void Check(string quantity, double[] expected, ReadOnlySpan<double> actual, double[] tolerance)
    {
        Assert.Equal(expected.Length, actual.Length);
        Assert.Equal(expected.Length, tolerance.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            var difference = Math.Abs(actual[i] - expected[i]);
            Assert.True(difference <= tolerance[i],
                $"{quantity} {i}: scikit-learn {expected[i]:R}, ours {actual[i]:R}, " +
                $"difference {difference:E2}, tolerance {tolerance[i]:E2}.");
        }
    }

    private static Kernel ReadKernel(JsonElement parameters)
    {
        var terms = new List<Kernel>();
        if (parameters.TryGetProperty("constant", out var constant))
        {
            terms.Add(Kernels.Constant(constant.GetDouble()));
        }

        if (parameters.TryGetProperty("linear", out var linear))
        {
            terms.Add(Kernels.Linear(linear.GetDouble()));
        }

        if (parameters.TryGetProperty("squaredExponential", out var variance))
        {
            terms.Add(Kernels.SquaredExponential(variance.GetDouble(), Number(parameters, "lengthScale")));
        }

        if (parameters.TryGetProperty("exponential", out var exponential))
        {
            terms.Add(Kernels.Exponential(exponential.GetDouble(), Number(parameters, "lengthScale")));
        }

        if (parameters.TryGetProperty("matern32", out var matern32))
        {
            terms.Add(Kernels.Matern32(matern32.GetDouble(), Number(parameters, "lengthScale")));
        }

        if (parameters.TryGetProperty("matern52", out var matern52))
        {
            terms.Add(Kernels.Matern52(matern52.GetDouble(), Number(parameters, "lengthScale")));
        }

        return terms.Aggregate(Kernels.Sum);
    }

    private static Tensor<double> Rows(JsonElement rows) =>
        Tensor.Create<double>([.. rows.EnumerateArray().SelectMany(ReferenceFile.Doubles)],
            [rows.GetArrayLength(), rows[0].GetArrayLength()]);

    private static double Number(JsonElement element, string name) => element.GetProperty(name).GetDouble();

    private static double[] Numbers(JsonElement element, string name) =>
        ReferenceFile.Doubles(element.GetProperty(name));
}
