// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data.Common;
using System.IO.Compression;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Axiotypic.Sql.EntityFrameworkCore.Testing.Tests;

public class SqlProjectComparisonTests
{
    private static readonly ModelDifference s_length = new(ModelDifferenceRule.Length, "shop.order.reference", "EF varchar(max), SQL varchar(20)");

    private static readonly ModelDifference s_deleteBehavior = new(ModelDifferenceRule.DeleteBehavior, "shop.order(customer_id) -> shop.customer", "EF Cascade, SQL NoAction");

    [Fact]
    public void A_context_is_compared_with_a_DACPAC_without_a_connection()
    {
        using var context = ShopModel.Context();
        using var dacpac = ShopModel.Sql().ToDacpac();

        var comparison = SqlProjectComparison.Create(context, dacpac, null);

        Assert.True(comparison.Matches, comparison.ToString());
        comparison.ThrowIfDifferent();
    }

    [Theory]
    [InlineData(20, true)]
    [InlineData(10, false)]
    public void A_stream_a_path_and_explicit_options_give_the_same_comparison(int length, bool matches)
    {
        var connections = new ConnectionCounter();
        using var context = new DbContext(new DbContextOptionsBuilder()
            .UseSqlServer("Server=nowhere.invalid;Database=shop")
            .UseModel(ShopModel.Ef().Model)
            .AddInterceptors(connections)
            .Options);
        // Its delete action differs too, which is only reported.
        using var dacpac = ShopModel.Sql(reference: new TestColumn("reference", "varchar") { Length = length }, customerDeleteAction: 0).ToDacpac();
        var path = Path.Combine(Path.GetTempPath(), $"axiotypic-sql-test-{Guid.NewGuid():N}.dacpac");
        File.WriteAllBytes(path, dacpac.ToArray());
        try
        {
            var fromStream = SqlProjectComparison.CreateFromStream(context, dacpac);

            Assert.True(dacpac.CanRead);
            Assert.Equal(matches, fromStream.Matches);
            Assert.Equal(matches ? [] : [ModelDifferenceRule.Length], fromStream.Unexpected.Select(difference => difference.Rule));
            Assert.Equal([ModelDifferenceRule.DeleteBehavior], fromStream.Reported.Select(difference => difference.Rule));
            foreach (var other in (SqlProjectComparison[])
                [
                    SqlProjectComparison.Create(context, path),
                    SqlProjectComparison.Create(context, path, null),
                    SqlProjectComparison.Create(context, dacpac, null),
                    SqlProjectComparison.Create(context, dacpac, new SqlProjectComparisonOptions()),
                ])
            {
                Assert.Equal(fromStream.Unexpected, other.Unexpected);
                Assert.Equal(fromStream.Reported, other.Reported);
                Assert.Equal(fromStream.ToString(), other.ToString());
            }
        }
        finally
        {
            File.Delete(path);
        }

        Assert.Equal(0, connections.Opened);
    }

    [Fact]
    public void A_null_literal_is_a_path()
    {
        using var context = ShopModel.Context();

        // A second overload with two parameters that took a stream would make the first call ambiguous.
        Assert.Throws<ArgumentNullException>("dacpacPath", () => SqlProjectComparison.Create(context, null!));
        Assert.Throws<ArgumentNullException>("dacpac", () => SqlProjectComparison.CreateFromStream(context, null!));
    }

    [Fact]
    public void A_model_that_Microsoft_Build_Sql_wrote_is_read()
    {
        using var dacpac = new MemoryStream();
        using (var archive = new ZipArchive(dacpac, ZipArchiveMode.Create, leaveOpen: true))
        using (var source = typeof(SqlProjectComparisonTests).Assembly.GetManifestResourceStream("shop.model.xml")!)
        using (var entry = archive.CreateEntry("model.xml").Open())
        {
            source.CopyTo(entry);
        }

        dacpac.Position = 0;
        using var same = ShopModel.Context();
        using var changed = ShopModel.Context(model =>
        {
            _ = model.Entity<Order>().Property(order => order.Total).HasPrecision(18, 2);
            _ = model.Entity<Order>().Ignore(order => order.Placed);
        });

        var comparison = SqlProjectComparison.Create(same, dacpac, null);
        dacpac.Position = 0;
        var other = SqlProjectComparison.Create(changed, dacpac, null);

        Assert.True(comparison.Matches, comparison.ToString());
        Assert.Empty(comparison.Reported);
        Assert.Equal([new ModelDifference(ModelDifferenceRule.Precision, "shop.order.total", "EF decimal(18,2), SQL decimal(9,2)")], other.Unexpected);
        Assert.Equal([(ModelDifferenceRule.UnmappedRequiredColumn, "shop.order.placed")], other.Reported.Select(difference => (difference.Rule, difference.ObjectName)));
    }

