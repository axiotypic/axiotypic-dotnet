// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class ModelScope
{
    /// <summary>Declares a smooth curve in this scope that approximates a Gaussian process.</summary>
    /// <inheritdoc cref="Model.ApproximateGaussianProcess(string, ReadOnlySpan{double}, HilbertSpaceBasis, Expr, Expr)"/>
    public ApproximateGaussianProcess ApproximateGaussianProcess(string name, ReadOnlySpan<double> inputs,
        HilbertSpaceBasis basis, Expr lengthScale, Expr variance) =>
        _model.ApproximateGaussianProcess(Qualify(name), inputs, basis, lengthScale, variance);

    /// <summary>Declares an approximate curve at inputs of any number type. The conversion to doubles can round.</summary>
    /// <inheritdoc cref="ApproximateGaussianProcess(string, ReadOnlySpan{double}, HilbertSpaceBasis, Expr, Expr)"/>
    [OverloadResolutionPriority(-1)]
    public ApproximateGaussianProcess ApproximateGaussianProcess<T>(string name, ReadOnlySpan<T> inputs,
        HilbertSpaceBasis basis, Expr lengthScale, Expr variance) where T : struct, INumberBase<T> =>
        _model.ApproximateGaussianProcess(Qualify(name), inputs, basis, lengthScale, variance);
}
