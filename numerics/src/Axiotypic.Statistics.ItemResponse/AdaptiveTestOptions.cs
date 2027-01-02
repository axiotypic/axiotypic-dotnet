// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>When an <see cref="AdaptiveTest"/> stops, where it starts and which items it leaves out.</summary>
/// <remarks>Without a largest number of items and without an error to stop at, a test asks every item.</remarks>
public sealed record AdaptiveTestOptions
{
    /// <summary>
    /// Gets the ability at which to choose the first item. Null uses the mean of <see cref="ItemBank.Prior"/>. The default is
    /// null.
    /// </summary>
    /// <remarks>
    /// Use it if you already know something about the person, such as an age. It changes only the choice of the first item. The
    /// score still starts from the prior.
    /// </remarks>
    public double? StartAbility { get; init; }

    /// <summary>Gets the smallest number of answers before the error can stop the test, at least 1. The default is 1.</summary>
    /// <remarks>A test still ends earlier if it runs out of items.</remarks>
    public int MinimumItems { get; init; } = 1;

    /// <summary>
    /// Gets the largest number of answers, which is at least <see cref="MinimumItems"/>. Null sets no limit. The default is null.
    /// </summary>
    public int? MaximumItems { get; init; }

    /// <summary>
    /// Gets the standard error at which to stop. The test ends when the error of the score is this small or smaller. Null does
    /// not stop at an error. The default is null.
    /// </summary>
    /// <remarks>
    /// The error is the standard deviation of the posterior, so it also depends on <see cref="ItemBank.Prior"/>. It treats the
    /// values of the items as exact.
    /// </remarks>
    public double? StandardError { get; init; }

    /// <summary>
    /// Gets the names of items never to ask, such as those asked at the last visit. Each must be in the bank. The default is
    /// empty.
    /// </summary>
    /// <remarks>A test reads the names when it is created, and does not keep the collection.</remarks>
    public IReadOnlyCollection<string> ExcludedItems { get; init; } = [];

    /// <summary>Checks the options, and gets the items that a test can ask, in the order of the bank.</summary>
    internal static BankItem[] FindCandidates(ItemBank bank, AdaptiveTestOptions options)
    {
        if (options.StartAbility is { } start && !double.IsFinite(start))
        {
            throw new ArgumentOutOfRangeException(nameof(options), start, $"{nameof(StartAbility)} must be finite.");
        }

        if (options.MinimumItems < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.MinimumItems, $"{nameof(MinimumItems)} must be at least 1.");
        }

        if (options.MaximumItems < options.MinimumItems)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.MaximumItems,
                $"{nameof(MaximumItems)} must be at least {nameof(MinimumItems)}, which is {options.MinimumItems}.");
        }

        if (options.StandardError is not (null or (> 0 and < double.PositiveInfinity)))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.StandardError,
                $"{nameof(StandardError)} must be finite and greater than zero.");
        }

        if (options.ExcludedItems is null)
        {
            throw new ArgumentException($"{nameof(ExcludedItems)} must not be null.", nameof(options));
        }

        var excluded = options.ExcludedItems.Select(name => bank.Find(name, nameof(options))).ToHashSet();
        return [.. bank.Items.Where(item => !excluded.Contains(item))];
    }
}
