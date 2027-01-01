// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.Numerics;
using Xunit.Sdk;

namespace Axiotypic.Statistics.Bayesian;

// Compares the models of PublishedPosteriorTests with Stan's versions at fixed points, without sampling. The points and
// the limit were fixed before the first comparison. If a check fails, look for the cause and do not raise the limit.
public sealed class PublishedGradientTests
{
    // The limit of the comparison with PyMC in bayesian/benchmarks. Every difference is relative to the largest of the
    // numbers that it belongs to, or to 1.
    private const double Limit = 1e-8;

    private static readonly JsonElement s_reference = ReferenceFile.Load("stan_gradients.json");
    private static readonly JsonElement s_cases = s_reference.GetProperty("cases");
    private static readonly JsonElement s_published = ReferenceFile.Load("published_posteriors.json");

    public static TheoryData<string> Names => ReferenceFile.Names(s_cases);

    [Fact]
    public void EveryPublishedPosteriorHasGradients()
    {
        Assert.Equal(PublishedPosteriorTests.Names.Select(row => row.Data), Names.Select(row => row.Data));
        Assert.Equal(s_published.GetProperty("commit").GetString(), s_reference.GetProperty("commit").GetString());
        // With fewer points near the posterior, the deliberate errors would have less to fail at.
        Assert.Equal(5, s_reference.GetProperty("near").GetInt32());
        Assert.All(s_cases.EnumerateArray(), test =>
        {
            Assert.Equal(10, test.GetProperty("positions").GetArrayLength());
            Assert.Equal(10, test.GetProperty("logDensities").GetArrayLength());
            Assert.Equal(10, test.GetProperty("gradients").GetArrayLength());
            Assert.Equal(10, test.GetProperty("values").GetArrayLength());
        });
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void GradientsMatchStan(string name)
    {
        var points = Evaluate(name, PublishedPosteriorTests.Build(name, Data(name)));
        Assert.All(points, point => Assert.InRange(Gap(point.Expected, point.Gradient), 0, Limit));
    }

    // Our density and Stan's can differ by a constant, such as the log 2 of a half-normal prior.
    [Theory]
    [MemberData(nameof(Names))]
    public void DifferencesInLogDensityMatchStan(string name)
    {
        var points = Evaluate(name, PublishedPosteriorTests.Build(name, Data(name)));
        var expected = ReferenceFile.Doubles(ReferenceFile.Find(s_cases, name).GetProperty("logDensities"));
        Assert.All(points.Index().Skip(1), point =>
        {
            var difference = point.Item.LogDensity - points[0].LogDensity;
            var scale = Math.Max(1, Math.Max(Math.Abs(expected[0]), Math.Abs(expected[point.Index])));
            Assert.Equal(expected[point.Index] - expected[0], difference, Limit * scale);
        });
    }

    // Stan also gives the value of each parameter, so this checks that a coordinate means the same in both programs.
    [Theory]
    [MemberData(nameof(Names))]
    public void ParametersMatchStan(string name)
    {
        var test = ReferenceFile.Find(s_cases, name);
        var model = PublishedPosteriorTests.Build(name, Data(name)).Compile();
        string[] labels = [.. Strings(test.GetProperty("parameters"))];
        foreach (var (point, position) in Positions(test, model).Index())
        {
            var values = Values(model, position);
            double[] ours = [.. labels.Select(label =>
            {
                var (parameter, element) = Split(label);
                return values[parameter == "f_tilde" ? "f.z" : parameter][element];
            })];
            Assert.InRange(Gap(ReferenceFile.Doubles(test.GetProperty("values")[point]), ours), 0, Limit);
        }
    }

    // The comparison of draws misses these errors. Far from the posterior the data can hide them from this check too, so
    // every point near it must find them.
    [Theory]
    [InlineData("sblrc-blr", 1.1, false)]
    [InlineData("sblrc-blr", 1, true)]
    [InlineData("kidiq-kidscore_momiq", 1.1, false)]
    [InlineData("kidiq-kidscore_momiq", 1, true)]
    [InlineData(PublishedRadon.Name, 1.1, false)]
    [InlineData(PublishedRadon.Name, 1, true)]
    public void AWrongPriorScaleOrAnOmittedJacobianFails(string name, double priorFactor, bool omitJacobian)
    {
        var data = Data(name);
        var model = name switch
        {
            "sblrc-blr" => PublishedPosteriorTests.LinearRegression(data, priorFactor, omitJacobian),
            "kidiq-kidscore_momiq" => PublishedPosteriorTests.KidScore(data, false, priorFactor, omitJacobian),
            _ => PublishedRadon.Build(data, priorFactor, omitJacobian),
        };
        var near = Evaluate(name, model).Take(s_reference.GetProperty("near").GetInt32());
        Assert.All(near, point => Assert.True(Gap(point.Expected, point.Gradient) > Limit));
    }

    // LINQ's Max ignores a NaN beside a number, so a broken derivative or parameter could pass.
    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void AGapNeedsFiniteValues(double value)
    {
        Assert.Equal(0.25, Gap([1, 2], [1, 2.5]));
        Assert.ThrowsAny<XunitException>(() => Gap([1, 2], [1, value]));
        Assert.ThrowsAny<XunitException>(() => Gap([1, value], [1, 2]));
        Assert.ThrowsAny<XunitException>(() => Gap([1, value], [1, value]));
    }

    private static JsonElement Data(string name) =>
        ReferenceFile.Find(s_published.GetProperty("cases"), name).GetProperty("data");

    /// <summary>Evaluates our model at every point, with the gradient in Stan's order.</summary>
    private static List<Point> Evaluate(string name, Model model)
    {
        var test = ReferenceFile.Find(s_cases, name);
        var target = model.Compile();
        var order = Order(test, target);
        var points = new List<Point>();
        foreach (var (index, position) in Positions(test, target).Index())
        {
            var gradient = new double[position.Length];
            var value = target.Evaluate(position, gradient);
            points.Add(new(value, [.. order.Select(i => gradient[i])],
                ReferenceFile.Doubles(test.GetProperty("gradients")[index])));
        }

        return points;
    }

    /// <summary>Gets Stan's points in the order of our coordinates.</summary>
    private static IEnumerable<double[]> Positions(JsonElement test, CompiledModel model)
    {
        var order = Order(test, model);
        foreach (var point in test.GetProperty("positions").EnumerateArray())
        {
            var position = new double[order.Length];
            foreach (var (value, index) in ReferenceFile.Doubles(point).Zip(order))
            {
                position[index] = value;
            }

            yield return position;
        }
    }

    /// <summary>Finds our coordinate for each of Stan's by its name.</summary>
    private static int[] Order(JsonElement test, CompiledModel model)
    {
        int[] order = [.. Strings(test.GetProperty("coordinates")).Select(label =>
        {
            var (name, element) = label switch
            {
                // Stan's ordered vector has these coordinates: the first value and the logarithm of the gap.
                "mu.1" => ("low", 0),
                "mu.2" => ("log_gap", 0),
                _ => Split(label),
            };
            var parameter = model.Parameters.Single(p => p.Name == (name == "f_tilde" ? "f.z" : name));
            Assert.InRange(element, 0, parameter.Length - 1);
            return parameter.Offset + element;
        })];
        Assert.Equal(Enumerable.Range(0, model.CoordinateCount), order.Order());
        return order;
    }

    // Stan writes the third element of f as f.3.
    private static (string Name, int Element) Split(string label)
    {
        var parts = label.Split('.');
        return (parts[0], parts.Length == 1 ? 0 : int.Parse(parts[1], CultureInfo.InvariantCulture) - 1);
    }

    private static Dictionary<string, double[]> Values(CompiledModel model, double[] position)
    {
        var values = model.Parameters.ToDictionary(p => p.Name, p => position.AsSpan(p.Offset, p.Length).ToArray()
            .Select(value => VariableDraws.FromCoordinate(value, p.Transform, p.Bounds)).ToArray());
        var outputs = model.Outputs.Select(o =>
            new VariableDraws(1, 1, o.Name, o.Expression.Length, o.Dimension, null, true)).ToArray();
        model.EvaluateOutputs(position, new double[model.OutputWorkspaceLength], outputs, 0, 0, 0);
        foreach (var output in outputs)
        {
            values.Add(output.Name, output.Row(0, 0).ToArray());
        }

        return values;
    }

    private static IEnumerable<string> Strings(JsonElement array) => array.EnumerateArray().Select(e => e.GetString()!);

    private static double Gap(double[] expected, double[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        Assert.All(expected.Concat(actual), value => Assert.True(double.IsFinite(value)));
        return expected.Zip(actual, (x, y) => Math.Abs(x - y)).Max() / Math.Max(1, expected.Max(Math.Abs));
    }

    private sealed record Point(double LogDensity, double[] Gradient, double[] Expected);
}
