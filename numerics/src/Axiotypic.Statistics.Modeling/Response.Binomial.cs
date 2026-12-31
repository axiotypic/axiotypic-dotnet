// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

public closed partial class Response
{
    /// <summary>Copies binary outcomes as one trial per observation.</summary>
    public static BinomialResponse Bernoulli(ReadOnlySpan<int> outcomes) => Bernoulli<int>(outcomes);

    /// <summary>Copies binary outcomes, retaining missing coordinates.</summary>
    public static BinomialResponse Bernoulli<T>(ReadOnlySpan<T> outcomes) where T : struct, INumberBase<T>
        => new(Counts.Read("successes", outcomes), 1, nameof(outcomes));

    /// <summary>Snapshots a binary series with one trial per row.</summary>
    public static BinomialResponse Bernoulli<T>(IReadOnlySeries<T> outcomes) where T : struct, INumberBase<T>
        => new(Counts.Read("successes", outcomes), 1, nameof(outcomes));

    /// <summary>Copies successes and a trial count per row. A row without trials has a count of zero for both.</summary>
    public static BinomialResponse Binomial(ReadOnlySpan<int> successes, ReadOnlySpan<int> trials)
        => Binomial<int, int>(successes, trials);

    /// <summary>Copies successes with one common positive denominator.</summary>
    public static BinomialResponse Binomial(ReadOnlySpan<int> successes, int trials)
        => Binomial<int>(successes, trials);

    /// <summary>Copies exact integer counts with one denominator per row, which can be zero.</summary>
    public static BinomialResponse Binomial<T, TTrials>(ReadOnlySpan<T> successes, ReadOnlySpan<TTrials> trials)
        where T : struct, INumberBase<T> where TTrials : struct, INumberBase<TTrials>
        => new(Counts.Read("successes", successes), Counts.Read("trials", trials));

    /// <summary>Copies exact integer counts with one common denominator.</summary>
    public static BinomialResponse Binomial<T>(ReadOnlySpan<T> successes, int trials)
        where T : struct, INumberBase<T> => new(Counts.Read("successes", successes), trials);

    /// <summary>Snapshots the two named series and preserves their missing masks independently.</summary>
    public static BinomialResponse Binomial<T, TTrials>(IReadOnlySeries<T> successes, IReadOnlySeries<TTrials> trials)
        where T : struct, INumberBase<T> where TTrials : struct, INumberBase<TTrials>
        => new(Counts.Read("successes", successes), Counts.Read("trials", trials));

    /// <summary>Snapshots one count series with one common denominator.</summary>
    public static BinomialResponse Binomial<T>(IReadOnlySeries<T> successes, int trials)
        where T : struct, INumberBase<T> => new(Counts.Read("successes", successes), trials);
}
