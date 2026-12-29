# Read an SPSS survey and keep the reasons for missing answers

SPSS stores a survey in a `.sav` file. The file holds the answers, the wording of each question and a label for each
code, such as 1 = "Very poor". It can also declare that some codes are not answers. In this survey 98 means "Don't
know" and 99 means "Refused".

Both programs read [survey.sav](survey.sav), which has seven invented replies from two clinics. They use
[Axiotypic.DataFrames.Spss](../../src/Axiotypic.DataFrames.Spss/README.md). It turns each declared code into a missing
value, so the code stays out of a mean, and puts the reason in a second column.

## Run the sample

From the repository root, run [SpssSurvey.cs](SpssSurvey.cs) or [SpssSurvey.fsx](SpssSurvey.fsx) with the SDK in
`global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file numerics/samples/SpssSurvey/SpssSurvey.cs -c Release --
dotnet fsi numerics/samples/SpssSurvey/SpssSurvey.fsx
```

To read another file, add its path to either command. The programs then leave out the summary by clinic. If they cannot
read the file, they print the reason and end with exit code 1.

The C# program also works with Native AOT, which `dotnet publish` uses for it by default.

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
Column        Level    Missing range  Question
------------  -------  -------------  ---------------------------------------
respondent    Nominal  none           Respondent number
clinic        Nominal  none           none
satisfaction  Ordinal  none           How satisfied were you with your visit?
wait          Scale    900 to 999     How many minutes did you wait?
visit         Scale    none           none
größe         Scale    none           Height in cm
```

A frame has no place for the questions, so the reader returns them beside it. A third table lists each code with its
label, and says whether it means a missing answer.

```text
clinic  people  answered  mean
------  ------  --------  ----
A            4         2     3
B            3         2   3.5
```

The four codes from clinic A are 1, 5, 98 and 99. Two of them are answers, and their mean is 3. With all four, the mean
would be 50.75.

## Keep the two columns together

A program can rename or drop a column and forget its column of reasons. `SpssVariable.ReasonColumn` gives the
name that the reader chose, so look it up there rather than add `_reason` yourself. It is null if the file declares no
missing codes for the variable.

## Why we wrote our own reader

On 29 December 2026 we tried [Curiosity.SPSS](https://www.nuget.org/packages/Curiosity.SPSS/1.3.2) 1.3.2, a library under
the MIT license. It fell short in four ways:

- It lost or moved answers in some valid files and reported no error. It dropped the last row of `survey.sav`.
- A damaged file of 11,635 bytes made it allocate 1,000 MB before it failed.
- It gave the codes of text answers as numbers that make no sense.
- It worked with Native AOT only if the program kept the whole library.

The [results of the trial][trial] have the evidence. They also compare four ways to keep a reason for a missing answer,
and say why we chose a second column.

## Make the survey files again

The [fixture](fixture) directory has the uv project that wrote both survey files. It also records what pyreadstat reads
from them, and the tests compare both programs with that record. The build and the tests do not need Python.

```shell
cd numerics/samples/SpssSurvey/fixture
uv run survey.py
```

The survey is also saved without compression in [survey-uncompressed.sav](survey-uncompressed.sav). PSPP 2.0.0 reads the
same answers, labels, missing codes and means from both files.

[trial]: https://github.com/axiotypic/axiotypic-dotnet/blob/ef8f20c3d6212f5705ba0db00e6e860e8bd201f09dcc63f982d515cb93b01821/numerics/samples/SpssSurvey/README.md#result
