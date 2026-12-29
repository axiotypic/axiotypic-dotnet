// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics;

/// <summary>Fits regressions with a factored design. The solver knows only the least-squares problem.</summary>
internal static class RegressionSolver
{
    /// <inheritdoc cref="LeastSquares.SolveRegression"/>
    public static MultipleLinearRegressionResult Fit<T>(this LeastSquares solver, ReadOnlySpan<T> response, bool correct = true,
        ReadOnlySpan<double> removed = default, bool? restore = null, bool isNoise = false,
        double allowed = RegressionRounding.Largest) where T : struct, INumberBase<T>
    {
        var fit = solver.SolveRegression(response, correct, removed, restore, isNoise, allowed);
        return new MultipleLinearRegressionResult(
            fit.Solution, fit.HasIntercept, fit.Origins, fit.Exponents, fit.Factor, fit.Lengths);
    }

    public static MultipleLinearRegressionPredictor FitPredictor<T>(this LeastSquares solver, ReadOnlySpan<T> response)
        where T : struct, INumberBase<T>
    {
        var fit = solver.SolvePredictor(response);
        return new MultipleLinearRegressionPredictor(fit.Estimates, fit.HasIntercept, fit.Origins, fit.Exponents);
    }
}
