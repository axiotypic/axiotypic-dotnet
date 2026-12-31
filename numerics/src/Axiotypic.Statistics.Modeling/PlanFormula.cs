// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

/// <summary>A main effect, or the product of two of them, by the names of the inputs.</summary>
internal readonly record struct PlanTerm(string Left, string? Right = null);

/// <summary>A binomial formula as data. The same data always give the same formula.</summary>
internal sealed class PlanFormula(BinomialColumns response, bool hasIntercept, PlanInput[] inputs, PlanTerm[] terms)
{
    private readonly Dictionary<string, PlanInput> _inputs = inputs.ToDictionary(input => input.Name, StringComparer.Ordinal);

    public BinomialColumns Response { get; } = response;

    public bool HasIntercept { get; } = hasIntercept;

    /// <summary>Gets the inputs in the order of their main effects.</summary>
    public IReadOnlyList<PlanInput> Inputs { get; } = inputs;

    /// <summary>Gets the terms after the intercept, in the order of the design.</summary>
    public IReadOnlyList<PlanTerm> Terms { get; } = terms;

    /// <summary>Whether the formula has more coefficients than a limit. A file can describe more than a long can count.</summary>
    public bool IsWiderThan(int limit)
    {
        var count = HasIntercept ? 1L : 0;
        foreach (var (left, right) in Terms)
        {
            count += (long)_inputs[left].ColumnCount * (right is null ? 1 : _inputs[right].ColumnCount);
            if (count > limit)
            {
                return true;
            }
        }

        return count > limit;
    }

    public PlanInput? Find(string name) => _inputs.GetValueOrDefault(name);

    /// <summary>Whether the formula reads a column, as a predictor or as a count.</summary>
    public bool Uses(string column) =>
        column == Response.Successes.Name || column == Response.Trials.Name || _inputs.ContainsKey(column);

    /// <summary>Declares the formula again through the public rules, which check it.</summary>
    /// <exception cref="ArgumentException">The terms do not make a valid formula.</exception>
    public RegressionFormula Declare()
    {
        var effects = _inputs.ToDictionary(item => item.Key, item => item.Value.Declare().Input, StringComparer.Ordinal);
        var declared = Terms.Select(term => new FormulaTerm(effects[term.Left], term.Right is { } right ? effects[right] : null));
        FormulaTerm[] all = HasIntercept ? [new FormulaTerm(null), .. declared] : [.. declared];
        return new BinomialColumn(Response.Successes, Response.Trials).On(new TermSet(all));
    }
}

/// <summary>The two count columns of a binomial formula.</summary>
internal sealed record BinomialColumns(CountColumn Successes, CountColumn Trials)
{
    public BinomialResponse Read(IReadOnlyDataFrame frame)
    {
        // Find both columns before reading either, so that a missing column is reported before a bad count.
        var successes = Successes.Find(frame);
        var trials = Trials.Find(frame);
        return new BinomialResponse(Successes.Read(successes), Trials.Read(trials));
    }
}

/// <summary>A named column of counts. Its element type is known only below this class.</summary>
internal abstract class CountColumn(string name)
{
    /// <summary>Marks a missing count in the result of <see cref="TryRead"/>.</summary>
    public const int Missing = -1;

    /// <summary>Marks a value that is not a count in the result of <see cref="TryRead"/>.</summary>
    public const int Invalid = -2;

    public string Name { get; } = name;

    /// <summary>Gets the element type for a message.</summary>
    public abstract string TypeName { get; }

    /// <summary>Gets the saved form of the element type.</summary>
    /// <exception cref="NotSupportedException">The type has none.</exception>
    public abstract SavedNumberType SavedType { get; }

    public abstract IReadOnlySeries Find(IReadOnlyDataFrame frame);

    /// <summary>Reads the counts of a column from <see cref="Find"/>, and refuses the first bad one.</summary>
    public abstract Counts Read(IReadOnlySeries series);

    /// <summary>Whether a row can give this count without rounding or using a missing value.</summary>
    public abstract bool CanHold(int count);

    /// <summary>Reads every count and marks the bad ones, or returns null for a column of another type.</summary>
    public abstract int[]? TryRead(IReadOnlySeries series);
}

internal sealed class CountColumn<T>(string name, string role) : CountColumn(name) where T : struct, INumberBase<T>
{
    public override string TypeName => typeof(T).Name;

    public override SavedNumberType SavedType => SavedNumberType.Of<T>(Name);

    public override IReadOnlySeries Find(IReadOnlyDataFrame frame) => frame.RequireUniqueSeries<T>(Name);

    public override Counts Read(IReadOnlySeries series) => Counts.Read(role, (IReadOnlySeries<T>)series, role);

    // Saturation and rounding both change the count. Read it back as the study check would.
    public override bool CanHold(int count) => count >= 0 && ReadCount(T.CreateSaturating(count)) == count;

    public override int[]? TryRead(IReadOnlySeries series)
    {
        if (series is not IReadOnlySeries<T> typed)
        {
            return null;
        }

        var values = typed.AsReadOnlySpan();
        var counts = new int[values.Length];
        for (var i = 0; i < counts.Length; i++)
        {
            counts[i] = ReadCount(values[i]);
        }

        return counts;
    }

    private static int ReadCount(T value) => CategorySet.IsMissing(value) ? Missing
        : Counts.TryConvert(value, out var count) ? count : Invalid;
}
