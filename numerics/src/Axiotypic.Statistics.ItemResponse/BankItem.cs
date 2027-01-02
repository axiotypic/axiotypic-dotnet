// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>An item and its two values in the two-parameter logistic model.</summary>
/// <remarks>
/// The log odds of a yes are <c>Discrimination * (ability - Difficulty)</c>, for a population with a mean ability of 0 and
/// a standard deviation of 1.
/// </remarks>
public sealed class BankItem
{
    /// <summary>What turns a discrimination for a normal curve into one for a logistic curve.</summary>
    internal const double NormalMetric = 1.702;

    internal BankItem(string name, double discrimination, double difficulty, int place)
    {
        Place = place;
        Name = name;
        Discrimination = discrimination;
        Difficulty = difficulty;
    }

    /// <summary>Gets the name of the item.</summary>
    public string Name { get; }

    /// <summary>Gets the place of the item in its bank.</summary>
    internal int Place { get; }

    /// <summary>
    /// Gets the discrimination. A larger value separates people whose ability is near the difficulty more sharply.
    /// </summary>
    public double Discrimination { get; }

    /// <summary>Gets the difficulty, which is the ability that gives an even chance of a yes.</summary>
    public double Difficulty { get; }

    /// <summary>
    /// Gets the intercept, for a list that writes the log odds as <c>slope * ability + intercept</c>. The slope is
    /// <see cref="Discrimination"/>.
    /// </summary>
    public double Intercept => -Discrimination * Difficulty;

    /// <summary>Gets the discrimination divided by 1.702, for a list that leaves that factor out.</summary>
    public double NormalMetricDiscrimination => Discrimination / NormalMetric;

    /// <summary>Gets the chance of a yes from a person with this ability.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The ability is not finite.</exception>
    public double Probability(double ability)
    {
        ThrowIfNotFinite(ability);

        return ProbabilityUnchecked(ability);
    }

    /// <summary>
    /// Gets the information that the item gives at an ability, which is the square of the discrimination times the chance
    /// of a yes and the chance of a no. It is largest at the difficulty.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The ability is not finite.</exception>
    public double Information(double ability)
    {
        ThrowIfNotFinite(ability);

        return InformationUnchecked(ability);
    }

    /// <summary>Writes the name and the two values in the invariant culture.</summary>
    public override string ToString() => FormattableString.Invariant(
        $"{Name}: discrimination {Discrimination:G4}, difficulty {Difficulty:G4}");

    internal static void ThrowIfNotFinite(double ability)
    {
        if (!double.IsFinite(ability))
        {
            throw new ArgumentOutOfRangeException(nameof(ability), ability, "The ability must be finite.");
        }
    }

    internal double ProbabilityUnchecked(double ability)
    {
        // With negative log odds, e^−z could be too large for a double although the chance itself is not too small.
        var z = Discrimination * (ability - Difficulty);
        return z < 0 ? Math.Exp(z) / (1 + Math.Exp(z)) : 1 / (1 + Math.Exp(-z));
    }

    /// <summary>Gets the logarithm of the information, which is finite even if the information is too small for a double.</summary>
    internal double GetLogInformation(double ability)
    {
        var distance = Math.Abs(Discrimination * (ability - Difficulty));
        return 2 * Math.Log(Discrimination) - distance - 2 * double.LogP1(Math.Exp(-distance));
    }

    internal double InformationUnchecked(double ability)
    {
        // Work from the size of the log odds, because a chance near one would lose the digits of the other chance.
        var exponent = -Math.Abs(Discrimination * (ability - Difficulty));
        var odds = Math.Exp(exponent);
        var square = Discrimination * Discrimination;
        // A steep item can give measurable information even when the odds round to zero and the denominator to one.
        return double.IsNormal(odds) ? square * odds / ((1 + odds) * (1 + odds)) : GammaFunctions.ScaledExp(exponent, square, 1);
    }
}
