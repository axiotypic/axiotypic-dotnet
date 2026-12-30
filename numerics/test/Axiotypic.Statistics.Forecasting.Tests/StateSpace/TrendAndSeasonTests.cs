// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting.StateSpace;

/// <summary>
/// Compares the filter with statsmodels and a regression on series that have a trend, a season and missing months. The
/// filter cannot start from an unknown state, so each case starts from the state after the last diffuse reading.
/// </summary>
public sealed class TrendAndSeasonTests
{
    // Set before the comparison. The generator requires its two calculations to agree to the same error.
    private const double Tolerance = 1e-9;

    private static readonly string[] s_names =
    [
        "trend",
        "damped_trend",
        "season_quarters",
        "trend_season_months",
        "damped_season_months",
        "fixed_season_months",
        "small_season",
    ];

    private static readonly JsonElement s_file = ReferenceFile.Load("structural.json");

    public static TheoryData<string> Names => [.. s_names];

    [Fact]
    public void TheFileHoldsEveryCase() =>
        Assert.Equal(s_names, s_file.GetProperty("cases").EnumerateArray().Select(c => c.GetProperty("name").GetString()));

    [Theory]
    [MemberData(nameof(Names))]
    public void TheFilterMatchesTheReferenceAfterTheDiffuseReadings(string name)
    {
        var expected = ReferenceFile.Find(s_file.GetProperty("cases"), name);
        double[] history =
        [
            .. expected.GetProperty("history").EnumerateArray()
                .Select(v => v.ValueKind == JsonValueKind.Null ? double.NaN : v.GetDouble()),
        ];
        var noise = expected.GetProperty("variances").GetProperty("measurement").GetDouble();
        var past = Transition(expected, total: false);
        var future = Transition(expected, total: true);
        var n = past.StateLength;
        var design = new double[n];
        design[0] = 1;
        if (expected.GetProperty("season").GetInt32() > 1)
        {
            design[expected.GetProperty("damping").ValueKind == JsonValueKind.Null ? 1 : 2] = 1;
        }

        var measurement = new StateMeasurement(new ReadOnlyTensorSpan<double>(design, [1, n]), [0],
            new ReadOnlyTensorSpan<double>([noise], [1, 1]));

        var state = Start(expected, n);
        for (var row = expected.GetProperty("lastDiffuseRow").GetInt32() + 1; row < history.Length; row++)
        {
            state = state.Predict(past).Observe(measurement, [history[row]]);
            Assert.True(state.Succeeded);
        }

        AssertClose(expected.GetProperty("logLikelihood").GetDouble(),
            expected.GetProperty("diffuseLogLikelihood").GetDouble() + state.LogLikelihood);

        var points = ReferenceFile.Doubles(expected.GetProperty("points"));
        var variances = ReferenceFile.Doubles(expected.GetProperty("pointVariances"));
        for (var i = 0; i < points.Length; i++)
        {
            state = state.Predict(future);
            Assert.True(state.Succeeded);
            AssertClose(points[i], TensorPrimitives.Dot(design, state.Mean));
            AssertClose(variances[i], Variance(state, design) + noise);
        }

        // The last entry of the state adds up the months without their measurement errors.
        AssertClose(expected.GetProperty("total").GetDouble(), state.Mean[^1]);
        AssertClose(expected.GetProperty("totalVariance").GetDouble(),
            state.Covariance[n - 1, n - 1] + points.Length * noise);
    }

    // Adds an entry that stays at zero over the history and then adds up the months ahead.
    private static StateTransition Transition(JsonElement expected, bool total)
    {
        var rows = expected.GetProperty("transition").EnumerateArray().Select(ReferenceFile.Doubles).ToArray();
        var changes = ReferenceFile.Doubles(expected.GetProperty("changeVariances"));
        var n = rows.Length + 1;
        var season = expected.GetProperty("season").GetInt32() > 1;
        var first = expected.GetProperty("damping").ValueKind == JsonValueKind.Null ? 1 : 2;
        var matrix = new double[n * n];
        var covariance = new double[n * n];
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i].CopyTo(matrix.AsSpan(i * n));
            covariance[i * n + i] = changes[i];
            if (total && (i == 0 || (season && i == first)))
            {
                for (var j = 0; j < rows.Length; j++)
                {
                    matrix[(n - 1) * n + j] += rows[i][j];
                }

                covariance[(n - 1) * n + i] = covariance[i * n + n - 1] = changes[i];
                covariance[^1] += changes[i];
            }
        }

        if (total)
        {
            matrix[^1] = 1;
        }

        return new StateTransition(new ReadOnlyTensorSpan<double>(matrix, [n, n]), new double[n],
            new ReadOnlyTensorSpan<double>(covariance, [n, n]));
    }

    private static FilterState Start(JsonElement expected, int n)
    {
        var mean = new double[n];
        ReferenceFile.Doubles(expected.GetProperty("diffuseMean")).CopyTo(mean, 0);
        var covariance = new double[n * n];
        var row = 0;
        foreach (var values in expected.GetProperty("diffuseCovariance").EnumerateArray())
        {
            ReferenceFile.Doubles(values).CopyTo(covariance.AsSpan(row++ * n));
        }

        return FilterState.Create(mean, new ReadOnlyTensorSpan<double>(covariance, [n, n]));
    }

    private static double Variance(FilterState state, double[] design)
    {
        var sum = 0.0;
        for (var i = 0; i < design.Length; i++)
        {
            for (var j = 0; j < design.Length; j++)
            {
                sum += design[i] * state.Covariance[i, j] * design[j];
            }
        }

        return sum;
    }

    private static void AssertClose(double expected, double actual) =>
        Assert.Equal(expected, actual, Tolerance * Math.Max(1, Math.Abs(expected)));
}
