// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>The function that turns a dose into the predictor of a model, such as its logarithm.</summary>
/// <remarks>
/// A model of a dose is often linear in the log of the dose and not in the dose. <see cref="InverseResponse"/> solves
/// such a model for the transformed dose and uses this object to turn the results into doses. It must be the same
/// transform that made the predictor.
/// </remarks>
/// <example>
/// <code language="csharp">
/// using Axiotypic.Statistics.Regression;
///
/// double transformed = DoseTransform.Log.Transform(0.24);  // about -1.43
/// double dose = DoseTransform.Log.GetDose(transformed);     // 0.24
/// </code>
/// </example>
public sealed class DoseTransform
{
    private readonly Func<double, double> _transform;
    private readonly Func<double, double> _dose;
    private readonly Func<double, double> _derivative;
    private readonly double _lowestTransformed;
    private readonly double _highestTransformed;

    private DoseTransform(string name, Func<double, double> transform, Func<double, double> dose,
        Func<double, double> derivative, double lowestDose, double highestDose)
    {
        (Name, _transform, _dose, _derivative) = (name, transform, dose, derivative);
        (LowestDose, HighestDose) = (lowestDose, highestDose);
        (_lowestTransformed, _highestTransformed) = (transform(lowestDose), transform(highestDose));
    }

    /// <summary>Gets the transform that leaves a dose as it is. A dose can then be any number.</summary>
    public static DoseTransform Identity { get; } =
        new("identity", dose => dose, transformed => transformed, _ => 1, double.NegativeInfinity, double.PositiveInfinity);

    /// <summary>Gets the natural logarithm. A dose is then positive.</summary>
    /// <remarks>
    /// For logarithms to base 10 use <see cref="Custom"/>. The natural logarithm would give wrong doses for such a
    /// predictor.
    /// </remarks>
    public static DoseTransform Log { get; } = new("log", Math.Log, Math.Exp, Math.Exp, 0, double.PositiveInfinity);

    /// <summary>Creates another transform from three functions.</summary>
    /// <remarks>
    /// <para>
    /// The transform must always rise or always fall between the two limits. It must also have a value or an infinite
    /// limit at each of them. The functions must return the same value each time. An exception from a function reaches
    /// the caller.
    /// </para>
    /// The other two functions get only transformed doses between those of the limits.
    /// </remarks>
    /// <param name="name">A name for messages.</param>
    /// <param name="transform">Gets the transformed dose of a dose.</param>
    /// <param name="dose">Gets the dose of a transformed dose. It is the inverse of
    /// <paramref name="transform"/>.</param>
    /// <param name="derivative">Gets the derivative of the dose by the transformed dose, at a transformed dose.</param>
    /// <param name="lowestDose">The lower limit of the possible doses.</param>
    /// <param name="highestDose">The upper limit of the possible doses.</param>
    /// <exception cref="ArgumentException">The name is empty or only white space, the limits are not in order, or the
    /// transform does not have a different value at each.</exception>
    /// <example>
    /// <code language="csharp">
    /// using System;
    /// using Axiotypic.Statistics.Regression;
    ///
    /// var log10 = DoseTransform.Custom("log10", Math.Log10, w => Math.Pow(10, w), w => Math.Log(10) * Math.Pow(10, w));
    /// double dose = log10.GetDose(2); // 100
    /// </code>
    /// </example>
    public static DoseTransform Custom(string name, Func<double, double> transform, Func<double, double> dose,
        Func<double, double> derivative, double lowestDose = 0, double highestDose = double.PositiveInfinity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(transform);
        ArgumentNullException.ThrowIfNull(dose);
        ArgumentNullException.ThrowIfNull(derivative);
        if (!(lowestDose < highestDose))
        {
            throw new ArgumentException("The lowest dose must be below the highest dose.", nameof(lowestDose));
        }

        var result = new DoseTransform(name, transform, dose, derivative, lowestDose, highestDose);
        return result._lowestTransformed < result._highestTransformed || result._lowestTransformed > result._highestTransformed
            ? result
            : throw new ArgumentException("The transform must have a different value at each limit of the doses.", nameof(transform));
    }

