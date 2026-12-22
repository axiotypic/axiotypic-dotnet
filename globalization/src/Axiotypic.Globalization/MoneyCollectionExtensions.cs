// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Globalization;

/// <summary>
/// Extension methods for collections of <see cref="Money"/> values.
/// </summary>
public static class MoneyCollectionExtensions
{
    /// <summary>
    /// Computes the sum of a sequence of <see cref="Money"/> values projected from each element.
    /// </summary>
    /// <typeparam name="TSource">The element type.</typeparam>
    /// <param name="source">The source sequence.</param>
    /// <param name="selector">A function that projects a <see cref="Money"/> value from each element.</param>
    /// <returns>The summed amount, with the currency of the first projected value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="selector"/> is <see langword="null"/>.</exception>
    /// <exception cref="CurrencyMismatchException">Projected values have differing currencies.</exception>
    public static Money Sum<TSource>(this IEnumerable<TSource> source, Func<TSource, Money> selector)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(selector);

        CurrencyCode? currencyCode = default;
        decimal amount = 0;

        foreach (var item in source)
        {
            var val = selector(item);

            if (!currencyCode.HasValue)
            {
                currencyCode = val.CurrencyCode;
            }
            else
            {
                Money.EnsureCurrenciesMatch(currencyCode.Value, val.CurrencyCode);
            }

            amount += val.Amount;
        }

        return new Money(amount, currencyCode ?? CurrencyCode.NoCurrency);
    }
}
