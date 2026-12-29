# Axiotypic.DataFrames.Spss

Read SPSS data files (`.sav`) into typed data frames. The reader is our own code, so it works with Native AOT.
It does not write files.

**No release has this package yet.** [Issue 1392](https://github.com/axiotypic/axiotypic-dotnet/issues/1392) lists what
is left to do. Until then, two parts of a file do not reach the frame:

- **Codes for missing answers.** A survey can declare that 98 means "refused". The reader leaves 98 as an ordinary
  number. Replace such codes before you compute a mean. In a column of dates, a code such as 99 is 99 seconds after the
  start of the calendar of SPSS, so the reader [refuses the file](#types-of-the-columns). With `DropTimeFromDates`, it
  becomes 14 October 1582.
- **Labels of values.** The file can say that 1 means "yes". The reader skips these labels.

## Read a survey

Both examples print the question for each column, and then the number of visits with a date. They use the
[survey of the sample](https://github.com/axiotypic/axiotypic-dotnet/tree/main/numerics/samples/SpssSurvey).

### C#

```csharp
using System;
using System.IO;
using System.Linq;
using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Spss;

using var file = File.OpenRead("survey.sav");
var data = SpssFrames.Read(file);
foreach (var variable in data.Variables)
{
    Console.WriteLine($"{variable.Name} ({variable.Level}): {variable.Label}");
}

var visit = data.Frame.Column(Col.Named<NaValue<DateOnly>>("visit"));
Console.WriteLine($"{visit.Count(day => !day.IsNa)} of {data.Frame.RowCount} visits have a date");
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

    let visit = data.Frame.Column(Col.Named<NaValue<DateOnly>> "visit")
    let dated = visit |> Seq.filter (fun day -> not day.IsNa) |> Seq.length
    printfn $"{dated} of {data.Frame.RowCount} visits have a date"

run ()
```

`SpssFrames.ReadAsync(stream, ct)` reads a stream that cannot seek, such as an upload.

## Types of the columns

| In SPSS | In the frame | Missing |
| --- | --- | --- |
| Number | `double` | NaN |
| Text | `string`, without the spaces at its end | An empty string |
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
- **Memory.** The reader holds the whole file in memory, and then the columns. `MaxBytes` defaults to 1 GiB. `Limits`
  holds the limits on rows, columns and the length of a text.
