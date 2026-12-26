// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Modeling;

public closed partial class Response
{
    /// <summary>Copies binary outcomes as one trial per observation.</summary>
    public static BinomialResponse Bernoulli(ReadOnlySpan<int> outcomes) => Bernoulli<int>(outcomes);

    /// <summary>Copies binary outcomes, retaining missing coordinates.</summary>
    public static BinomialResponse Bernoulli<T>(ReadOnlySpan<T> outcomes) where T : struct, INumberBase<T>
        => new(Counts.Read("successes", outcomes), 1);

    /// <summary>Snapshots a binary series with one trial per row.</summary>
    public static BinomialResponse Bernoulli<T>(IReadOnlySeries<T> outcomes) where T : struct, INumberBase<T>
        => new(Counts.Read("successes", outcomes), 1);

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

/// <summary>Owned counts. One row is one observation regardless of its denominator.</summary>
public sealed class BinomialResponse : Response
{
    private readonly Counts _successes;
    private readonly int[] _trials;
    private readonly bool[] _missingTrials;

    internal BinomialResponse(Counts successes, int trials) : base(Family.Binomial, successes.Values.Length, successes.Name)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trials);
        _successes = successes;
        _trials = new int[Count];
        Array.Fill(_trials, trials);
        _missingTrials = new bool[Count];
        Validate();
    }

    internal BinomialResponse(Counts successes, Counts trials) : base(Family.Binomial, successes.Values.Length, successes.Name)
    {
        if (trials.Name == Name || trials.Values.Length != Count)
        {
            throw new ArgumentException("Supply distinct success and trial inputs of equal length.", nameof(trials));
        }

        _successes = successes;
        _trials = trials.Values;
        _missingTrials = trials.Missing;
        TrialsName = trials.Name;
        Validate();
    }

    /// <summary>Gets the trial input name, or null for a common denominator.</summary>
    public string? TrialsName { get; }
    /// <summary>Gets success counts. Check MissingSuccesses before using an entry.</summary>
    public ReadOnlySpan<int> Successes => _successes.Values;
    /// <summary>Gets denominators, which can be zero. Check MissingTrials before using an entry.</summary>
    public ReadOnlySpan<int> Trials => _trials;
    /// <summary>Gets the missing-success mask in row order.</summary>
    public ReadOnlySpan<bool> MissingSuccesses => _successes.Missing;
    /// <summary>Gets the missing-denominator mask in row order.</summary>
    public ReadOnlySpan<bool> MissingTrials => _missingTrials;

    private void Validate()
    {
        for (var i = 0; i < Count; i++)
        {
            if (!MissingTrials[i] && Successes[i] > Trials[i])
            {
                throw new ArgumentException($"Require 0 ≤ '{Name}' ≤ '{TrialsName ?? "trials"}' at row {i}.");
            }
        }
    }

    /// <summary>Log of the binomial coefficient, including zero for either boundary.</summary>
    public double LogCombinations(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Count);
        if (MissingSuccesses[row] || MissingTrials[row])
        {
            return double.NaN;
        }

        var n = Trials[row];
        var k = Math.Min(Successes[row], n - Successes[row]);
        if (k < 32)
        {
            var sum = 0.0;
            for (var j = 1; j <= k; j++)
            {
                sum += Math.Log((double)(n - k + j) / j);
            }

            return sum;
        }

        // Stirling's series for log(n!) with all three arguments at least 32.
        var m = n - k;
        var ratio = (double)k / m;
        var sumRatio = 1 + ratio;
        // Compensate for rounding in 1 + ratio before multiplying by a large m.
        return k * Math.Log((double)n / k) + k * (Math.Log(sumRatio) / (sumRatio - 1))
            + 0.5 * Math.Log(n / (2 * Math.PI * k * m)) + Correction(n) - Correction(k) - Correction(m);

        static double Correction(double x)
        {
            var q = 1 / (x * x);
            return (1.0 / 12 - q * (1.0 / 360 - q * (1.0 / 1260 - q / 1680))) / x;
        }
    }
}
