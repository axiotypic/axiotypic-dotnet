// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>The values of an item from a fit, and their errors.</summary>
/// <remarks>
/// The log odds of a yes are <c>Discrimination * (ability - Difficulty)</c>, for a population with a mean ability of 0 and
/// a standard deviation of 1.
/// </remarks>
public sealed class FittedItem
{
    internal FittedItem(string name, double discrimination, double difficulty, double discriminationError,
        double difficultyError, int answerCount, int yesCount)
    {
        Name = name;
        Discrimination = discrimination;
        Difficulty = difficulty;
        DiscriminationError = discriminationError;
        DifficultyError = difficultyError;
        AnswerCount = answerCount;
        YesCount = yesCount;
    }

    /// <summary>Gets the name of the item.</summary>
    public string Name { get; }

    /// <summary>Gets the discrimination. In a Rasch fit it is the same for every item.</summary>
    public double Discrimination { get; }

    /// <summary>Gets the difficulty, which is the ability that gives an even chance of a yes.</summary>
    public double Difficulty { get; }

    /// <summary>
    /// Gets the standard error of <see cref="Discrimination"/>. It is NaN if <see cref="ItemFit.HasErrors"/> is
    /// <see langword="false"/>.
    /// </summary>
    public double DiscriminationError { get; }

    /// <summary>
    /// Gets the standard error of <see cref="Difficulty"/>. It is NaN if <see cref="ItemFit.HasErrors"/> is
    /// <see langword="false"/>.
    /// </summary>
    public double DifficultyError { get; }

    /// <summary>Gets the number of people who answered the item.</summary>
    public int AnswerCount { get; }

    /// <summary>Gets the number of people who said yes.</summary>
    public int YesCount { get; }

    /// <summary>Gets an interval for the discrimination.</summary>
    /// <param name="level">How often such intervals should hold the true value, above 0 and below 1.</param>
    /// <returns>The interval. Both ends are NaN if <see cref="ItemFit.HasErrors"/> is <see langword="false"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public (double Lower, double Upper) GetDiscriminationInterval(double level = 0.95) =>
        GetInterval(Discrimination, DiscriminationError, level);

    /// <summary>Gets an interval for the difficulty.</summary>
    /// <inheritdoc cref="GetDiscriminationInterval" path="/param|/returns|/exception"/>
    public (double Lower, double Upper) GetDifficultyInterval(double level = 0.95) =>
        GetInterval(Difficulty, DifficultyError, level);

    /// <summary>Writes the name, the values and any errors to two decimals in the invariant culture.</summary>
    public override string ToString() => double.IsNaN(DiscriminationError)
        ? FormattableString.Invariant($"{Name}: discrimination {Discrimination:F2}, difficulty {Difficulty:F2}")
        : FormattableString.Invariant(
            $"{Name}: discrimination {Discrimination:F2} with an error of {DiscriminationError:F2}, ") +
            FormattableString.Invariant($"difficulty {Difficulty:F2} with an error of {DifficultyError:F2}");

    private static (double Lower, double Upper) GetInterval(double value, double error, double level)
    {
        if (!(level is > 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "The level must be above 0 and below 1.");
        }

        var distance = NormalDistribution.Standard.UpperQuantile((1 - level) / 2) * error;
        return (value - distance, value + distance);
    }
}
