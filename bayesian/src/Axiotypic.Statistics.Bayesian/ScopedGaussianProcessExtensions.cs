// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Exact curves in a model scope, with inputs and observations of any number type.</summary>
/// <remarks>Each number converts to a double once. The conversion can round large integers and decimals.</remarks>
public static class ScopedGaussianProcessExtensions
{
    /// <summary>Declares an exact latent curve at the supplied inputs in this scope.</summary>
    public static GaussianProcess GaussianProcess<T>(this ModelScope scope, string name, ReadOnlySpan<T> inputs,
        Expr lengthScale, Expr variance, GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential,
        double jitter = 0) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(scope);
        return scope.GaussianProcess(name, NumericValues.ToDoubles(inputs, nameof(inputs)), lengthScale, variance,
            kernel, jitter);
    }

    /// <summary>Registers the joint likelihood of a Gaussian process in this scope.</summary>
    public static void ObserveGaussianProcess<TInput, TObserved>(this ModelScope scope, string name,
        ReadOnlySpan<TInput> inputs, ReadOnlySpan<TObserved> observed, Expr lengthScale, Expr variance, Expr noiseVariance,
        Expr? mean = null, GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential, double jitter = 0)
        where TInput : struct, INumberBase<TInput> where TObserved : struct, INumberBase<TObserved>
    {
        ArgumentNullException.ThrowIfNull(scope);
        scope.ObserveGaussianProcess(name, NumericValues.ToDoubles(inputs, nameof(inputs)),
            NumericValues.ToDoubles(observed, nameof(observed)), lengthScale, variance, noiseVariance, mean, kernel, jitter);
    }
}
