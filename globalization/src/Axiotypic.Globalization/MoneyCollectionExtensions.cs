// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Globalization;

/// <summary>
/// Extension methods for collections of <see cref="Money"/> values.
/// </summary>
public static class MoneyCollectionExtensions
{
    /// <summary>
    /// Adds the <see cref="Money"/> value that each element gives. All of them must be in one currency.
    /// </summary>
    /// <typeparam name="TSource">The type of the elements.</typeparam>
    /// <param name="source">The elements.</param>
    /// <param name="selector">Gets the value to add from an element.</param>
    /// <param name="currencyCode">
    /// The currency of the values and of the total. If it was never set, the sum of no values is the default value.
    /// </param>
    /// <returns>The total, which is zero in the currency if there are no elements.</returns>
    /// <remarks>If <paramref name="selector"/> throws, the sum stops and the exception propagates.</remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="source"/> or <paramref name="selector"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="CurrencyMismatchException">A value has another currency.</exception>
    /// <exception cref="OverflowException">A running total exceeds the range of a <see cref="decimal"/>.</exception>
    public static Money Sum<TSource>(
        this IEnumerable<TSource> source,
        Func<TSource, Money> selector,
        CurrencyCode currencyCode)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(selector);

        var amount = decimal.Zero;

        foreach (var item in source)
        {
            var money = selector(item);

            Money.EnsureCurrenciesMatch(currencyCode, money.CurrencyCode);
            amount += money.Amount;
        }

        return new Money(amount, currencyCode);
    }
}
