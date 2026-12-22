// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.EntityFrameworkCore;

namespace Axiotypic.Values.EntityFrameworkCore.Tests;

public sealed class PersistenceTests
{
    [Fact]
    public void Values_mapped_by_convention_round_trip_and_can_be_queried()
    {
        using var context = new RecordContext();
        context.Database.OpenConnection();
        context.Database.EnsureCreated();

        var tag = new Tag("writing-card");
        context.Add(new Record { Tag = tag, Email = new EmailAddress("ada@example.org"), Age = new AgeInMonths(42) });
        context.SaveChanges();
        context.ChangeTracker.Clear();

        var read = context.Set<Record>().Single(record => record.Tag == tag);

        Assert.Equal(new EmailAddress("ada@example.org"), read.Email);
        Assert.Equal(new AgeInMonths(42), read.Age);
        Assert.Null(read.OptionalTag);
        Assert.Equal("writing-card", context.Database.SqlQuery<string>($"SELECT Tag AS Value FROM Record").Single());
        Assert.Equal(42, context.Database.SqlQuery<int>($"SELECT Age AS Value FROM Record").Single());
    }

    private sealed class Record
    {
        public int Id { get; init; }
        public Tag Tag { get; init; }
        public Tag? OptionalTag { get; init; }
        public EmailAddress Email { get; init; }
        public AgeInMonths Age { get; init; }
    }

    private sealed class RecordContext : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            optionsBuilder.UseSqlite("Data Source=:memory:");
        }

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            configurationBuilder.Properties<Tag>().HaveConversion<TagToStringConverter>();
            configurationBuilder.Properties<EmailAddress>().HaveConversion<EmailAddressToStringConverter>();
            configurationBuilder.Properties<AgeInMonths>().HaveConversion<AgeInMonthsToInt16Converter>();
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Record>();
        }
    }
}
