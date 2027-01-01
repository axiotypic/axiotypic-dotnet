# Read birth records from a fixed-width file

Many public files put each field at a fixed position and use no separators. A separate document gives the positions.
[births.txt](births.txt) has five invented records of this kind, with 24 bytes each:

```text
2024010429F3420  A000001
2024022931M9999  A000002
2024031799F2870  A000003
2024052622M3105  B000001
2024110938F3660  B000002
```

| Position | Width | Field |
| --- | ---: | --- |
| 1 | 8 | Date of birth, as year, month and day |
| 1 | 4 | Year of birth, which is part of the date |
| 9 | 2 | Age of the mother in years. 99 means "not stated". |
| 11 | 1 | Sex, F or M |
| 12 | 4 | Weight at birth in grams. 9999 means "not stated". |
| 18 | 7 | Number of the record, which the programs leave out |

`FixedWidthLayout` holds this table, with the type of each column. The year shares its positions with the date, so the
layout adds it with `OverlappingField`. Any other overlap is an error.

The programs read two records at a time and keep only the totals, so that a file with millions of records needs no more
memory than this one. A weight of 9999 becomes a missing value, and the mean uses the other four.

They then read three records from a damaged file. The second has the letter O in place of a zero, and the third is cut
short. The report gives the line, the field and the position of each problem. `ReadFrame` would stop at the first one.

## Run the examples

From the repository root, run [BirthRecords.cs](BirthRecords.cs) or [BirthRecords.fsx](BirthRecords.fsx). Both programs
build the local libraries as needed.

```shell
dotnet run --file numerics/samples/BirthRecords/BirthRecords.cs -c Release --
dotnet fsi numerics/samples/BirthRecords/BirthRecords.fsx
```

Both print the same text.

```text
born        year  mother_age  sex  weight_g
----------  ----  ----------  ---  --------
2024-01-04  2024          29  F        3420
2024-02-29  2024          31  M          NA

2 rows and 5 columns.

born        year  mother_age  sex  weight_g
----------  ----  ----------  ---  --------
2024-03-17  2024          NA  F        2870
2024-05-26  2024          22  M        3105

2 rows and 5 columns.

born        year  mother_age  sex  weight_g
----------  ----  ----------  ---  --------
2024-11-09  2024          38  F        3660

1 row and 5 columns.

4 of 5 births have a weight. The mean is 3263.75 g.
1 of 3 records can be read.
Line 2, weight_g at position 12: InvalidFormat
Line 3, weight_g at position 14: WrongRecordLength
```
