// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Binary refits of explicitly selected and pooled classes.</summary>
public static class BinaryComparison
{
    /// <summary>Fits the first pool against the second. Classes outside both pools are discarded.</summary>
    /// <remarks>Indices are zero-based. Rows with no remaining trials are left out before fitting.
    /// With an intercept, observing just one pool gives a separation failure. Without an intercept,
    /// the outcome depends on the design.</remarks>
    /// <exception cref="ArgumentException">The index lists are empty, overlap, repeat a class or contain an invalid position.</exception>
    public static FitResult<BinomialFit> Pool(CategoricalResponseSpec spec, ReadOnlySpan<int> successes,
        ReadOnlySpan<int> failures, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        cancellationToken.ThrowIfCancellationRequested();
        var response = spec.Response;
        var included = new bool[response.CategoryCount];
        CheckGroup(successes, included, nameof(successes));
        CheckGroup(failures, included, nameof(failures));
        if (spec.Design.Missing.Count != 0)
            return new MissingData(spec.Design.Missing);
        var events = new int[response.Count];
        var trials = new int[response.Count];
        var active = new List<int>();
        for (var i = 0; i < trials.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = response.Counts.Slice(i * response.CategoryCount, response.CategoryCount);
            foreach (var c in successes)
                events[i] += row[c];
            trials[i] = events[i];
            foreach (var c in failures)
                trials[i] += row[c];
            if (trials[i] != 0)
                active.Add(i);
        }
        if (active.Count == 0)
            return new RankDeficient();
        if (CategoryDesign.FirstSlope(spec.Design) != 0 && (events.All(x => x == 0) || events.AsSpan().SequenceEqual(trials)))
            return new Separated(0);

        var y = Response.Binomial(Series.Create(events, name: AvailableName("successes")),
            Series.Create(trials, name: AvailableName("trials")));
        var binary = new RegressionSpec(spec.Design, y, Link.Logit);
        if (active.Count != trials.Length)
            binary = binary.SelectRows([.. active]);
        return GeneralizedLinearModel.FitBinomial(binary, cancellationToken);

        string AvailableName(string name)
        {
            while (spec.Design.Schema.Inputs.Any(input => input.Name == name))
                name += "_";
            return name;
        }
    }

    internal static void CheckGroup(ReadOnlySpan<int> group, bool[] seen, string parameter)
    {
        if (group.IsEmpty)
            throw new ArgumentException("Supply at least one class.", parameter);
        foreach (var c in group)
        {
            if (c < 0 || c >= seen.Length || seen[c])
                throw new ArgumentException("Supply distinct class positions.", parameter);
            seen[c] = true;
        }
    }

    internal static FitResult<BinomialFit>[] Partitions(CategoricalResponseSpec spec, bool cumulative, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var classes = Enumerable.Range(0, spec.Classes.LevelCount).ToArray();
        var results = new FitResult<BinomialFit>[classes.Length - (cumulative ? 1 : 0)];
        for (var i = 0; i < results.Length; i++)
            results[i] = cumulative
                ? Pool(spec, classes.AsSpan(0, i + 1), classes.AsSpan(i + 1), token)
                : Pool(spec, [i], [.. classes.Where(c => c != i)], token);
        return results;
    }
}
