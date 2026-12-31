// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

/// <summary>A grouping column bound from a training frame.</summary>
/// <remarks>
/// Rows with the same key share the same group deviations. To give schools separate intercepts,
/// for example, use the school identifier as the grouping column in <see cref="Formula.Varying"/>.
/// </remarks>
public sealed class Grouping
{
    private readonly Type _type;
    private readonly IReadOnlySeries? _series;
    private readonly Array? _levels;
    private readonly Func<IReadOnlyDataFrame?, GroupIndex> _bind;

    private Grouping(string name, Type type, IReadOnlySeries? series, Array? levels,
        Func<IReadOnlyDataFrame?, GroupIndex> bind) =>
        (Name, _type, _series, _levels, _bind) = (name, type, series, levels, bind);

    internal string Name { get; }

    internal static Grouping Create<T>(string name, IReadOnlySeries<T>? series, T[]? levels)
        where T : notnull, IEquatable<T>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var keys = levels?.ToArray();
        return new Grouping(name, typeof(T), series, keys,
            frame => GroupIndex.Create(name, series ?? frame!.RequireUniqueSeries<T>(name), keys));
    }

    internal GroupIndex Bind(IReadOnlyDataFrame? frame) => _bind(frame);

    internal bool Uses(Type type, IReadOnlySeries? series) => _type == type && ReferenceEquals(_series, series);

    internal bool Matches(Grouping other) =>
        Uses(other._type, other._series) && SameLevels(_levels, other._levels);

    /// <summary>Whether two declarations have equal levels in the same order, or both have none of their own.</summary>
    internal static bool SameLevels(Array? first, Array? second) =>
        ReferenceEquals(first, second) || (first is not null && second is not null &&
            first.Cast<object>().SequenceEqual(second.Cast<object>()));
}
