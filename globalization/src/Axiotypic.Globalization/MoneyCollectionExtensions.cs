// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Globalization;

/// <summary>
/// Extension methods for collections of <see cref="Money"/> values.
/// </summary>
public static class MoneyCollectionExtensions
{
    /// <summary>
    /// Adds the <see cref="Money"/> value that each element gives. All of them must have the same currency.
    /// </summary>
    /// <typeparam name="TSource">The type of the elements.</typeparam>
    /// <param name="source">The elements.</param>
    /// <param name="selector">Gets the value to add from an element.</param>
    /// <returns>The total, or <see cref="Money.Zero"/> if there are no elements.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="selector"/> is <see langword="null"/>.</exception>
    /// <exception cref="CurrencyMismatchException">The values have different currencies.</exception>
    public static Money Sum<TSource>(this IEnumerable<TSource> source, Func<TSource, Money> selector)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(selector);

        CurrencyCode? currencyCode = null;
        var amount = decimal.Zero;

        foreach (var item in source)
        {
            var money = selector(item);

            currencyCode ??= money.CurrencyCode;
            Money.EnsureCurrenciesMatch(currencyCode.Value, money.CurrencyCode);
            amount += money.Amount;
        }

        return new Money(amount, currencyCode ?? CurrencyCode.NoCurrency);
    }
}
