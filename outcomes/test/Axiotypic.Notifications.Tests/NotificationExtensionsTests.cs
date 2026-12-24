// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Notifications.Tests;

public sealed class NotificationExtensionsTests
{
    [Theory]
    [InlineData(NotificationLevel.Trace, false, false, false)]
    [InlineData(NotificationLevel.Debug, false, false, false)]
    [InlineData(NotificationLevel.Information, false, false, false)]
    [InlineData(NotificationLevel.Warning, false, false, true)]
    [InlineData(NotificationLevel.Error, false, true, true)]
    [InlineData(NotificationLevel.Critical, true, true, true)]
    public void Predicates_compare_the_level(NotificationLevel level, bool critical, bool error, bool warning)
    {
        var notification = new Notification("CODE123456", level, "Message");

        Assert.Equal(critical, notification.IsCritical());
        Assert.Equal(error, notification.IsErrorOrAbove());
        Assert.Equal(warning, notification.IsWarningOrAbove());
    }

    [Fact]
    public void Predicates_refuse_null()
    {
        Notification notification = null!;

        _ = Assert.Throws<ArgumentNullException>("notification", () => notification.IsCritical());
        _ = Assert.Throws<ArgumentNullException>("notification", () => notification.IsErrorOrAbove());
        _ = Assert.Throws<ArgumentNullException>("notification", () => notification.IsWarningOrAbove());
    }
}
