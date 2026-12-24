// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Notifications.Tests;

public sealed class NotificationCollectionExtensionsTests
{
    private static readonly DiagnosticCode s_code = new("TEST123001");

    // ConditionalNotificationsDebugTests covers AddDebug and AddTrace.
    [Fact]
    public void Add_methods_append_a_notification_of_their_level()
    {
        var notifications = new List<Notification>();

        notifications.AddInformation(s_code, "First");
        notifications.AddWarning(s_code, "Second");
        notifications.AddError(s_code, "Third");
        notifications.AddCritical(s_code, "Fourth");

        Assert.Equal(
            [
                new(s_code, NotificationLevel.Information, "First"),
                new(s_code, NotificationLevel.Warning, "Second"),
                new(s_code, NotificationLevel.Error, "Third"),
                new(s_code, NotificationLevel.Critical, "Fourth"),
            ],
            notifications);
    }

    [Theory]
    [InlineData(NotificationLevel.Trace, false, false, false)]
    [InlineData(NotificationLevel.Debug, false, false, false)]
    [InlineData(NotificationLevel.Information, false, false, false)]
    [InlineData(NotificationLevel.Warning, false, false, true)]
    [InlineData(NotificationLevel.Error, false, true, true)]
    [InlineData(NotificationLevel.Critical, true, true, true)]
    public void Queries_find_a_notification_by_its_level(NotificationLevel level, bool critical, bool error, bool warning)
    {
        // The queries must look past the first one.
        Notification[] notifications = [Notification.Trace(s_code, "First"), new(s_code, level, "Second")];

        Assert.Equal(critical, notifications.AnyCritical());
        Assert.Equal(error, notifications.AnyErrors());
        Assert.Equal(!error, notifications.NoErrors());
        Assert.Equal(warning, notifications.AnyWarnings());
        Assert.Equal(!warning, notifications.NoWarnings());
        Assert.Equal(error ? notifications[1..] : [], notifications.WhereErrorOrAbove());
    }

    [Fact]
    public void Queries_find_nothing_in_an_empty_sequence()
    {
        Notification[] notifications = [];

        Assert.False(notifications.AnyCritical());
        Assert.False(notifications.AnyErrors());
        Assert.True(notifications.NoErrors());
        Assert.False(notifications.AnyWarnings());
        Assert.True(notifications.NoWarnings());
        Assert.False(notifications.HasNotificationWithCode(s_code));
        Assert.Empty(notifications.WhereErrorOrAbove());
    }

    [Fact]
    public void HasNotificationWithCode_looks_at_every_notification()
    {
        Notification[] notifications =
            [Notification.Information("TEST123001", "First"), Notification.Warning("TEST123002", "Second")];

        Assert.True(notifications.HasNotificationWithCode("TEST123001"));
        Assert.True(notifications.HasNotificationWithCode("TEST123002"));
        Assert.False(notifications.HasNotificationWithCode("TEST999999"));
    }

    [Fact]
    public void ToDiagnosticString_puts_each_notification_in_braces()
    {
        Notification[] notifications =
            [Notification.Information("TEST123001", "First"), Notification.Warning("TEST123002", "Second")];

        Assert.Equal("[ ]", notifications[..0].ToDiagnosticString());
        Assert.Equal("[ { Information (TEST123001): First } ]", notifications[..1].ToDiagnosticString());
        Assert.Equal("[ { Information (TEST123001): First }, { Warning (TEST123002): Second } ]",
            notifications.ToDiagnosticString());
    }

    [Fact]
    public void Null_collections_are_refused()
    {
        List<Notification> notifications = null!;

        Assert.Throws<ArgumentNullException>("notifications", () => notifications.AddInformation(s_code, "Message"));
        Assert.Throws<ArgumentNullException>("notifications", () => notifications.AddWarning(s_code, "Message"));
        Assert.Throws<ArgumentNullException>("notifications", () => notifications.AddError(s_code, "Message"));
        Assert.Throws<ArgumentNullException>("notifications", () => notifications.AddCritical(s_code, "Message"));
        Assert.Throws<ArgumentNullException>("notifications", () => notifications.HasNotificationWithCode(s_code));
        Assert.Throws<ArgumentNullException>("notifications", () => notifications.AnyCritical());
        Assert.Throws<ArgumentNullException>("notifications", () => notifications.AnyErrors());
        Assert.Throws<ArgumentNullException>("notifications", () => notifications.AnyWarnings());
        Assert.Throws<ArgumentNullException>("notifications", () => notifications.NoErrors());
        Assert.Throws<ArgumentNullException>("notifications", () => notifications.NoWarnings());
        Assert.Throws<ArgumentNullException>("notifications", () => notifications.ToDiagnosticString());
        Assert.Throws<ArgumentNullException>("notifications", () => notifications.WhereErrorOrAbove());
    }
}
