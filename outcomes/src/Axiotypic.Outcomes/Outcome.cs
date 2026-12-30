// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Notifications;

namespace Axiotypic.Outcomes;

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

    /// <summary>
    /// Gets the notifications in order. Assigning a mutable list copies its contents. A successful case rejects
    /// <see cref="NotificationLevel.Error"/> and <see cref="NotificationLevel.Critical"/>.
    /// </summary>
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
            if (snapshot.IsEmpty)
            {
                field = [];
                return;
            }

            foreach (var notification in snapshot)
            {
                if (notification is null || (IsSuccess && notification.IsErrorOrAbove()))
                {
                    throw new ArgumentException("Notifications must be non-null and a success cannot contain an error.", nameof(value));
                }
            }

            // Keep an immutable array in its existing box after validating it for this case.
            field = value is ImmutableArray<Notification> ? value : snapshot;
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
                && (ReferenceEquals(Notifications, other.Notifications)
                    || Notifications.SequenceEqual(other.Notifications)));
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
