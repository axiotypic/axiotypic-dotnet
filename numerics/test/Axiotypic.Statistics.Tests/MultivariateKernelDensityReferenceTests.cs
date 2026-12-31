// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Compares joint densities with values that mpmath calculates with 60 digits and SciPy confirms. The expected values
/// come from <c>ReferenceValues/multivariate_kernel_density.py</c>.
/// </summary>
public sealed class MultivariateKernelDensityReferenceTests
{
    // The expected values are exact to the last digit. The tolerance allows about 4,500 roundings of a double. An error
    // in a logarithm is the relative error of the density.
    private const double Tolerance = 1e-12;

    // The first two columns leave only about 1e-5 of the third, so rounding in the columns has more effect in that
    // direction. This allows for three more digits.
    private const double NearlyDependentTolerance = 1e-9;

    private static readonly JsonElement s_cases =
        ReferenceFile.Load("multivariate_kernel_density.json").GetProperty("cases");

    public static TheoryData<string> Cases => ReferenceFile.Names(s_cases);

    [Theory]
    [MemberData(nameof(Cases))]
    public void LogDensitiesMatchTheirDefinition(string name)
    {
        var entry = ReferenceFile.Find(s_cases, name);
        var columns = entry.GetProperty("columnCount").GetInt32();
        var observations = ReferenceFile.Doubles(entry.GetProperty("observations"));
        var points = ReferenceFile.Doubles(entry.GetProperty("points"));
        var expected = ReferenceFile.Doubles(entry.GetProperty("logDensities"));
        var factor = entry.GetProperty("bandwidthFactor");
        var table = new ReadOnlyTensorSpan<double>(observations, [observations.Length / columns, columns]);
        var density = factor.ValueKind == JsonValueKind.Null
            ? MultivariateKernelDensity.Fit(table)
            : MultivariateKernelDensity.Fit(table, factor.GetDouble());
        var actual = new double[expected.Length];
        density.LogDensity(new ReadOnlyTensorSpan<double>(points, [expected.Length, columns]), actual);

        var tolerance = name == "nearly_dependent" ? NearlyDependentTolerance : Tolerance;
        Assert.Equal(columns, density.Dimension);
        Assert.Equal(observations.Length / columns, density.ObservationCount);
        Assert.Equal(entry.GetProperty("expectedFactor").GetDouble(), density.BandwidthFactor, 1e-15);
        Assert.Equal(expected, actual, (x, y) => Math.Abs(x - y) <= tolerance * Math.Max(1, Math.Abs(x)));
    }
}
