// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Evaluates a model at one position.</summary>
internal static class Density
{
    /// <summary>Returns the log density, then its derivative for each coordinate.</summary>
    internal static double[] Evaluate(Model model, params double[] position)
    {
        var gradient = new double[position.Length];
        return [model.Compile().Evaluate(position, gradient), .. gradient];
    }
}
