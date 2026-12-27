// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic;

// TZ and the local time zone cache apply to every test in the process.
[Collection(nameof(DateTime64TimeZoneTests))]
[CollectionDefinition(nameof(DateTime64TimeZoneTests), DisableParallelization = true)]
public class DateTime64TimeZoneTests
{
    [Theory]
    [InlineData("Etc/GMT+5", 1969, 12, 31, 19)]
    [InlineData("Etc/GMT-5", 1970, 1, 1, 5)]
    public void UnixEpoch_LocalDateDependsOnTheTimeZone(string zone, int year, int month, int day, int hour)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows does not use TZ to set the local time zone.");
        var original = Environment.GetEnvironmentVariable("TZ");
        try
        {
            Environment.SetEnvironmentVariable("TZ", zone);
            TimeZoneInfo.ClearCachedData();

            var epoch = DateTime64.UnixEpoch;
            Assert.Equal(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Unspecified), epoch.UtcDate);
            Assert.Equal(new DateTime(year, month, day, hour, 0, 0, DateTimeKind.Local), epoch.LocalDateTime);
        }
        finally
        {
            Environment.SetEnvironmentVariable("TZ", original);
            TimeZoneInfo.ClearCachedData();
        }
    }
}
