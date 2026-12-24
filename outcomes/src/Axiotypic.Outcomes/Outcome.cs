// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Notifications;

namespace Axiotypic.Outcomes;

/// <summary>Provides the notifications an operation makes available to its caller.</summary>
public interface IHasNotifications
{
    /// <summary>Gets the notifications in the order the operation produced them.</summary>
    IReadOnlyList<Notification> Notifications { get; }
}

/// <summary>Opts a partial C# union into generation of its common outcome view.</summary>
public interface IOutcomeUnion
{
    /// <summary>Gets the selected case.</summary>
    /// <exception cref="InvalidOperationException">The union is empty, as a <see langword="default"/> one is.</exception>
    Outcome AsOutcome { get; }
}

/// <summary>The identity and immutable notification snapshot of one operation outcome.</summary>
public abstract record Outcome : IHasNotifications
{
    /// <summary>
    /// Gets the identifier of this result. A new outcome gets a new one, and a copy made with <c>with</c> keeps it. If
    /// you turn one outcome into another case for the same result, set it to the identifier of the first.
    /// </summary>
    public Guid ResultId { get; init; } = Guid.NewGuid();

    /// <summary>Indicates whether the operation succeeded.</summary>
    public abstract bool IsSuccess { get; }

    /// <summary>Gets an ordered snapshot. A successful case can hold warnings but not errors.</summary>
    /// <exception cref="ArgumentNullException">The list is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The list is a default array or holds <see langword="null"/>, or a
    /// successful case is given an error.</exception>
    public IReadOnlyList<Notification> Notifications
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value is ImmutableArray<Notification> { IsDefault: true })
            {
                throw new ArgumentException("Notifications must not be a default array.", nameof(value));
            }

            var snapshot = value.ToImmutableArray();
            foreach (var notification in snapshot)
            {
                if (notification is null || (IsSuccess && notification.IsErrorOrAbove()))
                {
                    throw new ArgumentException("Notifications must be non-null and a success cannot contain an error.", nameof(value));
                }
            }

            // Converting an immutable array to the interface allocates, and an empty list of the interface does not.
            field = snapshot.IsEmpty ? (IReadOnlyList<Notification>)[] : snapshot;
        }
    } = [];

    /// <summary>
    /// Determines whether two outcomes are the same case, with the same identifier and equal notifications in the
    /// same order. Derived records also compare their own values.
    /// </summary>
    public virtual bool Equals(Outcome? other)
    {
        return ReferenceEquals(this, other)
            || (other is not null
                && EqualityContract == other.EqualityContract
                && ResultId == other.ResultId
                && Notifications.SequenceEqual(other.Notifications));
    }

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(EqualityContract, ResultId);

    /// <summary>Returns the case name without including its payload or notifications.</summary>
    public sealed override string ToString()
    {
        // A generic type's name ends with its arity, such as Found`1.
        var name = GetType().Name;
        var arity = name.IndexOf('`', StringComparison.Ordinal);
        return arity < 0 ? name : name[..arity];
    }
}

/// <summary>Base for successful cases, including completions with warnings.</summary>
public abstract record SuccessfulOutcome : Outcome
{
    /// <inheritdoc />
    public sealed override bool IsSuccess => true;
}

/// <summary>Base for expected failures.</summary>
public abstract record UnsuccessfulOutcome : Outcome
{
    /// <inheritdoc />
    public sealed override bool IsSuccess => false;
}
