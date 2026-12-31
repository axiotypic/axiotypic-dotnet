# Axiotypic.DataFrames.Spss

Read SPSS data files (`.sav`) into typed data frames, with the questions, the labels and the reasons for missing answers.
The package works with trimming, with Native AOT and in a browser. It does not write files.

```shell
dotnet add package Axiotypic.DataFrames.Spss
```

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error `AXNU0001`,
because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The [installation
guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app) shows how.

## Read a survey

Both examples print the question for each column, the mean satisfaction in each clinic, and how many people gave each
reason for no answer. They use the
[sample survey](https://github.com/axiotypic/axiotypic-dotnet/tree/main/numerics/samples/SpssSurvey).

### C#

```csharp
using System;
using System.IO;
using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Spss;

using var file = File.OpenRead("survey.sav");
var data = SpssFrames.Read(file);
foreach (var variable in data.Variables)
{
    Console.WriteLine($"{variable.Name} ({variable.Level}): {variable.Label}");
}

var clinic = Col.Named<string>("clinic");
var satisfaction = Col.Named<double>("satisfaction");
Console.WriteLine(data.Frame.GroupByColumns(clinic).Summarize(satisfaction.Mean(Missing.Omit).As("mean")));

if (data.Variable(satisfaction).ReasonColumn is { } name)
{
    var reason = Col.Named<NaValue<string>>(name);
    Console.WriteLine(data.Frame.FilterRows(reason.IsPresent()).GroupByColumns(reason).Summarize(Rows.Count().As("people")));
}
```

### F#

```fsharp
open System
open System.IO
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Spss

let run () =
    use file = File.OpenRead "survey.sav"
    let data = SpssFrames.Read file
    for variable in data.Variables do
        printfn $"{variable.Name} ({variable.Level}): {variable.Label}"

    let clinic = Col.Named<string> "clinic"
    let satisfaction = Col.Named<float> "satisfaction"
    let means = data.Frame.GroupByColumns(clinic).Summarize(satisfaction.Mean(Missing.Omit).As "mean")
    printfn $"{means}"

    match data.Variable(satisfaction).ReasonColumn with
    | null -> ()
    | name ->
        let reason = Col.Named<NaValue<string>> name
        let answers = data.Frame.FilterRows(reason.IsPresent())
        let people = answers.GroupByColumns(reason).Summarize(Rows.Count().As "people")
        printfn $"{people}"

run ()
```

`SpssFrames.ReadAsync(stream, ct)` reads a stream asynchronously, such as an upload. Neither method needs a stream that
can seek.

**Weights.** If the survey weights its replies, `WeightColumn` names the column that holds the weights. The reader does
not apply them, so the mean of a column in the frame has no weights.

## Types of the columns

| In SPSS | In the frame | Missing |
| --- | --- | --- |
| Number | `double` | NaN |
| Text | `string`, without the spaces at its end | An empty string |
| Text with codes for missing answers | `NaValue<string>` | NA for such a code, but an empty string for a gap |
| Date, month, quarter or week | `NaValue<DateOnly>` | NA |
| Date with a time | `NaValue<DateTime>` with no time zone | NA |
| Time of day, or length of time | `double`, in seconds. `IsTime` is true. | NaN |

SPSS stores no difference between an empty text and a missing one.

SPSS stores a month, a quarter or a week as a date. If someone enters `FEB 2024`, the frame holds 1 February. If someone
enters a full date and then shows it as a month, the frame holds the full date. So do not use such a column to group by
month without a check.

A column that SPSS shows as a date can hold a time of day as well. The reader refuses such a value with a
`FrameImportException`, because a date cannot hold the time. There are two ways to read the file:

- **To drop the time,** set `DropTimeFromDates` in `SpssOptions`. This applies to every such column in the file.
- **To keep the time,** give the column a format with a time in SPSS, such as DATETIME20, and save the file again.

## Codes and labels

A survey stores many answers as codes. The file can give a code a label, such as "Refused" for 99, and it can declare
that a code means a missing answer. By default, such a code becomes a missing value, so it does not change a mean. A
second column, right after the first, holds the reason. That is the label, or the code if it has no label. It is NA for
an answer, and for a gap that has no reason.

| `SpssOptions.MissingCodes` | A code for a missing answer | Column of reasons |
| --- | --- | --- |
| `AddReasons`, the default | A missing value | Yes, with the name of the column and `_reason` |
| `OmitReasons` | A missing value | No |
| `Keep` | An ordinary value | No |

If a variable already has the name of a column of reasons, the reader throws an `ArgumentException`. Set `ReasonSuffix`
to use another name.

`SpssVariable.Codes` lists labeled codes and individual missing codes. `MissingRange` holds a range of missing codes,
such as 900 to 999. Only labeled members of the range appear in `Codes` unless the file also lists them individually.
The reader uses the file's markers for open ends. It reports an open lower end as negative infinity and an open upper end
as positive infinity.

The column in the frame has the labels too, in `ValueLabels`, with these limits.

- **Two codes with one label.** A frame allows a label only once, so the column has no labels. `HasDuplicateLabels` is
  then true, and `Codes` has all the labels.
- **A code that does not fit.** For example, 99 represents 99 seconds past midnight and cannot be a `DateOnly`.
  Its label stays in `Codes` and, by default, in the column of reasons. With `Keep`, reading that value requires
  `DropTimeFromDates`.
- **Two codes that convert to one value.** For example, two timestamps can round to the same .NET tick.
  The column keeps the first label.

## Errors and limits

- A file that is damaged or cut short throws `InvalidDataException`. If a file gives neither its number of rows nor an end
  mark, the reader cannot tell whether rows are lost, so it refuses the file. Set `AllowUnknownRowCount` to read it.
- A value that does not fit its column throws `FrameImportException`, which names the column and the row.
- `.zsav` and encrypted files throw `NotSupportedException`. Save them as `.sav` without a password.
- **Encoding.** The reader uses the encoding that the file names. Older files can name none, or the wrong one. If the reader
  refuses a letter, set `SpssOptions.Encoding`. For a file from a Western European copy of Windows, try
  `CodePagesEncodingProvider.Instance.GetEncoding(1252)`. Then check the letters, because the wrong encoding can give wrong
  letters without an error.
- **Half a letter.** Some programs cut a long text to fit its field, even in the middle of a letter. If the text fills its
  field, the reader leaves out the half letter at the end. Anywhere else it is an error. The question for a column has no
  fixed field, so there this applies only to 120 bytes, and to 255 or more, where programs cut it.
- **Memory.** The reader holds the file and the columns in memory. `MaxBytes` defaults to 1 GiB. In `Limits`, `MaxRows`
  and `MaxColumns` apply to the input. The reader excludes columns of reasons from the count. `MaxFieldLength` counts
  UTF-16 code units in each decoded text answer. It does not limit names or labels.
