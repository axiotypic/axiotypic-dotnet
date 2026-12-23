// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;

namespace Axiotypic.Numerics.Regression;

/// <summary>
/// One case of the R results in <c>ReferenceValues</c>. A path such as <c>wald.pValue</c> names a field inside another,
/// and <c>covariance.1.2</c> an element of a matrix. Each check allows an absolute difference.
/// </summary>
internal sealed class ModelReference
{
    private static readonly JsonElement s_linear = Cases("linear_models.json");
    private static readonly JsonElement s_mixed = Cases("mixed_models.json");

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

    internal void CheckMatrix(string path, Func<int, int, double> actual, double tolerance)
    {
        var rows = Field(path);
        for (var i = 0; i < rows.GetArrayLength(); i++)
        {
            var expected = ReferenceFile.Doubles(rows[i]);
            for (var j = 0; j < expected.Length; j++)
            {
                Check($"{path}[{i}, {j}]", expected[j], actual(i, j), tolerance);
            }
        }
    }

    private static JsonElement Cases(string file) => ReferenceFile.Load(file).GetProperty("cases");

    private JsonElement Field(string path)
    {
        return path.Split('.').Aggregate(_case, (element, field) => element.ValueKind == JsonValueKind.Array
            ? element[int.Parse(field, CultureInfo.InvariantCulture)] : element.GetProperty(field));
    }

    private void Check(string path, double expected, double actual, double tolerance)
    {
        Assert.True(Math.Abs(actual - expected) <= tolerance,
            $"{_name}.{path}: R gives {expected:R}, got {actual:R}. The tolerance is {tolerance:R}.");
    }
}
