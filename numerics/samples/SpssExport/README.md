# Write a frame to an SPSS file

Both programs make a frame with four invented replies, describe its questions and write it as a `.sav` file. SPSS and
other programs that read the format can then open it. They use
[Axiotypic.DataFrames.Spss](../../src/Axiotypic.DataFrames.Spss/README.md).

A frame holds names, values and types. It has no place for the wording of a question, or for a code that means "Don't
know". An `SpssDataset` holds the frame and a description for each column that needs one.

In this survey 98 means "Don't know" and 99 means "Refused". The second person did not know, so the frame has a missing
value and the reason in a second column. The writer finds the code for that reason, 98, and stores it. A program that
reads the file then leaves it out of a mean, because the file declares the code as missing.

## Run the examples

From the repository root, run [SpssExport.cs](SpssExport.cs) or [SpssExport.fsx](SpssExport.fsx). Both programs build the
local libraries as needed. To keep the file, add its path to either command. A file that already exists there is replaced.

```shell
dotnet run --file numerics/samples/SpssExport/SpssExport.cs -c Release --
dotnet fsi numerics/samples/SpssExport/SpssExport.fsx
```

Both print the same text.

```text
respondent  satisfaction  satisfaction_reason  wait  visit
----------  ------------  -------------------  ----  ----------
P01                    5  NA                     12  2024-02-29
P02                  NaN  Don't know             30  2024-03-01
P03                  NaN  NA                     45  2024-03-02
P04                    2  NA                    NaN  2024-03-04

4 rows and 5 columns.

Satisfaction in the file: 5, 98, NaN, 2
1 visit in February. The question was: How satisfied were you with your visit?
The name 'wait (minutes)' has a character other than a letter, a digit or one of . _ @ # $, so SPSS does not allow it. Rename the column.
```

The third person left the question blank and gave no reason, so the file has an ordinary gap there.

The wait was a whole number in the frame, and it comes back as a `double`. SPSS has only one type of number.

The last line shows an error. SPSS does not allow a space or a bracket in a name, so the writer stops before the first
byte. The [package guide](../../src/Axiotypic.DataFrames.Spss/README.md#what-a-file-cannot-hold) lists the other limits.
