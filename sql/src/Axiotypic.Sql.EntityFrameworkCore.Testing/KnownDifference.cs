// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.EntityFrameworkCore.Testing;

/// <summary>A difference between a model and its SQL project that is accepted for now.</summary>
/// <remarks>
/// Remove the entry when the difference is fixed. A stale entry fails the comparison.
/// </remarks>
public sealed record KnownDifference
{
    /// <summary>Records a difference.</summary>
    /// <param name="rule">The rule it falls under.</param>
    /// <param name="objectName">
    /// The object that differs, as the comparison names it: <c>schema.table</c>, <c>schema.table.column</c>, or
    /// <c>schema.table(column, ...) -> schema.table(column, ...)</c> for a foreign key.
    /// Use the exact <see cref="ModelDifference.ObjectName"/>, including any brackets.
    /// An older name without referenced columns is accepted only if it identifies one relationship for this rule.
    /// </param>
    /// <param name="reason">Why it is accepted.</param>
    /// <param name="tracking">Where the fix is tracked, such as an issue's number or URL.</param>
    /// <exception cref="ArgumentOutOfRangeException">The rule is undefined.</exception>
    /// <exception cref="ArgumentException">The object or the reason is empty.</exception>
    public KnownDifference(ModelDifferenceRule rule, string objectName, string reason, string? tracking = null)
    {
        if (!Enum.IsDefined(rule))
        {
            throw new ArgumentOutOfRangeException(nameof(rule), rule, "Unknown model difference rule.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(objectName);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        Rule = rule;
        ObjectName = objectName;
        Reason = reason;
        Tracking = tracking;
    }

    /// <summary>The rule it falls under.</summary>
    public ModelDifferenceRule Rule { get; }

    /// <summary>The object that differs.</summary>
    public string ObjectName { get; }

    /// <summary>Why it is accepted.</summary>
    public string Reason { get; }

    /// <summary>Where the fix is tracked.</summary>
    public string? Tracking { get; }

    /// <inheritdoc/>
    public override string ToString() => $"{Rule} {ObjectName} ({(Tracking is null ? "" : $"{Tracking}: ")}{Reason})";
}
