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

    [Fact]
    public void An_uninitialized_value_is_not_saved()
    {
        using var context = new RecordContext();
        context.Database.OpenConnection();
        context.Database.EnsureCreated();

        context.Add(new Record { Email = new EmailAddress("ada@example.org") });
        AssertRefused(Assert.Throws<DbUpdateException>(() => context.SaveChanges()).InnerException);
        context.ChangeTracker.Clear();

        context.Add(new Record { Tag = new Tag("writing-card"), OptionalTag = Tag.Empty });
        AssertRefused(Assert.Throws<DbUpdateException>(() => context.SaveChanges()).InnerException);

        Assert.Equal(0, context.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM Record").Single());
    }

    // The steps in the README for rows that an earlier version saved.
    [Fact]
    public void Empty_text_from_an_earlier_version_can_be_found_and_replaced_with_SQL()
    {
        using var context = new RecordContext();
        context.Database.OpenConnection();
        context.Database.EnsureCreated();
        context.Database.ExecuteSql(
            $"INSERT INTO Record (Tag, OptionalTag, Email, Age) VALUES ('writing-card', '', '', 0), ('b-tag', 'c-tag', '', 0)");

        Assert.Throws<FormatException>(() => context.Set<Record>().ToList());
        AssertRefused(Assert.Throws<InvalidOperationException>(() => context.Set<Record>().Count(record => record.OptionalTag == Tag.Empty)));
        Assert.Equal(1, context.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM Record WHERE OptionalTag = ''").Single());

        Assert.Equal(1, context.Database.ExecuteSql($"UPDATE Record SET OptionalTag = NULL WHERE OptionalTag = ''"));

        var records = context.Set<Record>().OrderBy(record => record.Id).ToList();
        Assert.Equal([null, new Tag("c-tag")], records.Select(static record => record.OptionalTag));
        Assert.All(records, static record => Assert.True(record.Email.IsEmpty));
    }

    private static void AssertRefused(Exception? exception)
    {
        Assert.Contains("Cannot store this Tag,", Assert.IsType<InvalidOperationException>(exception).Message, StringComparison.Ordinal);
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
