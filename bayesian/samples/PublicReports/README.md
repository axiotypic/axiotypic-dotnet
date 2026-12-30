# Share reports of two studies

The [replication sample](../Replication/README.md) leaves a folder with the rows, the draws and the private records of two
studies. This sample makes a public report from each record, for rows that anyone can have and for rows that few can see.

## Check the supplied reports

Run the [C# file-based app](PublicReports.cs) or the [F# script](PublicReports.fsx) from the root of the repository.

```shell
dotnet run --file bayesian/samples/PublicReports/PublicReports.cs -c Release --
dotnet fsi --exec bayesian/samples/PublicReports/PublicReports.fsx
```

Without arguments, each program makes the supplied reports again from the [records](../Replication/bundle/) and compares
them. It ends with `Checked.` and exit code 0. If a report differs, the program gives the number of the first line that
does, and ends with `Not checked.` and exit code 1. It does not fit the studies again.

A failed check does not print the line itself. The line can have a private value, and others may read the output, as in
the log of a public build.

## Read a report before you export it

`preview` prints everything that the files would have, and writes no file. `export` writes them. It refuses to replace a
file. If it cannot write both reports, it leaves neither. It sends nothing anywhere.

```shell
dotnet run --file bayesian/samples/PublicReports/PublicReports.cs -c Release -- preview bayesian/samples/Replication/bundle restricted
dotnet run --file bayesian/samples/PublicReports/PublicReports.cs -c Release -- export bayesian/samples/Replication/bundle public restricted
dotnet fsi --exec bayesian/samples/PublicReports/PublicReports.fsx read public
```

`read` needs only the exported files. It prints what the preview showed.

| | `restricted` | `open` |
| --- | --- | --- |
| For | Rows that only some people can see | Rows that anyone can have |
| Supplied reports | [restricted](restricted/) | [Beside the rows](../Replication/bundle/) |
| Numbers from the methods | 3 significant digits | All digits |
| Other values from the methods | The standard error, and whether each method finished well | All, with the hash of the draws |
| Planned grid, reasons and evidence | Left out | Released |
| Fingerprints of the rows | Left out | Left out. The record has them. |

## Repeat a public analysis

The folder [bundle](../Replication/bundle/) has everything about the two synthetic studies, with their reports. Two
commands take a reader from the rows to the reports. The first fits both studies again and compares them with the
records. The second makes the reports again from the records, with the choices for `open` rows, and compares them.

```shell
dotnet run --file bayesian/samples/Replication/Replication.cs -c Release -- verify bayesian/samples/Replication/bundle
dotnet run --file bayesian/samples/PublicReports/PublicReports.cs -c Release -- check bayesian/samples/Replication/bundle bayesian/samples/Replication/bundle open
```

The first command also finds a changed row, or a file of draws that is not the one in the record.

## Keep the rows private

The rows in this example are synthetic. Read the reports in [restricted](restricted/) as if they were not. They give the
question, the model, every setting, the results and how to ask for the rows. They also list what a reader cannot check:

- whether other rows are those of the study
- whether the study is a copy of the earlier one
- whether a repeated calculation gives exactly the same numbers
- why the authors say that the two studies are independent.

Someone who gets access to the rows can also get the record. That person can run `verify` as above, and `check` with
`restricted`.

**These reports would not protect real people.** Each group has only 10 or 20 trials at each age. Someone who knows that
can [try every set of counts](../../../numerics/src/Axiotypic.Statistics.Modeling/README.md#share-a-report-of-a-run) for
groups A and B. The estimate and limits of the Wald method, with three digits, leave 40 of 1.6 million sets for the
original study and 560 of 84 million for the replication. For such a study, ask first whether the estimates can be public.

## Report a method that did not run

Make the folder `reused` as in [Reuse the seed by mistake](../Replication/README.md#reuse-the-seed-by-mistake). Its second
study has a result for the Wald method and none for NUTS, which was blocked.

```shell
dotnet run --file bayesian/samples/PublicReports/PublicReports.cs -c Release -- preview reused restricted
```

The report keeps the method in the table of results, with the status `Blocked`. The issue `StreamOverlap` has a general
description. The words of the record can quote a study, so the report leaves them out and says so.

## Use it for your own study

Change `Disclose` in the C# app or `disclose` in the F# script. The code, the way to get the rows and the claim that the
analysis was planned are statements that only you can make. The library cannot check them. The
[guide to reports](../../../numerics/src/Axiotypic.Statistics.Modeling/README.md#share-a-report-of-a-run) describes each
choice, and [the format](../../../docs/saved-files.md#the-fields-of-a-public-report) describes the file.
