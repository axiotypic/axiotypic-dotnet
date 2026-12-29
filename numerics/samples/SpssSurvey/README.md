# Read an SPSS survey and keep the reasons for missing answers

SPSS stores a survey in a `.sav` file. The file holds the answers, the wording of each question and a label for each
code, such as 1 = "Very poor". It can also declare that some codes are not answers. In this survey 98 means "Don't
know" and 99 means "Refused".

Both programs read [survey.sav](survey.sav), which has seven invented replies from two clinics. They turn each declared
code into NaN, so it stays out of a mean. They put the reason in a second column.

## Run the sample

From the repository root, run [SpssSurvey.cs](SpssSurvey.cs) or [SpssSurvey.fsx](SpssSurvey.fsx) with the SDK in
`global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file numerics/samples/SpssSurvey/SpssSurvey.cs -c Release --
dotnet fsi numerics/samples/SpssSurvey/SpssSurvey.fsx
```

To read another file, add its path to either command. The programs then leave out the summary by clinic.

## Read the output

```text
respondent  clinic  satisfaction  satisfaction_reason  wait  wait_reason             visit       größe
----------  ------  ------------  -------------------  ----  ----------------------  ----------  -----
P01         A                  1  NA                     12  NA                      2024-02-29    171
P02         A                  5  NA                   30.5  NA                      2024-03-01  160.5
P03         A                NaN  Don't know            NaN  Left before being seen  NA            182
P04         A                NaN  Refused               NaN  Not recorded            2024-03-04    NaN
P05         B                  4  NA                    NaN  900                     2024-03-05    158
P06         B                  3  NA                     45  NA                      2024-03-06    165
P07         B                NaN  NA                    NaN  NA                      2024-03-07    177
```

The survey declares every wait from 900 to 999 as missing. P05 has the code 900, which has no label, so the reason is
the code itself. P07 left both questions blank. That is an ordinary gap, so there is no reason to show.

```text
clinic  people  answered  mean
------  ------  --------  ----
A            4         2     3
B            3         2   3.5
```

The four codes from clinic A are 1, 5, 98 and 99. Two of them are answers, and their mean is 3. With all four, the mean
would be 50.75.

