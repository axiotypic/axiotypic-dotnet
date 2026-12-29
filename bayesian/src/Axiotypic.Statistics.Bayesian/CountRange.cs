// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One observed count, either known exactly or reported between two inclusive limits.</summary>
/// <remarks>
/// <para>
/// A report of two to four events contributes the probability of two, three or four
/// events, added together before taking the logarithm. The underlying count is still
/// an integer. Simulations give that count, so use <see cref="Contains"/> to check
/// whether it would fall in the reported range.
/// </para>
/// Equal limits mean an exact count. The default value means an exact zero.</remarks>
/// <example>
/// The first observation is exactly zero. The second observation is between two and
/// four, inclusive. The two reports supply two likelihood terms.
/// <code language="csharp">
/// using System;
/// using Axiotypic.Statistics.Bayesian;
///
/// var model = new Model();
/// var rate = model.Parameter("rate", new Gamma(2, 1));
/// CountRange[] reports = [new CountRange(0), new CountRange(2, 4)];
/// model.Observe("events", new Poisson(rate), reports);
/// bool possible = reports[1].Contains(3); // true
/// </code>
/// <code language="fsharp">
/// open System
/// open Axiotypic.Statistics.Bayesian
///
/// let model = Model()
/// let rate = model.Parameter("rate", Gamma(2., 1.))
/// let reports = [| CountRange(0); CountRange(2, 4) |]
/// model.Observe("events", Poisson(rate), ReadOnlySpan reports)
/// let possible = reports[1].Contains(3.)  // true
/// </code>
/// </example>
public readonly record struct CountRange
{
    /// <summary>Records a known count.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The count is negative.</exception>
    public CountRange(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        Lower = Upper = count;
    }

    /// <summary>Records a count from <paramref name="lower"/> through <paramref name="upper"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The lower limit is negative or the upper limit is smaller.</exception>
    public CountRange(int lower, int upper)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lower);
        ArgumentOutOfRangeException.ThrowIfLessThan(upper, lower);
        Lower = lower;
        Upper = upper;
    }

    /// <summary>Gets the smallest possible count.</summary>
    public int Lower { get; }

    /// <summary>Gets the largest possible count.</summary>
    public int Upper { get; }

    /// <summary>Returns whether a value, such as a simulated count, is an integer in the range.</summary>
    public bool Contains(double count) => count >= Lower && count <= Upper && double.IsInteger(count);
}
