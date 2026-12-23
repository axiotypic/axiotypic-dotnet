// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
    public void Money_that_has_no_currency_code_cannot_be_saved()
    {
        using var context = new PriceContext();
        context.Database.OpenConnection();
        context.Database.EnsureCreated();

        context.Add(new Price { Country = CountryCode.Ireland, Language = LanguageTag.EnglishUk, Amount = default });

        var exception = Assert.Throws<DbUpdateException>(() => context.SaveChanges());
        _ = Assert.IsType<InvalidOperationException>(exception.InnerException);
    }

    [Fact]
    public void Zero_and_missing_money_round_trip()
    {
        using var context = new PriceContext();
        context.Database.OpenConnection();
        context.Database.EnsureCreated();

        context.Add(new Price { Country = CountryCode.Ireland, Language = LanguageTag.EnglishUk, Amount = Money.Zero(CurrencyCode.Euro) });
        context.SaveChanges();
        context.ChangeTracker.Clear();

        var read = context.Set<Price>().Single(price => price.Discount == null);

        Assert.Equal(Money.Zero(CurrencyCode.Euro), read.Amount);
        Assert.Null(read.Discount);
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
