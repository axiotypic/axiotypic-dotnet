// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// The symbol decides at the call, so these run in every configuration.
#define DEBUG

namespace Axiotypic.Notifications.Tests;

public sealed class ConditionalNotificationsDebugTests
{
    [Fact]
    public void Callers_that_define_DEBUG_add_debug_and_trace_notifications()
    {
        var notifications = new List<Notification>();

        notifications.AddDebug("TEST123001", "debug");
        notifications.AddTrace("TEST123002", "trace");

        Assert.Equal(
            [
                new("TEST123001", NotificationLevel.Debug, "debug"),
                new("TEST123002", NotificationLevel.Trace, "trace"),
            ],
            notifications);
    }

    [Fact]
    public void Null_collections_are_refused()
    {
        List<Notification> notifications = null!;

        Assert.Throws<ArgumentNullException>("notifications", () => notifications.AddDebug("TEST123001", "debug"));
        Assert.Throws<ArgumentNullException>("notifications", () => notifications.AddTrace("TEST123002", "trace"));
    }
}
