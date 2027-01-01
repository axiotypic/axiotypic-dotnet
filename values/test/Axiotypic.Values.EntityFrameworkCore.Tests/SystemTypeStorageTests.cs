// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Net;
using System.Text;
using Axiotypic.Values.TestValues;
using Microsoft.EntityFrameworkCore;

namespace Axiotypic.Values.EntityFrameworkCore.Tests;

/// <summary>
/// Stores generated wrappers around types from .NET in text columns, with generated converters.
/// </summary>
public sealed class SystemTypeStorageTests
{
    private static readonly Guid s_order = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");
    private static readonly DateOnly s_date = new(2026, 12, 31);
    private static readonly TimeSpan s_delay = TimeSpan.FromTicks(-1234567);
    private static readonly Rune s_symbol = new(0x1F600);
    private static readonly IPNetwork s_subnet = IPNetwork.Parse("2001:db8::/32");

    [Fact]
    public void Values_keep_everything_in_text_columns()
    {
        // The converters must not use the culture of the thread. This one has another calendar.
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("th-TH");
        try
        {
            SaveAndRead();
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    private static void SaveAndRead()
    {
        var recordedAt = new DateTime(2026, 12, 31, 13, 45, 59, DateTimeKind.Utc).AddTicks(1234567);
        var sentAt = new DateTimeOffset(2026, 12, 31, 13, 45, 59, TimeSpan.FromHours(2)).AddTicks(1234567);
        var opening = new TimeOnly(13, 45, 59).Add(TimeSpan.FromTicks(1234567));

        using var context = new ShipmentContext();
        context.Database.OpenConnection();
        context.Database.EnsureCreated();
        context.Add(new Shipment
        {
            Order = OrderNumber.FromValue(s_order),
            Date = ShipDate.FromValue(s_date),
            Delay = Delay.FromValue(s_delay),
            Symbol = Symbol.FromValue(s_symbol),
            Subnet = Subnet.FromValue(s_subnet),
            RecordedAt = RecordedAt.FromValue(recordedAt),
            SentAt = SentAt.FromValue(sentAt),
            Opening = OpeningTime.FromValue(opening),
        });
        context.SaveChanges();
        context.ChangeTracker.Clear();

        var date = ShipDate.FromValue(s_date);
        var read = context.Set<Shipment>().Single(shipment => shipment.Date == date);

        Assert.Equal(s_order, (Guid)read.Order);
        Assert.Equal(s_date, (DateOnly)read.Date);
        Assert.Equal(s_delay, (TimeSpan)read.Delay);
        Assert.Equal(s_symbol, (Rune)read.Symbol);
        Assert.Equal(s_subnet, (IPNetwork)read.Subnet);
        Assert.Equal(recordedAt.Ticks, ((DateTime)read.RecordedAt).Ticks);
        Assert.Equal(DateTimeKind.Utc, ((DateTime)read.RecordedAt).Kind);
        Assert.True(sentAt.EqualsExact(read.SentAt));
        Assert.Equal(opening, (TimeOnly)read.Opening);

        Assert.Equal("0f8fad5b-d9cb-469f-a165-70867728950e", ReadText($"SELECT \"Order\" AS Value FROM Shipment"));
        Assert.Equal("2026-12-31", ReadText($"SELECT Date AS Value FROM Shipment"));
        Assert.Equal("-00:00:00.1234567", ReadText($"SELECT Delay AS Value FROM Shipment"));
        Assert.Equal("\U0001F600", ReadText($"SELECT Symbol AS Value FROM Shipment"));
        Assert.Equal("2001:db8::/32", ReadText($"SELECT Subnet AS Value FROM Shipment"));

        string ReadText(FormattableString query)
        {
            return context.Database.SqlQuery<string>(query).Single();
        }
    }

    private sealed class Shipment
    {
        public int Id { get; init; }
        public OrderNumber Order { get; init; }
        public ShipDate Date { get; init; }
        public Delay Delay { get; init; }
        public Symbol Symbol { get; init; }
        public Subnet Subnet { get; init; }
        public RecordedAt RecordedAt { get; init; }
        public SentAt SentAt { get; init; }
        public OpeningTime Opening { get; init; }
    }

    private sealed class ShipmentContext : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            optionsBuilder.UseSqlite("Data Source=:memory:");
        }

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            configurationBuilder.Properties<OrderNumber>().HaveConversion<OrderNumberToStringConverter>();
            configurationBuilder.Properties<ShipDate>().HaveConversion<ShipDateToStringConverter>();
            configurationBuilder.Properties<Delay>().HaveConversion<DelayToStringConverter>();
            configurationBuilder.Properties<Symbol>().HaveConversion<SymbolToStringConverter>();
            configurationBuilder.Properties<Subnet>().HaveConversion<SubnetToStringConverter>();
            configurationBuilder.Properties<RecordedAt>().HaveConversion<RecordedAtToStringConverter>();
            configurationBuilder.Properties<SentAt>().HaveConversion<SentAtToStringConverter>();
            configurationBuilder.Properties<OpeningTime>().HaveConversion<OpeningTimeToStringConverter>();
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Shipment>();
        }
    }
}

[EfCoreValueConverter<OrderNumber, string>]
internal sealed partial class OrderNumberToStringConverter;

[EfCoreValueConverter<ShipDate, string>]
internal sealed partial class ShipDateToStringConverter;

[EfCoreValueConverter<Delay, string>]
internal sealed partial class DelayToStringConverter;

[EfCoreValueConverter<Symbol, string>]
internal sealed partial class SymbolToStringConverter;

[EfCoreValueConverter<Subnet, string>]
internal sealed partial class SubnetToStringConverter;

[EfCoreValueConverter<RecordedAt, string>]
internal sealed partial class RecordedAtToStringConverter;

[EfCoreValueConverter<SentAt, string>]
internal sealed partial class SentAtToStringConverter;

[EfCoreValueConverter<OpeningTime, string>]
internal sealed partial class OpeningTimeToStringConverter;
