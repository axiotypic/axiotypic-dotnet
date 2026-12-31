# Axiotypic.Sql.EntityFrameworkCore.Testing

Test that an Entity Framework Core model matches a SQL Server database project. The comparison reads the project's
DACPAC without connecting to a database or running a migration. It targets .NET 11 and works with any test framework.

## Compare a context with a DACPAC

Use `SqlProjectComparisonOptions.Strict` to fail the test on every difference the comparison detects.
With the default options, [four rules](#what-is-compared) report differences without failing the test.
For example, the default check can pass when EF Core omits a required column and an insert would fail.

```csharp
using Axiotypic.Sql.EntityFrameworkCore.Testing;
using Microsoft.EntityFrameworkCore;

[Fact]
public void The_model_matches_the_SQL_project()
{
    var options = new DbContextOptionsBuilder<ShopContext>().UseSqlServer().Options;
    using var context = new ShopContext(options);

    var comparison = SqlProjectComparison.Create(context, "Shop.Database.dacpac", SqlProjectComparisonOptions.Strict);
    comparison.ThrowIfDifferent();
}
```

```fsharp
open Axiotypic.Sql.EntityFrameworkCore.Testing
open Microsoft.EntityFrameworkCore

let checkProject (context: DbContext) =
    let comparison = SqlProjectComparison.Create(context, "Shop.Database.dacpac", SqlProjectComparisonOptions.Strict)
    comparison.ThrowIfDifferent()
```

Build the context with every option and service that changes its model. It needs no connection string.
If the comparison fails, `SqlProjectMismatchException.Comparison` holds the result. The message lists the differences.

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

## Inspect the differences

To keep the default rules, omit the options. Print the comparison to see the reported differences even when the
test passes.

```csharp
var comparison = SqlProjectComparison.Create(context, "Shop.Database.dacpac");
Console.WriteLine(comparison);
comparison.ThrowIfDifferent();
```

```fsharp
let comparison = SqlProjectComparison.Create(context, "Shop.Database.dacpac")
printfn "%O" comparison
comparison.ThrowIfDifferent()
```

`Differences` lists every difference the comparison found, ordered by object name and rule. This includes
[accepted differences](#accept-a-difference). The comparison splits all other differences into `Unexpected`
(which fail the test) and `Reported` (which only appear in the report). `Matches` is true if `Unexpected`
is empty and the list of accepted differences has no stale, duplicate or ambiguous entries.

## Compare a DACPAC from a stream

For a DACPAC in an embedded resource, pass a stream to `CreateFromStream`.

```csharp
using var dacpac = typeof(ShopTests).Assembly.GetManifestResourceStream("Shop.Database.dacpac")!;
SqlProjectComparison.CreateFromStream(context, dacpac, SqlProjectComparisonOptions.Strict).ThrowIfDifferent();
```

```fsharp
use dacpac = typeof<ShopTests>.Assembly.GetManifestResourceStream "Shop.Database.dacpac" |> nonNull
SqlProjectComparison.CreateFromStream(context, dacpac, SqlProjectComparisonOptions.Strict).ThrowIfDifferent()
```

The stream stays open, and its position can change. Omit the options to use the defaults.
The existing call `Create(context, dacpac, options)` also works.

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
var options = SqlProjectComparisonOptions.Strict with
{
    KnownDifferences =
    [
        new KnownDifference(ModelDifferenceRule.Precision, "shop.order.total", "The column narrows in the next release."),
    ],
};
SqlProjectComparison.Create(context, "Shop.Database.dacpac", options).ThrowIfDifferent();
```

```fsharp
let accepted = KnownDifference(ModelDifferenceRule.Precision, "shop.order.total", "The column narrows in the next release.")
let options =
    SqlProjectComparisonOptions(
        ReportedRules = SqlProjectComparisonOptions.Strict.ReportedRules,
        KnownDifferences = [| accepted |])
SqlProjectComparison.Create(context, "Shop.Database.dacpac", options).ThrowIfDifferent()
```

The comparison matches an accepted difference by rule and object name. It ignores changes to the detail, so the
example accepts any difference in precision or scale on that column. Check `Differences` to see the current values.
An entry that no longer matches appears in `Stale`. A repeated entry appears in `Duplicates`. Both fail the test.

`ReportedRules` replaces the set of rules that are only reported. The strict preset uses an empty set.
Each comparison copies both collections before it reads the DACPAC.

### Update accepted foreign keys

Foreign key names now include the referenced columns. For example, `shop.order(customer_id) -> shop.customer(id)`
and `shop.order(customer_id) -> shop.customer(legacy_id)` identify different relationships. Use the exact name from
`ModelDifference.ObjectName`. Identifiers containing dots, brackets, commas or parentheses appear in brackets,
as in `shop.[online.order].total`.

An older name such as `shop.order(customer_id) -> shop.customer` still works if it matches a single relationship
for that rule. If it matches several, the entry appears in `Ambiguous` and the test fails. Replace the entry with
the full name of each relationship you want to accept.

## Other packages

[ErikEJ.EfCore.SchemaCompare](https://www.nuget.org/packages/ErikEJ.EfCore.SchemaCompare/) compares a model with a live
database. It also covers indexes and defaults. Use it when the test already has a database.
