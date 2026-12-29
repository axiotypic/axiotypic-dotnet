# Axiotypic.Sql.EntityFrameworkCore.Testing

Test that an Entity Framework Core model matches a SQL Server database project. The comparison reads the project's
DACPAC without connecting to a database or running a migration. It targets .NET 11 and works with any test framework.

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

Build the context with every option and service that changes its model. It needs no connection string.
If the comparison fails, the exception lists the differences.

```text
The model of ShopContext does not match the SQL project.

Differences to fix, or to record as known:
  Precision shop.order.total: EF decimal(18,2), SQL decimal(9,2)
```

To build the DACPAC with the tests, reference the SQL project from the test project and copy its output.

```xml
<ProjectReference Include="../Shop.Database/Shop.Database.sqlproj" ReferenceOutputAssembly="false"
                  OutputItemType="Content" CopyToOutputDirectory="PreserveNewest" />
```

## Compare a DACPAC from a stream

If the DACPAC is not a file, such as an embedded resource, pass a stream to `CreateFromStream`. It uses the default options.

```csharp
using var dacpac = typeof(ShopTests).Assembly.GetManifestResourceStream("Shop.Database.dacpac")!;
SqlProjectComparison.CreateFromStream(context, dacpac).ThrowIfDifferent();
```

```fsharp
use dacpac = typeof<ShopTests>.Assembly.GetManifestResourceStream "Shop.Database.dacpac" |> nonNull
SqlProjectComparison.CreateFromStream(context, dacpac).ThrowIfDifferent()
```

The stream stays open, and its position can change. To choose the options, call `Create(context, dacpac, options)`.

## What is compared

For each mapped table the comparison checks its columns, types, lengths, precision, scale, nullability, identity,
primary key and foreign keys, including the columns they reference. An alias type counts as its underlying type.
EF Core must not write to a computed column. A column that EF Core declares as computed must also be computed in SQL.
For a view, the comparison only checks that the view or table and its columns exist. Both tables and views are
checked for primitive collections accidentally mapped as scalar JSON strings.

Foreign keys match by the referenced table and the pairs of dependent and referenced columns. A relationship
excluded with `ExcludeForeignKeyFromMigrations()` fails the comparison only if SQL declares that same constraint.
Other constraints on those columns are compared separately.

A simple `check ([column] is not null)` makes the column required, even when joined to other tests by `AND`.
The comparison does not infer nullability from alternatives joined by `OR` or from branches of a `CASE`.
It rejects checks nested more than 128 groups deep and requires a single `model.xml` of at most 256 MiB
uncompressed, with no document type declaration.

Four rules only report differences by default.

- `DeleteBehavior`: a foreign key's delete action differs.
- `UnmodeledForeignKey`: the project has an extra foreign key whose dependent columns are all mapped.
- `FixedLength`: one side is fixed-length and the other is not.
- `UnmappedRequiredColumn`: a required column without a default is missing from a writable table mapping.

The comparison skips indexes, unique constraints, default values, sequences, stored procedures and the text of views.
Names compare ordinally with the project's case sensitivity. The comparison does not model other collation rules.
It accepts an `nvarchar` property over a `varchar` column even if the column's encoding cannot represent every character.

## Accept a difference

Record a difference that you mean to keep and explain why.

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

A foreign key name includes its table, columns and the table it references, as in `shop.order(customer_id) -> shop.customer`.
Use the exact object name from `ModelDifference.ObjectName`. Identifiers containing dots, brackets, commas or
parentheses appear in brackets, as in `shop.[online.order].total`.

The comparison fails if you record the same rule and object twice or if a known difference no longer occurs.
`ReportedRules` replaces the set of rules that are only reported. An empty set makes every unexpected difference fail.

## Other packages

[ErikEJ.EfCore.SchemaCompare](https://www.nuget.org/packages/ErikEJ.EfCore.SchemaCompare/) compares a model with a live
database. It also covers indexes and defaults. Use it when the test already has a database.
