// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Axiotypic.Globalization.EntityFrameworkCore.Tests;

public sealed class PersistenceTests
{
    [Fact]
    public void Codes_and_money_round_trip_and_can_be_queried()
    {
        using var context = new PriceContext();
        context.Database.OpenConnection();
        context.Database.EnsureCreated();

        context.Add(new Price { Country = CountryCode.UnitedKingdom, Language = LanguageTag.EnglishUk, Amount = Money.BritishPound(12.345m) });
        context.Add(new Price { Country = CountryCode.Ireland, Language = LanguageTag.EnglishUk, Amount = Money.Euro(9m) });
        context.SaveChanges();
        context.ChangeTracker.Clear();

        var read = context.Set<Price>().Single(price => price.Amount.CurrencyCode == CurrencyCode.BritishPound);

        Assert.Equal(CountryCode.UnitedKingdom, read.Country);
        Assert.Equal(LanguageTag.EnglishUk, read.Language);
        Assert.Equal(Money.BritishPound(12.345m), read.Amount);
        Assert.Equal(["EUR", "GBP"], context.Database.SqlQuery<string>($"SELECT Currency AS Value FROM Price ORDER BY Currency"));
    }

    [Fact]
    public void An_empty_language_tag_cannot_be_saved()
    {
        AssertCannotSave(new Price { Country = CountryCode.Ireland, Language = default, Amount = Money.Euro(9m) });
    }

    [Fact]
    public void Money_that_has_no_currency_code_cannot_be_saved()
    {
        AssertCannotSave(new Price { Country = CountryCode.Ireland, Language = LanguageTag.EnglishUk, Amount = default });
    }

    private static void AssertCannotSave(Price price)
    {
        using var context = new PriceContext();
        context.Database.OpenConnection();
        context.Database.EnsureCreated();

        context.Add(price);

        var exception = Assert.Throws<DbUpdateException>(() => context.SaveChanges());
        _ = Assert.IsType<InvalidOperationException>(exception.InnerException);
        Assert.Empty(context.Set<Price>());
    }

    [Theory]
    [InlineData("EUR")]
    [InlineData("XXX")]
    public void Zero_and_missing_money_round_trip(string currency)
    {
        var zero = Money.Zero(CurrencyCode.ParseInvariant(currency));

        using var context = new PriceContext();
        context.Database.OpenConnection();
        context.Database.EnsureCreated();

        context.Add(new Price { Country = CountryCode.Ireland, Language = LanguageTag.EnglishUk, Amount = zero });
        context.SaveChanges();
        context.ChangeTracker.Clear();

        var read = context.Set<Price>().Single(price => price.Discount == null);

        Assert.Equal(zero, read.Amount);
        Assert.Null(read.Discount);
    }

    [Fact]
    public void Money_that_the_change_tracker_gave_no_currency_is_not_written_as_zero()
    {
        using var context = new PriceContext();
        var price = new Price();

        // This sets the field, not the property, so the constructor of Money cannot refuse it.
        context.Entry(price).ComplexProperty(p => p.Amount).Property(m => m.Amount).CurrentValue = 5m;

        Assert.Equal(5m, price.Amount.Amount);
        Assert.False(price.Amount.IsDefault);
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(price.Amount));
    }

    [Fact]
    public void A_row_that_has_an_amount_but_no_currency_cannot_be_read()
    {
        using var context = new PriceContext();
        context.Database.OpenConnection();
        context.Database.EnsureCreated();

        var euros = Money.Euro(9m);
        context.Add(new Price { Country = CountryCode.Ireland, Language = LanguageTag.EnglishUk, Amount = euros });
        context.SaveChanges();
        context.ChangeTracker.Clear();

        // The row has no discount, so this gives it an amount and leaves its currency null.
        _ = context.Set<Price>().ExecuteUpdate(set => set.SetProperty(price => price.Discount!.Value.Amount, 5m));

        _ = Assert.Throws<ArgumentException>("currencyCode", () => context.Set<Price>().ToList());
    }

    private sealed class Price
    {
        public int Id { get; init; }
        public CountryCode Country { get; init; }
        public LanguageTag Language { get; init; }
        public Money Amount { get; init; }
        public Money? Discount { get; init; }
    }

    private sealed class PriceContext : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            optionsBuilder.UseSqlite("Data Source=:memory:");
        }

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            configurationBuilder.Properties<CountryCode>().HaveConversion<CountryCodeToStringConverter>();
            configurationBuilder.Properties<CurrencyCode>().HaveConversion<CurrencyCodeToStringConverter>();
            configurationBuilder.Properties<LanguageTag>().HaveConversion<LanguageTagToStringConverter>();
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Price>().ComplexProperty(price => price.Amount, money =>
            {
                money.Property(m => m.Amount).HasColumnName("Amount").HasPrecision(19, 4);
                money.Property(m => m.CurrencyCode).HasColumnName("Currency");
            });
            modelBuilder.Entity<Price>().ComplexProperty<Money>(price => price.Discount, money =>
            {
                money.Property(m => m.Amount).HasPrecision(19, 4);
                money.Property(m => m.CurrencyCode);
            });
        }
    }
}
