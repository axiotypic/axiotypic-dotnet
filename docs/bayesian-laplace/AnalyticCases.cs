// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Bayesian;

namespace LaplaceTrial;

/// <summary>Compiled models whose posterior is known exactly.</summary>
internal static class AnalyticCases
{
    /// <summary>
    /// Normal components at points along the diagonal of the space, given by weight, center and standard deviation. Every
    /// orthogonal direction is an independent standard normal.
    /// </summary>
    internal static CompiledModel Mixture(int dimensions, params (double Weight, double Mean, double Sd)[] parts)
    {
        var model = new Model();
        var x = model.FreeParameter("x", new Dimension("axis", dimensions));
        var row = Enumerable.Repeat(1 / Math.Sqrt(dimensions), dimensions).ToArray();
        var t = Functions.Dot(new ReadOnlyTensorSpan<double>(row, [1, dimensions]), x);
        var terms = Array.ConvertAll(parts, part =>
        {
            var z = (t - part.Mean) / part.Sd;
            return Math.Log(part.Weight / part.Sd) - (0.5 * z * z);
        });
        model.AddLogDensity(Functions.LogSumExp(Functions.Concat(terms)));
        if (dimensions > 1)
        {
            model.AddLogDensity(-0.5 * (Functions.Sum(x * x) - Functions.Sum(t * t)));
        }

        return model.Compile();
    }
}