The last line of the output compares this sample with the `SpssReader` class of the library. That class finds six of the
seven rows. [The library can misread a valid file](#the-library-can-misread-a-valid-file) explains why.

## Result

The sample tests whether we should publish a package that reads SPSS files. It uses
[Curiosity.SPSS](https://www.nuget.org/packages/Curiosity.SPSS/1.3.2) 1.3.2. We checked the facts below on 29 December
2026.

**Write our own package that reads SPSS files, and do not base it on this library.** Someone needs to read these files,
and our packages must work with Native AOT. Nobody needs to write them. The library falls short in four ways:

- It loses or moves answers in some valid files and reports no error.
- A small damaged or hostile file can make it use far more memory than the caller allows.
- It gives the codes of text answers as numbers that make no sense.
- It works with Native AOT only if the program keeps the whole library. Two warnings remain even then.

We looked at two other ways to avoid these faults:

- **Fix the library or keep our own copy.** The license allows it. We would then maintain all of it, about 4,100 lines
  when decompiled, including code to write files that we do not need.
- **Call ReadStat, the C library that R and Python use.** We would have to build and ship it for each platform.

This sample already reads the cells with its own code. A package must also read the descriptions of the columns and turn
the cells into numbers, text and dates. Until we have one, use this sample as a guide.

### Compare ways to keep a reason

A frame has one missing value for each type and no place for a reason. These are four ways to add one.

| Choice | Change to our libraries | Memory for each row | What can go wrong |
| --- | --- | ---: | --- |
| Put the reason in a second column, as here | None | 16 bytes more | A program can rename, drop or reshape one column and forget the other |
| Keep the codes and store a list of the missing ones with the column | Every calculation must check the list | None | A calculation that skips the check counts 98 as an answer and gives a wrong mean with no error |
| Add a column type that holds a number or a reason | A new type beside the 42 that a frame has, and support for it in each calculation | 1 to 8 bytes more, depending on the layout | A calculation refuses the column until someone adds support |
| Hide the reason in the unused bits of a NaN | The code that prints, saves and loads a frame | None | The reason vanishes with no error. It survived `TakeRows` in our test, but JSON lost it |

The second column costs 16 MB for 10,000 people and 100 questions with missing codes. The answers themselves take 8 MB.

To judge the size of the second choice, we searched `numerics/src` for `IsNaN`, `IsNa` and `IsMissing`, leaving out
`Axiotypic.Numerics`. The search finds 142 lines in 72 files. Not all of them read a column, and other families have
more, so the number is only a rough guide.

We suggest the second column. It works today, and it needs nothing new: `Mean(Missing.Omit)` already leaves out NaN.

### What a frame cannot hold

A frame keeps the names of the columns, the answers, the dates and the label for each code. It has no place for these
parts of the file:

| Part of the file | What the sample does |
| --- | --- |
| Wording of each question | Prints it. A program must keep it beside the frame |
| Measurement level: nominal, ordinal or scale | Prints it. The library says "Nominal" or "Scale" when the file gives no level |
| Which codes are declared missing, including ranges | Turns the codes into NaN and keeps the reasons, but not the declaration |
| Two codes with the same label | Stops with an error, because a frame allows each label once in a column |
| Column that holds the weight of each reply | Keeps the column, but not the fact that it holds weights |
| Title and notes of the file, its date and the program that wrote it | Drops them. The library can read them |
| Display format, width and alignment of each column | Drops them. The library can read them |
| Questions that allow several answers, and named sets of columns | Drops them. The library gives only the bytes |
| Role of a column, such as input or output, and custom attributes | Drops them. The library gives only the bytes |
| Date settings, file ID and settings for the screen | Drops them. The library gives only the bytes |

A frame can store the order of an ordinal question as an ordered set of categories. `Mean` then refuses the column, so
the sample attaches only the labels.

The [semantics page of haven](https://haven.tidyverse.org/articles/semantics.html) shows how R handles labels and missing
codes.

### The library can misread a valid file

A compressed file gives each cell a code of one byte and stores the codes in blocks of eight. The last block can include
a code that marks the end of the data, with zeros to fill the rest. The library handles neither case:

- **The end code shares a block with answers.** The library drops the whole block. `survey.sav` loses its last row.
- **A block holds only zeros.** The library adds a cell that is not in the file, so each later answer moves one column
  to the right. We saw this in files with eight columns. A file with seven rows still gave seven rows, but with wrong
  answers, so a count of the rows does not find the fault.

The files came from [pyreadstat](https://github.com/Roche/pyreadstat) with `row_compress=True`. It uses a C library called
ReadStat. The `haven` package for R uses ReadStat too, and `write_sav` compresses files this way by default. Neither SPSS
nor PSPP, a free program like it, wrote an end code in the 16 compressed files that we inspected.

The sample avoids both faults. It uses the library to read the descriptions of the columns, and its own `Cells` function
to read the answers.

### Files that the sample refuses

We tried 14 files that SPSS wrote, from version 6.1 to version 24. They come with the R packages `haven` and `foreign`.
The sample reads eight of them. It stops with an error at the other six:

- Three have labels or missing codes for text answers. A frame can hold labels for text, but the library gives the codes
  as numbers that make no sense, so the sample would have to decode them.
- One has two codes with the same label.
- One has a date far out of range, which the library cannot convert.
- One uses the byte order of older Macintosh computers, which the library cannot read.

We also checked the `Cells` function alone, without the frame. It read 13 of the 14 files, and every row and value agreed
with pyreadstat. We compared dates as the numbers that the file stores.

The sample also stops at a date with a time of day, at a `.zsav` file, and at an accented letter that the library
damaged in text of more than 255 bytes.

Two problems give no error. The library can add stray letters to the end of a question, which we saw in the file from
SPSS 6.1. A column that shows a time, a month, a quarter or a week gives a number of seconds.

### Truncated files and size limits

We cut each file short at every possible length and counted the lengths at which a reader gave no error.

| File | Lengths | `SpssReader` gives no error | This sample gives no error |
| --- | ---: | ---: | ---: |
| `survey.sav` | 1,394 | 296 | 0 |
| `survey-uncompressed.sav` | 1,434 | 336 | 0 |

With no error, `SpssReader` returned too few rows or wrong answers.

The sample compares the number of rows in the header with the number it reads. A file can say that it does not know its
number of rows. The sample refuses such a file, because it could not tell whether the file is complete.

The sample limits the size of the file and the number of cells. It cannot limit the memory that the library uses for the
descriptions of the columns. A file of 11,635 bytes that claimed a label of 1,000,000,000 bytes made the library allocate
1,000 MB before it failed. Read files from people you do not trust in a separate process with a memory limit.

### License, upkeep, trimming and Native AOT

| Question | Finding |
| --- | --- |
| License | MIT |
| Size | One assembly of about 70 KB for .NET Standard 2.0, with no dependencies |
| Upkeep | One commit in 2024, none in 2025 and 12 in 2026. Version 1.3.2 came out on 30 June 2026 |
| Use | 76,207 downloads from nuget.org. The authors say they use it in production, "but mostly for write scenarios" |
| Trimming | Two warnings, IL2067 and IL2087. The program then fails with "Linked away" |
| Native AOT | The same two warnings. The program then fails with "missing native code or metadata" |

We let the warnings pass for these two tests. Both programs start, but neither can read a file. The library creates
objects with `FormatterServices.GetUninitializedObject`, and the trimmer cannot see which types that needs. Adding
`<TrimmerRootAssembly Include="Curiosity.SPSS" />` to the project keeps the whole library. Both programs then gave the
same output as the ordinary build, although the warnings remain. A file-based app publishes with Native AOT by default,
so `SpssSurvey.cs` turns that off.

## Make the survey files again

The [fixture](fixture) directory has the uv project that wrote both survey files. It also records what pyreadstat reads
from them, and the tests compare both programs with that record. The build and the tests do not need Python.

```shell
cd numerics/samples/SpssSurvey/fixture
uv run survey.py
```

The survey is also saved without compression in [survey-uncompressed.sav](survey-uncompressed.sav). PSPP 2.0.0 reads the
same answers, labels, missing codes and means from both files.
