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

Both print the same rows.

```text
Visits with a fee 2 of 3
101 before 5 fee 12.50
101 after 6 fee 12.50
102 before 6 fee unknown
102 after 8 fee unknown
103 before 4 fee 12.50
103 after 7 fee 12.50
Fee source rows 0, -1, 0
```

The two rows for each visit carry the same fee. Sum fees on the frame with one row per visit to avoid
counting each fee twice.