    [Fact]
    public void A_mismatch_throws_and_names_each_difference()
    {
        using var context = ShopModel.Context();
        using var dacpac = ShopModel.Sql(reference: new TestColumn("reference", "varchar") { Length = 10 }).ToDacpac();

        var exception = Assert.Throws<SqlProjectMismatchException>(SqlProjectComparison.Create(context, dacpac, null).ThrowIfDifferent);

        Assert.StartsWith("The model of ShopContext does not match the SQL project.", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Length shop.order.reference: EF varchar(20), SQL varchar(10)", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_context_for_another_database_is_refused()
    {
        using var connection = new SqliteConnection();
        using var context = new DbContext(new DbContextOptionsBuilder().UseSqlite(connection).Options);
        using var dacpac = ShopModel.Sql().ToDacpac();

        Assert.Throws<ArgumentException>("context", () => SqlProjectComparison.Create(context, dacpac, null));
    }

    [Fact]
    public void A_missing_or_damaged_DACPAC_is_an_error()
    {
        using var context = ShopModel.Context();
        using var empty = new MemoryStream();
        using (var archive = new ZipArchive(empty, ZipArchiveMode.Create, leaveOpen: true))
        {
            archive.CreateEntry("Origin.xml");
        }

        empty.Position = 0;
        using var text = new MemoryStream("not a zip file"u8.ToArray());

        Assert.Throws<FileNotFoundException>(() => SqlProjectComparison.Create(context, Path.Combine(AppContext.BaseDirectory, "missing.dacpac")));
        Assert.Throws<InvalidDataException>(() => SqlProjectComparison.Create(context, empty, null));
        Assert.Throws<InvalidDataException>(() => SqlProjectComparison.Create(context, text, null));
    }

    [Fact]
    public void A_difference_fails_unless_it_is_known()
    {
        var comparison = Create([s_length]);
        Assert.False(comparison.Matches);
        Assert.Equal([s_length], comparison.Unexpected);

        var known = Create([s_length], new KnownDifference(ModelDifferenceRule.Length, "shop.order.reference", "Pending."));
        Assert.True(known.Matches);
        Assert.Empty(known.Unexpected);
    }

    [Fact]
    public void A_difference_under_a_reported_rule_passes()
    {
        var comparison = Create([s_deleteBehavior]);

        Assert.True(comparison.Matches);
        Assert.Equal([s_deleteBehavior], comparison.Reported);
        Assert.Contains(s_deleteBehavior.ToString(), comparison.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Control_characters_cannot_start_new_report_lines_or_terminal_commands()
    {
        var comparison = Create([s_length with { ObjectName = "shop.order.\nreference", Detail = "value\u001b[0m" }]);

        var exception = Assert.Throws<SqlProjectMismatchException>(comparison.ThrowIfDifferent);

        Assert.Contains(@"Length shop.order.\u000Areference: value\u001B[0m", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_caller_chooses_which_rules_are_only_reported()
    {
        var options = new SqlProjectComparisonOptions { ReportedRules = new HashSet<ModelDifferenceRule> { ModelDifferenceRule.Length } };

        var comparison = SqlProjectComparison.Create("ShopContext", [s_length, s_deleteBehavior], options);

        Assert.Equal([s_length], comparison.Reported);
        Assert.Equal([s_deleteBehavior], comparison.Unexpected);
    }

    [Fact]
    public void A_known_difference_matches_on_rule_and_object()
    {
        var comparison = Create([s_length], new KnownDifference(ModelDifferenceRule.ColumnType, "shop.order.reference", "Pending."));

        Assert.Equal([s_length], comparison.Unexpected);
        Assert.Single(comparison.Stale);
    }

    [Fact]
    public void A_known_difference_that_no_longer_occurs_fails()
    {
        var stale = new KnownDifference(ModelDifferenceRule.Length, "shop.order.reference", "Pending.", "#12");

        var comparison = Create([], stale);

        Assert.False(comparison.Matches);
        Assert.Equal([stale], comparison.Stale);
        Assert.Contains("Length shop.order.reference (#12: Pending.)", comparison.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_known_difference_recorded_twice_fails()
    {
        var known = new KnownDifference(ModelDifferenceRule.Length, "shop.order.reference", "Pending.");

        var comparison = Create([s_length], known, known with { });

        Assert.False(comparison.Matches);
        Assert.Single(comparison.Duplicates);
        Assert.Throws<NotSupportedException>(() => ((IList<KnownDifference>)comparison.Duplicates).Clear());
        Assert.False(comparison.Matches);
    }

    [Theory]
    [InlineData(" ", "Pending.")]
    [InlineData("shop.order", "")]
    public void A_known_difference_needs_an_object_and_a_reason(string objectName, string reason)
    {
        Assert.ThrowsAny<ArgumentException>(() => new KnownDifference(ModelDifferenceRule.PrimaryKey, objectName, reason));
    }

    private static SqlProjectComparison Create(IReadOnlyList<ModelDifference> differences, params KnownDifference[] known) =>
        SqlProjectComparison.Create("ShopContext", differences, new SqlProjectComparisonOptions { KnownDifferences = known });

    private sealed class ConnectionCounter : DbConnectionInterceptor
    {
        public int Opened { get; private set; }

        public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
        {
            Opened++;
            return result;
        }

        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            Opened++;
            return ValueTask.FromResult(result);
        }
    }
}
