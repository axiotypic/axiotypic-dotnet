// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Bayesian;

/// <summary>Gaussian process methods that have optional settings, for numbers of any type.</summary>
/// <remarks>
/// Each method converts its numbers to doubles once and then calls the <see cref="double"/> method of the same name. The
/// conversion can round, for example a large <see cref="long"/> or a <see cref="decimal"/>. In C# these are extension
/// members, so a call that the <see cref="double"/> method accepts never reaches them. F# has no static extension
/// members from C#, so it calls <c>GaussianProcessExtensions.Condition</c>.
/// </remarks>
public static class GaussianProcessExtensions
{
    /// <summary>Declares an exact latent curve at inputs of any number type.</summary>
    /// <inheritdoc cref="Model.GaussianProcess(string, ReadOnlySpan{double}, Expr, Expr, GaussianProcessKernel, double)"/>
    /// <exception cref="ArgumentException">An input is missing, not finite or out of range for a double.</exception>
    public static GaussianProcess GaussianProcess<T>(this Model model, string name, ReadOnlySpan<T> inputs,
        Expr lengthScale, Expr variance, GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential,
        double jitter = 0) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.GaussianProcess(name, NumericValues.ToDoubles(inputs, nameof(inputs)), lengthScale, variance, kernel, jitter);
    }

    /// <summary>Declares an exact latent curve in a scope, at inputs of any number type.</summary>
    /// <inheritdoc cref="GaussianProcess{T}(Model, string, ReadOnlySpan{T}, Expr, Expr, GaussianProcessKernel, double)"/>
    public static GaussianProcess GaussianProcess<T>(this ModelScope scope, string name, ReadOnlySpan<T> inputs,
        Expr lengthScale, Expr variance, GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential,
        double jitter = 0) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(scope);
        return scope.GaussianProcess(name, NumericValues.ToDoubles(inputs, nameof(inputs)), lengthScale, variance, kernel, jitter);
    }

    /// <summary>Integrates out a Gaussian process, with inputs and observations of any number type.</summary>
    /// <inheritdoc cref="Model.ObserveGaussianProcess(string, ReadOnlySpan{double}, ReadOnlySpan{double}, Expr, Expr, Expr, Expr?, GaussianProcessKernel, double)"/>
    /// <exception cref="ArgumentException">A value is missing, not finite or out of range for a double.</exception>
    public static void ObserveGaussianProcess<TInput, TObserved>(this Model model, string name,
        ReadOnlySpan<TInput> inputs, ReadOnlySpan<TObserved> observed, Expr lengthScale, Expr variance, Expr noiseVariance,
        Expr? mean = null, GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential, double jitter = 0)
        where TInput : struct, INumberBase<TInput> where TObserved : struct, INumberBase<TObserved>
    {
        ArgumentNullException.ThrowIfNull(model);
        model.ObserveGaussianProcess(name, NumericValues.ToDoubles(inputs, nameof(inputs)),
            NumericValues.ToDoubles(observed, nameof(observed)), lengthScale, variance, noiseVariance, mean, kernel, jitter);
    }

    /// <summary>Integrates out a Gaussian process in a scope, with inputs and observations of any number type.</summary>
    /// <inheritdoc cref="ObserveGaussianProcess{TInput, TObserved}(Model, string, ReadOnlySpan{TInput}, ReadOnlySpan{TObserved}, Expr, Expr, Expr, Expr?, GaussianProcessKernel, double)"/>
    public static void ObserveGaussianProcess<TInput, TObserved>(this ModelScope scope, string name,
        ReadOnlySpan<TInput> inputs, ReadOnlySpan<TObserved> observed, Expr lengthScale, Expr variance, Expr noiseVariance,
        Expr? mean = null, GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential, double jitter = 0)
        where TInput : struct, INumberBase<TInput> where TObserved : struct, INumberBase<TObserved>
    {
        ArgumentNullException.ThrowIfNull(scope);
        scope.ObserveGaussianProcess(name, NumericValues.ToDoubles(inputs, nameof(inputs)),
            NumericValues.ToDoubles(observed, nameof(observed)), lengthScale, variance, noiseVariance, mean, kernel, jitter);
    }

    /// <summary>Conditions a named marginal Gaussian process at query points of any number type.</summary>
    /// <inheritdoc cref="Model.PredictGaussianProcess(string, ParameterDraws, ReadOnlySpan{double}, Expr?, ulong?, CancellationToken)"/>
    /// <exception cref="ArgumentException">A query point is missing, not finite or out of range for a double.</exception>
    public static Predictions PredictGaussianProcess<T>(this Model model, string name, ParameterDraws source,
        ReadOnlySpan<T> query, Expr? queryMean = null, ulong? seed = null, CancellationToken cancellationToken = default)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.PredictGaussianProcess(name, source, NumericValues.Query(query), queryMean, seed,
            cancellationToken);
    }

    extension(GaussianProcess)
    {
        /// <summary>Conditions on inputs and observations of any number type, with fixed hyperparameters.</summary>
        /// <inheritdoc cref="GaussianProcess.Condition(ReadOnlySpan{double}, ReadOnlySpan{double}, double, double, double, double, GaussianProcessKernel, double)"/>
        /// <exception cref="ArgumentException">A value is missing, not finite or out of range for a double.</exception>
        public static ConditionedGaussianProcess Condition<TInput, TObserved>(ReadOnlySpan<TInput> inputs,
            ReadOnlySpan<TObserved> observed, double lengthScale, double variance, double noiseVariance, double mean = 0,
            GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential, double jitter = 0)
            where TInput : struct, INumberBase<TInput> where TObserved : struct, INumberBase<TObserved> =>
            Bayesian.GaussianProcess.Condition(NumericValues.ToDoubles(inputs, nameof(inputs)),
                NumericValues.ToDoubles(observed, nameof(observed)), lengthScale, variance, noiseVariance, mean, kernel, jitter);
    }
}
