// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A normal (Gaussian) distribution for measurements scattered symmetrically around a mean.</summary>
/// <remarks>
/// The standard deviation measures spread in the same units as the observations. About 68% of values fall
/// within one standard deviation of the mean and about 95% within two. For example, <c>new Normal(10, 2)</c>
/// has mean 10, standard deviation 2 and variance 4. The mean and standard deviation can vary by element.
/// </remarks>
public sealed class Normal : RealDistribution
{
    private readonly Expr _mean;
    private readonly Expr _standardDeviation;

    /// <summary>Specifies a mean and a positive standard deviation.</summary>
    /// <param name="mean">The mean, as a number or an expression.</param>
    /// <param name="standardDeviation">The standard deviation, as a number or an expression.</param>
    /// <exception cref="ArgumentNullException">An input is a null expression.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A number is not finite or the constant standard deviation is not positive.
    /// </exception>
    public Normal(DistributionInput mean, DistributionInput standardDeviation)
        : base(mean.Named(nameof(mean)), standardDeviation.Named(nameof(standardDeviation)))
    {
        _mean = Inputs[0];
        _standardDeviation = Inputs[1];
        DistributionInputs.CheckPositive(_standardDeviation, nameof(standardDeviation));
    }

    internal override string Name => "Normal";
    internal override Support Support => Support.Real;
    internal override string Range => "finite";
    internal override Expr Mean => _mean;
    internal Expr StandardDeviation => _standardDeviation;
    internal override string InputName => "scale";

    internal override (RealDistribution Standard, Expr Location, Expr Scale)? Standardize() =>
        (new Normal(0, 1), _mean, _standardDeviation);

    internal override (Expr Target, Expr Density) PriorTerms(Expr coordinates, Expr values)
    {
        var density = Functions.Sum(LogTerms(values));
        return (density, density);
    }

    internal override bool Contains(double value) => true;

    internal override Expr ObservedTerms(Expr observed) => LogTerms(observed);

    internal override bool Accepts(ReadOnlySpan<double> inputs) => inputs[1] > 0;

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng) =>
        Math.FusedMultiplyAdd(inputs[1], NormalDistribution.Standard.Sample(rng), inputs[0]);

    internal Expr LogTerms(Expr values)
    {
        var z = (values - _mean) / _standardDeviation;
        // Halve before squaring, because a density that fits can have a square that overflows.
        var terms = ((-0.5 * z) * z) - Functions.Log(_standardDeviation) - NormalDensityKernels.HalfLogTwoPi;
        return SingleNode(values, terms.GroupDimension)?.WithNamesOf(terms) ?? terms;
    }

    // Two common cases have one node that does the work of the whole formula: values with a constant mean and standard
    // deviation, and data with a common standard deviation. Fewer rows of data would gain little from vectors.
    private Expr? SingleNode(Expr values, Dimension? dimension)
    {
        if (_standardDeviation.Length != 1)
        {
            return null;
        }

        if (values.Operation != Operation.Constant)
        {
            return _mean is { Operation: Operation.Constant, Length: 1 } && _standardDeviation.Operation == Operation.Constant
                ? new Expr(Operation.NormalPrior, values.Length, values, dimension: dimension,
                    data: [_mean.Data![0], _standardDeviation.Data![0], Math.Log(_standardDeviation.Data[0])])
                : null;
        }

        return values.Length >= VectorKernels.MinimumLength && (_mean.Length == 1 || _mean.Length == values.Length)
            ? new Expr(Operation.NormalData, values.Length, _mean, _standardDeviation, values.Data, dimension: dimension)
            : null;
    }
}
