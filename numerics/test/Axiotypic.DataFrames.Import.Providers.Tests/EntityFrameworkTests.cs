// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.EntityFrameworkCore;

namespace Axiotypic.DataFrames.Import.Providers;

/// <summary>Entity Framework converts each column to the type of a property, so a mapping reads the entities.</summary>
public sealed class EntityFrameworkTests
{
    [Fact]
    public async Task AQueryOfEntitiesGivesTheVisits()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var context = new VisitContext();
        await context.Database.OpenConnectionAsync(ct);
        await context.Database.EnsureCreatedAsync(ct);
        context.AddRange(
            Visit(1, " A ", 0, 0.00m, 5, new(2024, 1, 10)),
            Visit(2, " B ", 2, 12.50m, 8, new(2024, 2, 29)),
            Visit(3, "B", 0, null, 6, new(2024, 3, 1)),
            Visit(4, "A", 2, 7.50m, 7, new(2024, 12, 31)),
            Visit(5, "A", null, 0.00m, 6, new(2025, 1, 1)));
        await context.SaveChangesAsync(ct);
        var mapping = FrameRows.For<Visit>()
            .Column(DatabaseTests.CaseId, visit => visit.CaseId)
            .Column(DatabaseTests.Site, visit => visit.Site)
            .NullableColumn(DatabaseTests.Hours.NullAs(double.NaN), visit => visit.Hours)
            .Column(DatabaseTests.Fee, visit => visit.Fee ?? NaValue<decimal>.Na)
            .Column(DatabaseTests.Score, visit => visit.Score)
            .Column(DatabaseTests.Visited, visit => visit.Visited)
            .Column(DatabaseTests.Person, visit => visit.Person.ToString());

        var query = context.Visits.AsNoTracking().OrderBy(visit => visit.CaseId);
        var visits = await mapping.ReadAsync(query.AsAsyncEnumerable(), ct);

        DatabaseTests.AssertVisits([visits]);
    }

    private static Visit Visit(int number, string site, double? hours, decimal? fee, int score, DateOnly visited) =>
        new($"00{number}", site, hours, fee, score, visited, new($"5f0c1f0a-0000-4000-8000-00000000000{number}"));

    private sealed class VisitContext : DbContext
    {
        public DbSet<Visit> Visits => Set<Visit>();

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
            optionsBuilder.UseSqlite("Data Source=:memory:");

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<Visit>().HasKey(visit => visit.CaseId);
    }
}

internal sealed record Visit(string CaseId, string Site, double? Hours, decimal? Fee, int Score, DateOnly Visited, Guid Person);
