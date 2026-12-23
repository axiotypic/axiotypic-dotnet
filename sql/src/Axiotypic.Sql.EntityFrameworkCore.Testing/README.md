# Axiotypic.Sql.EntityFrameworkCore.Testing

Test that an Entity Framework Core model matches a SQL Server database project. The comparison reads the project's
DACPAC, so it needs no database, no migration and no container, and it runs in milliseconds.

It targets .NET 11 and works with any test framework.

## Compare a context with a DACPAC

```csharp
using Axiotypic.Sql.EntityFrameworkCore.Testing;
using Microsoft.EntityFrameworkCore;

[Fact]
public void The_model_matches_the_SQL_project()
{
    var options = new DbContextOptionsBuilder<ShopContext>().UseSqlServer().Options;
    using var context = new ShopContext(options);

    SqlProjectComparison.Create(context, "Shop.Database.dacpac").ThrowIfDifferent();
}
```

Build the context with every option and service that changes its model. It needs no connection string. The exception's
message lists each difference:

```text
The model of ShopContext does not match the SQL project.

Differences to fix, or to record as known:
  Precision shop.order.total: EF decimal(18,2), SQL decimal(9,2)
```

To build the DACPAC with the tests, reference the SQL project from the test project and copy its output:

```xml
<ProjectReference Include="../Shop.Database/Shop.Database.sqlproj" ReferenceOutputAssembly="false"
                  OutputItemType="Content" CopyToOutputDirectory="PreserveNewest" />
```

## What is compared

For each table that the model maps: that it and its columns exist, each column's type, length, precision, nullability
and identity, the primary key, and the foreign keys with the columns that they reference. A column that the project
computes must be one that EF Core never writes, and the reverse. An alias type counts as the type it stands for. A
`check ([column] is not null)` constraint counts as nullability.
For a view, only that it and its columns exist.

Four rules are reported and do not fail the test by default:

- `DeleteBehavior`: a foreign key's delete action differs.
- `UnmodeledForeignKey`: the project has a foreign key that the model does not.
- `FixedLength`: one side is fixed-length and the other is not.
- `UnmappedRequiredColumn`: a required column without a default is not mapped, so an insert would fail.

Indexes, unique constraints, default values, sequences, stored procedures and the text of views are not compared. Nor are
collations: an `nvarchar` property over a `varchar` column is accepted, although the column loses characters that its
collation cannot hold, unless that is a UTF-8 one.

## Accept a difference

Record a difference that you mean to keep, with the reason:

```csharp
var comparison = SqlProjectComparison.Create(context, "Shop.Database.dacpac", new SqlProjectComparisonOptions
{
    KnownDifferences =
    [
        new KnownDifference(ModelDifferenceRule.Precision, "shop.order.total", "The column narrows in the next release."),
    ],
});
comparison.ThrowIfDifferent();
```

A foreign key is named by its table, its columns and the table it references: `shop.order(customer_id) -> shop.customer`.

A known difference that no longer occurs also fails, so the list cannot go stale. `ReportedRules` replaces the
list of rules that are only reported. An empty list makes every rule fail the test.

## Other packages

[ErikEJ.EfCore.SchemaCompare](https://www.nuget.org/packages/ErikEJ.EfCore.SchemaCompare/) compares a model with a live
database. It also covers indexes and defaults. Use it when the test already has a database.
