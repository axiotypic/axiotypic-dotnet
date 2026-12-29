// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

internal sealed partial class FrameSeries<T>
{
    internal override JoinKey BindJoinKey(IReadOnlySeries left, IReadOnlySeries right) =>
        new JoinKey<T>((IReadOnlySeries<T>)left, (IReadOnlySeries<T>)right);

    // The series type table supplies NaN and the numeric NA sentinels. NaValue<T>.Na is default.
    internal override void RequireMissing(string name, string parameterName)
    {
        if (!MissingValue<T>.Is(missing))
        {
            throw new ArgumentException(
                $"Column '{MessageText.Describe(name)}' needs a type that can store NA or NaN. Use WithColumn with AllowMissing() first.",
                parameterName);
        }
    }

    internal T Missing => missing;

    internal override ReadOnlySeries CopyWithGaps(IReadOnlySeries source, ReadOnlySpan<int> positions, string parameterName)
    {
        var typed = (IReadOnlySeries<T>)source;
        var values = Values(typed, parameterName);
        var result = new T[positions.Length];
        for (int i = 0; i < positions.Length; i++)
        {
            result[i] = positions[i] < 0 ? missing : values[positions[i]];
        }

        return WithCopiedMetadata(typed, result, source.Name, parameterName);
    }

    internal override void CheckAppend(IReadOnlySeries first, IReadOnlySeries second)
    {
        if (second is not IReadOnlySeries<T> typed || second.ItemType != typeof(T))
        {
            throw new ArgumentException($"Column '{MessageText.Describe(first.Name)}' must have element type {typeof(T)}.", nameof(second));
        }

        CheckMetadata((IReadOnlySeries<T>)first, typed, nameof(second));
    }

    internal override ReadOnlySeries Append(IReadOnlySeries first, IReadOnlySeries second)
    {
        var typed = (IReadOnlySeries<T>)first;
        var left = Values(typed, "frame");
        var right = Values((IReadOnlySeries<T>)second, nameof(second));
        var result = new T[checked(left.Length + right.Length)];
        left.CopyTo(result);
        right.CopyTo(result.AsSpan(left.Length));
        return WithCopiedMetadata(typed, result, first.Name, "frame");
    }

    // Stacking observations leaves one set of labels and allowed values for the whole output column.
    internal static void CheckMetadata(IReadOnlySeries<T> first, IReadOnlySeries<T> second, string parameterName,
        int? keyPair = null)
    {
        string firstParameter = keyPair.HasValue ? "left" : "frame";
        var a = Categories(first, firstParameter);
        var b = Categories(second, parameterName);
        CheckMembership(a, b, second.Name!, firstParameter, parameterName);
        if ((a?.IsOrdered ?? false) != (b?.IsOrdered ?? false)
            || (a?.Count ?? 0) != (b?.Count ?? 0)
            || (a is { IsEmpty: false } && !(a.IsOrdered
                ? a.SequenceEqual(b!, CategorySet.GetComparers(a).Equality)
                : b!.All(a.Contains))))
        {
            throw new ArgumentException($"{Subject()} has different categories or category order.", parameterName);
        }

        if (first.HasValueLabels != second.HasValueLabels || first.HasValueLabels &&
            (first.ValueLabels.Count != second.ValueLabels.Count
            || first.ValueLabels.Any(pair => !second.ValueLabels.TryGetLabel(pair.Value, out var label) || pair.Label != label)))
        {
            throw new ArgumentException($"{Subject()} has different value labels.", parameterName);
        }

        string Subject() => keyPair is int pair
            ? $"Key pair {pair} ('{MessageText.Describe(first.Name)}', '{MessageText.Describe(second.Name)}')"
            : $"Column '{MessageText.Describe(second.Name)}'";
    }

    internal static void CheckMembership(IReadOnlyCategorySet<T>? first, IReadOnlyCategorySet<T>? second,
        string name, string firstParameter, string parameterName)
    {
        if (Membership(FrameKeys.Rules(first, firstParameter)) != Membership(FrameKeys.Rules(second, parameterName)))
        {
            throw new ArgumentException($"Column '{MessageText.Describe(name)}' uses different category comparison rules.", parameterName);
        }
    }

    // Normalize equivalent built-in rules only. A custom comparer may sort and test equality differently.
    internal static CategoryComparers<T> Membership(CategoryComparers<T> rules)
    {
        if (rules.Equality is SeededEqualityComparer<T> || rules.Equality == EqualityComparer<T>.Default)
        {
            return new(EqualityComparer<T>.Default);
        }

        if (typeof(T) == typeof(string))
        {
            if (rules.Sort == Comparer<T>.Default)
            {
                rules = new((IEqualityComparer<T>)StringComparer.CurrentCulture);
            }
            else if (rules.Sort is StringComparer comparer && (StringComparer.IsWellKnownOrdinalComparer(comparer, out _)
                || StringComparer.IsWellKnownCultureAwareComparer(comparer, out _, out _)))
            {
                rules = new((IEqualityComparer<T>)comparer);
            }

            if (Equals(rules.Equality, StringComparer.Ordinal))
            {
                return new(EqualityComparer<T>.Default);
            }
        }

        return rules with { IsExplicit = false };
    }
}