    /// <summary>Gets the name used in messages.</summary>
    public string Name { get; }

    /// <summary>Gets the lower limit of the possible doses. It need not be a possible dose itself.</summary>
    public double LowestDose { get; }

    /// <summary>Gets the upper limit of the possible doses. It need not be a possible dose itself.</summary>
    public double HighestDose { get; }

    /// <summary>Gets the predictor of a dose.</summary>
    /// <param name="dose">A dose. NaN gives NaN.</param>
    /// <exception cref="ArgumentOutOfRangeException">The dose is outside the limits, or its transformed value is not
    /// finite.</exception>
    public double Transform(double dose)
    {
        if (double.IsNaN(dose))
        {
            return double.NaN;
        }

        var transformed = dose >= LowestDose && dose <= HighestDose ? TransformEnd(dose) : double.NaN;
        return double.IsFinite(transformed) ? transformed
            : throw new ArgumentOutOfRangeException(nameof(dose), dose, $"The {this} transform has no finite value for this dose.");
    }

    /// <summary>Gets the dose of a predictor.</summary>
    /// <param name="transformed">A transformed dose. NaN gives NaN.</param>
    /// <returns>The dose. It is infinity if it is too large for a double.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No possible dose has this value.</exception>
    /// <exception cref="InvalidOperationException">A custom function gives a number outside the limits.</exception>
    public double GetDose(double transformed)
    {
        if (double.IsNaN(transformed))
        {
            return double.NaN;
        }

        return double.IsFinite(transformed) && HasDose(transformed) ? GetDoseOrLimit(transformed)
            : throw new ArgumentOutOfRangeException(nameof(transformed), transformed, $"No dose has this value of the {this} transform.");
    }

    /// <summary>Returns the name.</summary>
    public override string ToString() => Name;

    internal bool IsIncreasing => _lowestTransformed < _highestTransformed;

    /// <summary>Gets the limits of the transformed doses, in order.</summary>
    internal (double Lowest, double Highest) TransformedRange => IsIncreasing
        ? (_lowestTransformed, _highestTransformed) : (_highestTransformed, _lowestTransformed);

    /// <summary>Whether a transformed dose is between the limits, or at one of them.</summary>
    internal bool HasDose(double transformed) =>
        transformed >= TransformedRange.Lowest && transformed <= TransformedRange.Highest;

    /// <summary>Gets the transformed value of a possible dose or of a limit of the doses, which can be
    /// infinite.</summary>
    internal double TransformEnd(double dose)
    {
        if (dose == LowestDose || dose == HighestDose)
        {
            return dose == LowestDose ? _lowestTransformed : _highestTransformed;
        }

        var transformed = _transform(dose);
        return HasDose(transformed) ? transformed
            : throw new InvalidOperationException(
                $"The {this} transform of the dose {dose} is not between those of its limits. It must always rise or always fall.");
    }

    /// <summary>Gets the doses between two transformed values that are in order.</summary>
    internal DoseRange GetDoses(double lower, double upper)
    {
        var (first, last) = (GetDoseOrLimit(lower), GetDoseOrLimit(upper));
        var doses = IsIncreasing ? new DoseRange(first, last) : new DoseRange(last, first);
        return doses.Lower <= doses.Upper ? doses
            : throw new InvalidOperationException($"The {this} transform does not always rise or always fall.");
    }

    /// <summary>Gets how much the dose changes with the transformed dose, without the sign.</summary>
    internal double GetRate(double transformed)
    {
        var rate = Math.Abs(_derivative(transformed));
        return !double.IsNaN(rate) ? rate
            : throw new InvalidOperationException($"The {this} transform has no derivative at {transformed}.");
    }

    private double GetDoseOrLimit(double transformed)
    {
        if (transformed == _lowestTransformed || transformed == _highestTransformed)
        {
            return transformed == _lowestTransformed ? LowestDose : HighestDose;
        }

        var dose = _dose(transformed);
        return dose >= LowestDose && dose <= HighestDose ? dose
            : throw new InvalidOperationException($"The {this} transform gives a dose outside its limits at {transformed}.");
    }
}
