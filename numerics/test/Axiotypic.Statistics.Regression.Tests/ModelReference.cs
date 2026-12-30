// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Regression;

/// <summary>
/// One case of the results in <c>ReferenceValues</c>. A path such as <c>wald.pValue</c> names a field inside another,
/// and <c>covariance.1.2</c> an element of a matrix. Each check allows an absolute difference.
/// </summary>
internal sealed class ModelReference
{
    private static readonly JsonElement s_linear = Cases("linear_models.json");
    private static readonly JsonElement s_mixed = Cases("mixed_models.json");
    private static readonly JsonElement s_countMixed = Cases("count_mixed.json");
    private static readonly JsonElement s_robust = Cases("robust_errors.json");
    private static readonly JsonElement s_cosine = Cases("cosine_errors.json");

    private readonly string _name;
    private readonly JsonElement _case;

    private ModelReference(JsonElement cases, string name)
    {
        _name = name;
        _case = ReferenceFile.Find(cases, name);
    }

    /// <summary>Finds a result of glm or lm, which <c>linear_models.R</c> writes.</summary>
    internal static ModelReference Linear(string name) => new(s_linear, name);

    /// <summary>Finds a result of lme4, lmerTest or pbkrtest, which <c>mixed_models.R</c> writes.</summary>
    internal static ModelReference Mixed(string name) => new(s_mixed, name);

    /// <summary>Finds a pair of Poisson fits from glmmTMB and MixedModels.jl.</summary>
    internal static ModelReference CountMixed(string name) => new(s_countMixed, name);

    /// <summary>Finds a result of sandwich, which <c>robust_errors.R</c> writes.</summary>
    internal static ModelReference Robust(string name) => new(s_robust, name);

    /// <summary>Gets the names of every case that <c>robust_errors.R</c> writes, in order.</summary>
    internal static string[] RobustNames() => Names(s_robust);

    /// <summary>Finds a result of the equal-weighted cosine method, which <c>cosine_errors.py</c> writes.</summary>
    internal static ModelReference Cosine(string name) => new(s_cosine, name);

    /// <summary>Gets the names of every case that <c>cosine_errors.py</c> writes, in order.</summary>
    internal static string[] CosineNames() => Names(s_cosine);

    internal double[] Vector(string path) => ReferenceFile.Doubles(Field(path));

    internal double Number(string path) => Field(path).GetDouble();

    internal void Check(string path, double actual, double tolerance) => Check(path, Number(path), actual, tolerance);

    internal void CheckVector(string path, ReadOnlySpan<double> actual, double tolerance)
    {
        var expected = ReferenceFile.Doubles(Field(path));
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Check($"{path}[{i}]", expected[i], actual[i], tolerance);
        }
    }

    /// <summary>Checks a matrix after it multiplies each row and column by its unit, if there are units.</summary>
    internal void CheckMatrix(string path, ReadOnlyTensorSpan<double> actual, double tolerance,
        ReadOnlySpan<double> units = default)
    {
        var rows = Field(path);
        Assert.Equal(rows.GetArrayLength(), actual.Lengths[0]);
        for (var i = 0; i < actual.Lengths[0]; i++)
        {
            var expected = ReferenceFile.Doubles(rows[i]);
            Assert.Equal(expected.Length, actual.Lengths[1]);
            for (var j = 0; j < expected.Length; j++)
            {
                var value = units.IsEmpty ? actual[i, j] : actual[i, j] * units[i] * units[j];
                Check($"{path}[{i}, {j}]", expected[j], value, tolerance);
            }
        }
    }

    private static string[] Names(JsonElement cases) =>
        [.. cases.EnumerateArray().Select(item => item.GetProperty("name").GetString()!)];

    private static JsonElement Cases(string file) => ReferenceFile.Load(file).GetProperty("cases");

    private JsonElement Field(string path)
    {
        return path.Split('.').Aggregate(_case, (element, field) => element.ValueKind == JsonValueKind.Array
            ? element[int.Parse(field, CultureInfo.InvariantCulture)] : element.GetProperty(field));
    }

    private void Check(string path, double expected, double actual, double tolerance)
    {
        Assert.True(Math.Abs(actual - expected) <= tolerance,
            $"{_name}.{path}: the reference is {expected:R}, got {actual:R}. The tolerance is {tolerance:R}.");
    }
}
