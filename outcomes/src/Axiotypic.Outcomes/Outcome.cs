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
    /// <summary>Gets the identifier of this result. Set it to keep the identifier of the result an outcome was made from.</summary>
    public Guid ResultId { get; init; } = Guid.NewGuid();

    /// <summary>Indicates whether the operation succeeded.</summary>
    public abstract bool IsSuccess { get; }

    /// <summary>Gets an ordered snapshot. Successful cases can carry warnings and information.</summary>
    public IReadOnlyList<Notification> Notifications
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            var snapshot = value.ToImmutableArray();
            foreach (var notification in snapshot)
            {
                if (notification is null || (IsSuccess && notification.IsErrorOrAbove()))
                {
                    throw new ArgumentException("Notifications must be non-null and a success cannot contain an error.", nameof(value));
                }
            }

            field = snapshot;
        }
    } = ImmutableArray<Notification>.Empty;

    /// <summary>Returns the case name without including its payload or notifications.</summary>
    public sealed override string ToString() => GetType().Name;
}

/// <summary>Base for successful cases, including completions with warnings.</summary>
public abstract record SuccessfulOutcome : Outcome
{
    /// <inheritdoc />
    public sealed override bool IsSuccess => true;
}

/// <summary>Base for expected failures, including denials that disclose no diagnostics.</summary>
public abstract record UnsuccessfulOutcome : Outcome
{
    /// <inheritdoc />
    public sealed override bool IsSuccess => false;
}
