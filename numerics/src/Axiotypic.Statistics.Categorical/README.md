# Regular log-linear fits

`Axiotypic.Statistics.Categorical` is an unpublished project. Use a
[table specification](../Axiotypic.Statistics.Modeling/README.md#compile-a-hierarchical-count-model) to fix the sampling
plan, hierarchy, support and any log offset. The examples below use the synthetic injury profiles from the
[reference tests](../../test/Axiotypic.Statistics.Categorical.Tests/LogLinearTests.cs). Severity varies fastest.

## C#

```csharp
using Axiotypic.Statistics.Categorical;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

var a = TableAxis.Create<int>("rollover", [0, 1]);
var b = TableAxis.Create<int>("ejection", [0, 1]);
var c = TableAxis.Create<string>("severity", ["other", "severe"]);
var table = CountTable.Create([a, b, c], [46, 9, 34, 29, 32, 19, 28, 37]);
var terms = GeneratorSet.Maximal(Generator.Of(a, c), Generator.Of(b, c));
var spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(a, b));
var options = new LogLinearOptions
{
    Coding = CodingOptions.Sum,
    Counts = new CountFitOptions { RankTolerance = 1e-13 }
};

var result = LogLinear.Fit(spec, options, CancellationToken.None);
if (result is TableFitResult.Regular ok)
{
    var severe = ok.Fit.ConditionalProbabilities(c, "severe");
    Console.WriteLine(string.Join(", ", severe));
}
else if (result is TableFitResult.Failure failure)
{
    Console.WriteLine(failure.Error);
}
```

## F#

```fsharp
open System
open System.Threading
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Modeling.Tables
open Axiotypic.Statistics.Regression

let a = TableAxis.Create("rollover", [| 0; 1 |])
let b = TableAxis.Create("ejection", [| 0; 1 |])
let c = TableAxis.Create("severity", [| "other"; "severe" |])
let counts = [| 46L; 9L; 34L; 29L; 32L; 19L; 28L; 37L |]
let table = CountTable.Create([| a; b; c |], counts)
let terms = GeneratorSet.Maximal(Generator.Of(a, c), Generator.Of(b, c))
let spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(a, b))
let options = LogLinearOptions(Counts = CountFitOptions(RankTolerance = Nullable 1e-13), Coding = CodingOptions.Sum)

match LogLinear.Fit(spec, options, CancellationToken.None) with
| :? TableFitResult.Regular as ok ->
    let severe = ok.Fit.ConditionalProbabilities(c, "severe")
    Console.WriteLine(String.Join(", ", severe))
| :? TableFitResult.Failure as failure -> Console.WriteLine(failure.Error)
| _ -> failwith "Unexpected table fit result"
```

The four probabilities in profile order are 1/5, 3/7, 1/3 and 3/5. Supply the original table axis to select the
outcome. Omitting the key returns probabilities for all levels in full cell order. This normalization leaves the
sampling experiment unchanged. A profile with no active cell gives undefined probabilities (`NaN`).

## Reading a fit

- `Basis.Design.RowToCell` and `CellToRow` translate between active observations and the declared table. A row of
  −1 identifies an excluded cell. Consult `Spec.Table.Support` and `Spec.Sample.FixedTotals` to distinguish
  impossible cells and empty profiles. Both have zero fitted counts and undefined residuals.
- `Basis.BasisToCandidate` identifies each fitted column's recipe. The inverse map uses −1 for aliases.
  Use `Basis.ColumnRank.IsEstimable` with contrasts on `Basis.ColumnRank.Schema`. Even a retained column's
  coefficient can be unidentifiable on the full design. The rank tolerance defaults to 10⁻¹³.
- For m active cells, rank r and q positive fixed totals, residual degrees of freedom are m − r and the parameter
  count is r − q. Here those numbers are 1 and 3. `LogLikelihood` includes the constants for the sampling plan.
  `Poisson` exposes the underlying regression in active order. Its likelihood and covariance are unconditional.
  The table fit supplies no conditional standard errors or tests.
- `Record` holds the solver status, iteration count and controls. The largest scaled margin error divides each
  absolute discrepancy by the larger of one and the corresponding observed total. The check uses all levels and
  includes the grand total. Its limit is the larger of 10⁻⁹ and exp(tolerance) − 1.
- A failure retains the table and requested controls. `Record` is available once the solver runs. `Rejection`
  retains its original failure case. Separation gives no boundary estimate. Cancellation throws
  `OperationCanceledException` with the caller's token. Invalid arguments throw before fitting.

## Workspace

`MaxWorkspaceBytes` defaults to 256 MiB. [TableWorkspace](TableWorkspace.cs) estimates numeric buffer payloads
before building either matrix. With c candidates and p = min(m, c), it allows 4mc + 8mp doubles for the builder,
candidate and retained designs, rank work, count solver and thin factorizations. It adds 4cp + 12p² doubles for
alias projections, factors, rotations and covariance, plus row, cell, column and axis buffers. This conservative
estimate includes buffers from different phases. It excludes .NET object overhead and caller-owned inputs.

At 65,536 rows and 128 retained columns the design, three solver matrices and rotation alone require 268,566,528
bytes. That request exceeds the default before the other buffers are counted. Raising the limit does not remove
array bounds or the solver's per-cell Int32 constraint. Fixed totals and observed table counts use Int64.
