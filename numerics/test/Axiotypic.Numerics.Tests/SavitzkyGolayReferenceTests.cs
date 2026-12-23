// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics;

public sealed class SavitzkyGolayReferenceTests
{
    private static readonly JsonElement s_cases = ReferenceFile.Load("savitzky_golay.json").GetProperty("cases");

    public static TheoryData<string> Cases => ReferenceFile.Names(s_cases);

    public static TheoryData<string, string, SavitzkyGolayMode> Filters
    {
        get
        {
            var data = new TheoryData<string, string, SavitzkyGolayMode>();
            foreach (var test in s_cases.EnumerateArray())
            {
                foreach (var mode in Enum.GetValues<SavitzkyGolayMode>())
                {
                    var key = mode == SavitzkyGolayMode.Interpolate ? "interp" : mode.ToString().ToLowerInvariant();
                    if (test.TryGetProperty(key, out _))
                    {
                        data.Add(test.GetProperty("name").GetString()!, key, mode);
                    }
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void DotProductWeightsMatchSciPyAndNumPy(string name)
    {
        var test = ReferenceFile.Find(s_cases, name);
        var filter = Create(test);
        var positions = ReferenceFile.Doubles(test.GetProperty("positions"));
        var weights = ReferenceFile.Doubles(test.GetProperty("weights"));
        Assert.Equal(positions.Length * filter.WindowLength, weights.Length);
        for (var i = 0; i < positions.Length; i++)
        {
            var row = weights.AsSpan(i * filter.WindowLength, filter.WindowLength);
            var actual = filter.GetCoefficients(positions[i]);
            // SciPy solves in unscaled powers. Its longest off-center designs
            // have greater rounding error than a centered and scaled fit.
            Close(row, actual, filter.WindowLength == 31 ? 1e-10 : 2e-12);
            if (positions[i] == (filter.WindowLength - 1) * 0.5)
            {
                Assert.Equal(actual, filter.Coefficients.ToArray());
            }
        }
    }

    [Theory]
    [MemberData(nameof(Filters))]
    public void WholeSignalMatchesSciPyAndNumPy(string name, string key, SavitzkyGolayMode mode)
    {
        var test = ReferenceFile.Find(s_cases, name);
        var filter = Create(test);
        var values = ReferenceFile.Doubles(test.GetProperty("values"));
        var expected = ReferenceFile.Doubles(test.GetProperty(key));
        var constant = test.GetProperty("constantValue").GetDouble();
        var result = filter.Filter(values, mode, constant);
        Close(expected, result, 2e-12);
        var destination = new double[values.Length + 1];
        destination[^1] = 123;
        filter.Filter(values, destination, mode, constant);
        Assert.Equal(result, destination[..^1]);
        Assert.Equal(123, destination[^1]);
        Assert.Equal(ReferenceFile.Doubles(test.GetProperty("values")), values);
        filter.Filter(values, values, mode, constant);
        Assert.Equal(result, values);
    }

    private static SavitzkyGolay Create(JsonElement test) => SavitzkyGolay.Create(
        test.GetProperty("window").GetInt32(), test.GetProperty("degree").GetInt32(),
        test.GetProperty("derivative").GetInt32(), test.GetProperty("delta").GetDouble());

    private static void Close(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual, double tolerance)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], tolerance * Math.Max(1, Math.Abs(expected[i])));
        }
    }
}
