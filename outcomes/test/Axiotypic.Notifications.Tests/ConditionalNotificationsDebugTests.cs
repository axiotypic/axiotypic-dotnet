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
            [Notification.Debug("TEST123001", "debug"), Notification.Trace("TEST123002", "trace")], notifications);
    }
}
