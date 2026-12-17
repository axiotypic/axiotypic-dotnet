// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// The symbol decides at the call, so these run in every configuration.
#undef DEBUG

namespace Axiotypic.Notifications.Tests;

public sealed class ConditionalNotificationsReleaseTests
{
    [Fact]
    public void Other_callers_add_nothing_and_do_not_evaluate_the_arguments()
    {
        var notifications = new List<Notification>();
        var evaluated = false;

        notifications.AddDebug("TEST123001", Message());
        notifications.AddTrace("TEST123002", Message());

        Assert.Empty(notifications);
        Assert.False(evaluated);

        string Message()
        {
            evaluated = true;
            return "message";
        }
    }
}
