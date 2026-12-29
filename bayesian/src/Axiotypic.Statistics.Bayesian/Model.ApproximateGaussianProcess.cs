// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Declares a smooth curve that approximates a Gaussian process with a squared exponential kernel.</summary>
    /// <param name="name">The name of the curve. The posterior keeps the independent normals under name.z and the
    /// coefficients, from which the curve can be rebuilt, under name.coefficients.</param>
    /// <param name="inputs">One input per row, inside the interval. Each distinct input is evaluated once.</param>
    /// <param name="basis">The interval and the number of basis functions. Leave room beyond the farthest input,
    /// now or in a later prediction, because the curve is zero at both ends.</param>
    /// <param name="lengthScale">A positive value in input units, such as a parameter with its own prior or a number.</param>
    /// <param name="variance">A positive value in squared units of the curve. Square a standard deviation.</param>
    /// <remarks>
    /// The cost of one evaluation is proportional to the number of distinct inputs times the number of basis functions.
    /// <see cref="GaussianProcess(string, ReadOnlySpan{double}, Expr, Expr, GaussianProcessKernel, double)"/> is exact and
    /// needs the cube of the number of distinct inputs. The posterior does not keep the values at the inputs. Record them
    /// with <see cref="Deterministic"/> if you need them.
    /// </remarks>
    /// <exception cref="ArgumentException">There are no inputs, a name is taken, or a parameter is not one value from this model.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An input lies outside the interval, a fixed parameter is not positive, or
    /// there are too many distinct inputs for one array of basis functions.</exception>
    public ApproximateGaussianProcess ApproximateGaussianProcess(string name, ReadOnlySpan<double> inputs,
        HilbertSpaceBasis basis, Expr lengthScale, Expr variance)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(basis);
        CheckProcessParameter(lengthScale, nameof(lengthScale));
        CheckProcessParameter(variance, nameof(variance));
        var points = new CurvePoints(basis, inputs);
        var coefficientName = name + CoefficientSuffix;
        CheckAvailable(name + ".z");
        CheckAvailable(coefficientName);

        var weights = new Expr(Operation.SpectralWeights, basis.Count, Functions.Concat(lengthScale, variance))
        {
            Weights = new SpectralWeightsNode(basis),
        };
        var z = Parameter(name + ".z", new Normal(0, 1), Dimension.ForBasis(basis, holdsCoefficients: false));
        var coefficients = Deterministic(coefficientName, new Expr(Operation.Multiply, basis.Count, weights, z,
            dimension: Dimension.ForBasis(basis, holdsCoefficients: true)));
        _outputs[^1] = _outputs[^1] with { IsCurve = true };
        return new ApproximateGaussianProcess(basis, coefficients, points);
    }

    /// <summary>Declares an approximate curve at inputs of any number type. The conversion to doubles can round.</summary>
    /// <inheritdoc cref="ApproximateGaussianProcess(string, ReadOnlySpan{double}, HilbertSpaceBasis, Expr, Expr)"/>
    [OverloadResolutionPriority(-1)]
    public ApproximateGaussianProcess ApproximateGaussianProcess<T>(string name, ReadOnlySpan<T> inputs,
        HilbertSpaceBasis basis, Expr lengthScale, Expr variance) where T : struct, INumberBase<T> =>
        ApproximateGaussianProcess(name, NumericValues.ToDoubles(inputs, nameof(inputs)), basis, lengthScale, variance);

    internal const string CoefficientSuffix = ".coefficients";
}
