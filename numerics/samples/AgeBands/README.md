# Put ages in bands and scores in groups

A survey asked five people for their age in whole years. One did not answer. The programs put the ages in the bands
15–24 and 25–34, and use the same bands for a second survey.

`NumericBins.FromWholeNumbers([15, 25, 35], ClosedSide.Left)` makes the bands. The edges are the ages at which a band
starts, so 24 is in the first band and 25 is in the second. Nobody of 14 fits, and the first attempt stops with an error
that names the row. The second attempt asks for open ends. This adds a band below 15 and a band from 35. The missing age
stays missing.

The new column lists all four bands as ordered categories. The second survey has nobody below 15 and nobody from 25 to
34, and its counts show zero for both.

The last part asks for four groups of about equal size from the scores 31, 40, 40, 52 and 47. The three cuts are the
quartiles 40, 40 and 47. The first two are equal because two people scored 40. No cut can put equal scores in different
groups. `CreateQuantileBins` throws an error in this case unless you pass `allowFewer`. The programs pass it and print
how many groups there are.

## Run the examples

From the repository root, run [AgeBands.cs](AgeBands.cs) or [AgeBands.fsx](AgeBands.fsx). Both programs build the local
libraries as needed.

```shell
dotnet run --file numerics/samples/AgeBands/AgeBands.cs -c Release --
dotnet fsi numerics/samples/AgeBands/AgeBands.fsx
```

Both print the same text.

```text
Row 0 of column 'age' holds 14, which is outside the bins. They go from 15 to 35 and are closed on the left. Use open ends to keep such values.

age  score  age_band
---  -----  --------
 14     31  below 15
 15     40  15–24
 24     40  15–24
 25     52  25–34
 NA     47  NA

5 rows and 3 columns.

age  age_band
---  -----------
 24  15–24
 41  35 and over

2 rows and 2 columns.

The bands are below 15, 15–24, 25–34, 35 and over.
They hold 0, 1, 0, 1 people.
The scores give 3 groups.

score  score_group
-----  -------------
   31  40 and below
   40  40 and below
   40  40 and below
   52  over 47
   47  over 40 to 47

5 rows and 2 columns.
```
