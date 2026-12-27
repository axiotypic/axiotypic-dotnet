// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Modeling;

/// <summary>Resolves typed model inputs without choosing an arbitrary duplicate name.</summary>
public static class FrameExtensions
{
    /// <summary>Finds one ordinal name match before checking its type.</summary>
    public static IReadOnlySeries<T> RequireUniqueSeries<T>(this IReadOnlyDataFrame frame, string name)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        IReadOnlySeries? match = null;
        for (var i = 0; i < frame.Count; i++)
        {
            var series = frame[i];
            if (string.Equals(series.Name, name, StringComparison.Ordinal))
            {
                match = match is null ? series : throw Ambiguous(name, nameof(frame));
            }
        }

        return (match ?? throw Missing(name, nameof(frame))).RequireType<T>(name, nameof(frame));
    }

    internal static IReadOnlySeries<T> RequireType<T>(this IReadOnlySeries series, string name, string parameter)
        where T : IEquatable<T> =>
        series as IReadOnlySeries<T> ?? throw new ArgumentException($"Input '{name}' requires {typeof(T).Name} values.", parameter);

    internal static ArgumentException Ambiguous(string name, string parameter) => new($"Ambiguous input '{name}'.", parameter);

    internal static ArgumentException Missing(string name, string parameter) => new($"Missing input '{name}'.", parameter);
}
