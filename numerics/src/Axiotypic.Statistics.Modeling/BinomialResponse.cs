// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Success and trial counts, with one binomial observation per row.</summary>
/// <remarks>
/// A row with k successes in n trials has observed proportion k / n when n is positive.
/// For success probability p the expected count is n × p. A common trial count must be positive.
/// With separate trial counts a row can have zero trials and zero successes. It then has no
/// observed proportion. Omit such rows before fitting with <c>GeneralizedLinearModel.FitBinomial</c>.
/// </remarks>
public sealed class BinomialResponse : Response
{
    private readonly Counts _successes;
    private readonly int[] _trials;
    private readonly bool[] _missingTrials;

    internal BinomialResponse(Counts successes, int trials, string parameter = "successes")
        : base(Family.Binomial, successes.Values.Length, successes.Name)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trials);
        _successes = successes;
        _trials = new int[Count];
        Array.Fill(_trials, trials);
        _missingTrials = new bool[Count];
        Validate(parameter);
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
        TrialsType = trials.ItemType;
        Validate(nameof(successes));
    }

    /// <summary>Gets the trial input name, or null for a common denominator.</summary>
    public string? TrialsName { get; }
    /// <summary>Gets the element type of the trial input, or null for a common denominator.</summary>
    internal Type? TrialsType { get; }
    /// <summary>Gets success counts. Check MissingSuccesses before using an entry.</summary>
    public ReadOnlySpan<int> Successes => _successes.Values;
    /// <summary>Gets denominators, which can be zero. Check MissingTrials before using an entry.</summary>
    public ReadOnlySpan<int> Trials => _trials;
    /// <summary>Gets the missing-success mask in row order.</summary>
    public ReadOnlySpan<bool> MissingSuccesses => _successes.Missing;
    /// <summary>Gets the missing-denominator mask in row order.</summary>
    public ReadOnlySpan<bool> MissingTrials => _missingTrials;

    private void Validate(string parameter)
    {
        for (var i = 0; i < Count; i++)
        {
            if (!MissingTrials[i] && Successes[i] > Trials[i])
            {
                throw new ArgumentException(
                    $"Require 0 ≤ '{MessageText.Describe(Name)}' ≤ " +
                    $"'{MessageText.Describe(TrialsName ?? "trials")}' at row {i}.",
                    parameter);
            }
        }
    }

    /// <summary>Returns the log of the binomial coefficient, or NaN if either count is missing.</summary>
    /// <remarks>The result is zero for no successes or for as many successes as trials.</remarks>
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

        // Stirling's formula for log(n!) in all three factorials. Their large terms cancel.
        var m = n - k;
        var ratio = (double)k / m;
        var sumRatio = 1 + ratio;
        // Compensate for rounding in 1 + ratio before multiplying by a large m.
        return k * Math.Log((double)n / k) + k * (Math.Log(sumRatio) / (sumRatio - 1))
            + 0.5 * Math.Log(n / (2 * Math.PI * k * m)) + GammaFunctions.StirlingError(n) - GammaFunctions.StirlingError(k)
            - GammaFunctions.StirlingError(m);
    }
}
