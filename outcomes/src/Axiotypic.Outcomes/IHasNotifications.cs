// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Notifications;

namespace Axiotypic.Outcomes;

/// <summary>Provides the notifications an operation makes available to its caller.</summary>
public interface IHasNotifications
{
    /// <summary>Gets the notifications in the order the operation produced them.</summary>
    IReadOnlyList<Notification> Notifications { get; }
}
