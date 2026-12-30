# Combine two batches of visit scores

Each visit has one score before a class and one after it. The second batch lists visit 102 first and puts the
score in its first column. `AppendRows` matches the columns by name. `PivotWider` matches observations by visit
and site. Visit 101 has scores 5 and 6, even though the first score in the second batch is 8.

Visits 101 and 103 took place at site A. Site B has yet to report its fee. The inner join keeps two visits.
The left join keeps all three. `JoinRelationship.ManyToOne` requires one fee at most for each site, so a
second entry for A would cause an error. The last line lists positions in the fee table before the scores
are stacked again. Both visits to A use row 0. The unmatched visit to B has position -1.

The programs also check a table of reports from site A for visits 101 and 102. They join on both site and visit.
Visit 101 gets the region North. Visit 102 took place at B, and A sent no report for visit 103. Both get NA.
The programs call `AllowMissing()` on the region column before the join so that it can hold these gaps.

## Run the examples

From the repository root, run [CombineVisits.cs](CombineVisits.cs) or [CombineVisits.fsx](CombineVisits.fsx).
Both programs build the local libraries as needed.

```shell
dotnet run --file numerics/samples/CombineVisits/CombineVisits.cs -c Release --
dotnet fsi numerics/samples/CombineVisits/CombineVisits.fsx
```

Both print the same text.

```text
2 of the 3 visits have a fee.

visit  site   fee  stage   score
-----  ----  ----  ------  -----
  101  A     12.5  before      5
  101  A     12.5  after       6
  102  B      NaN  before      6
  102  B      NaN  after       8
  103  A     12.5  before      4
  103  A     12.5  after       7

6 rows and 5 columns.

The rows of the fee table for visits 101, 102 and 103 are 0, -1 and 0.
```

`NaN` in the `fee` column means that the site has not reported its fee. It does not mean that the visit was free.

The two rows for each visit carry the same fee. Sum fees on the frame with one row per visit to avoid
counting each fee twice.
