// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The ordered rows and prediction question shared by observations or supplied likelihoods.</summary>
/// <remarks>
/// These are caller declarations. Matching keys check alignment, but cannot establish study identity.
/// Use the same scale, conditioning rule and horizon for both models, even when their predictors differ.
/// </remarks>
public sealed class ObservationTarget
{
    /// <summary>Copies one unique, nonblank key per observation row.</summary>
    /// <param name="name">The observed response name.</param>
    /// <param name="rowKeys">Keys in observation order, compared ordinally. A multivariate row has one key.</param>
    /// <param name="scale">The response scale, including units, such as successes per batch.</param>
    /// <param name="conditioning">What is known when predicting, such as a participant's previous visits.</param>
    /// <param name="horizon">The forecast horizon including units, or null when inapplicable.</param>
    public ObservationTarget(string name, ReadOnlySpan<string> rowKeys, string scale, string conditioning, string? horizon = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(scale);
        ArgumentException.ThrowIfNullOrWhiteSpace(conditioning);
        if (horizon is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(horizon);
        }

        Name = name;
        RowKeys = ObservationKeys.Copy(rowKeys);
        Scale = scale;
        Conditioning = conditioning;
        Horizon = horizon;
    }

    // A scope qualifies just the response name. Its observations keep the original immutable row snapshot.
    internal ObservationTarget(string name, ObservationTarget target)
    {
        Name = name;
        RowKeys = target.RowKeys;
        Scale = target.Scale;
        Conditioning = target.Conditioning;
        Horizon = target.Horizon;
    }

    /// <summary>Gets the name of the observed response.</summary>
    public string Name { get; }
    /// <summary>Gets the immutable keys in observation order.</summary>
    public IReadOnlyList<string> RowKeys { get; }
    /// <summary>Gets the response scale and units.</summary>
    public string Scale { get; }
    /// <summary>Gets the conditioning rule for predictions.</summary>
    public string Conditioning { get; }
    /// <summary>Gets the forecast horizon, if applicable.</summary>
    public string? Horizon { get; }

    internal static void CheckCount(ObservationTarget target, int rows)
    {
        if (target.RowKeys.Count != rows)
        {
            throw new ArgumentException($"Expected one key for each of the {rows} observation rows.", nameof(target));
        }
    }

    internal string? Mismatch(ObservationTarget other)
    {
        if (Scale != other.Scale)
        {
            return "The response scales differ.";
        }

        if (Conditioning != other.Conditioning)
        {
            return "The prediction conditioning rules differ.";
        }

        return Horizon != other.Horizon ? "The forecast horizons differ." : ObservationKeys.Mismatch(RowKeys, other.RowKeys);
    }
}

// Scoring targets and keyed label columns must use the same identity check before grouping.
internal static class ObservationKeys
{
    internal static IReadOnlyList<string> Copy(ReadOnlySpan<string> rowKeys)
    {
        if (rowKeys.IsEmpty)
        {
            throw new ArgumentException("Supply at least one observation key.", nameof(rowKeys));
        }

        var keys = rowKeys.ToArray();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < keys.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(keys[i]) || !seen.Add(keys[i]))
            {
                throw new ArgumentException($"Missing or duplicate observation key at row {i}.", nameof(rowKeys));
            }
        }

        return Array.AsReadOnly(keys);
    }

    internal static string? Mismatch(IReadOnlyList<string> expected, IReadOnlyList<string> actual)
    {
        if (expected.Count != actual.Count)
        {
            return "The numbers of observation keys differ.";
        }

        for (var i = 0; i < expected.Count; i++)
        {
            if (!string.Equals(expected[i], actual[i], StringComparison.Ordinal))
            {
                return $"The observation keys differ at row {i}.";
            }
        }

        return null;
    }
}
