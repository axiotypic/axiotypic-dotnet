# Repeat a study in another language

One analyst fits a study in C#. Another reads the plan in F#, fits a new study and compares the two.
Each step can also run in the other language.

## Check the supplied studies

Run the [C# file-based app](Replication.cs) or the [F# script](Replication.fsx) from the root of the repository.

```shell
dotnet run --file bayesian/samples/Replication/Replication.cs -c Release --
dotnet fsi --exec bayesian/samples/Replication/Replication.fsx
```

Without arguments, each program checks the files in [bundle](bundle/). It fits both studies again from their rows,
compares the results with the records, and checks that the saved draws belong to them. It ends with `Verified.` and exit
code 0, or with what is wrong, `Not verified.` and exit code 1.

For each study, the report says whether the rows fill the grid that the plan asks for, or that the plan has no grid. It
names the files with the rows and the draws, and says how each method ended and whether the sampler passed its check. It
then gives the estimates below, each reason to hold back a change, the number of differences between the two plans and the
reason to treat the studies as independent.

| Study | Method | Log odds ratio | 95% interval |
| --- | --- | ---: | --- |
| Original | Wald | 1.239 | −0.452 to 2.930 |
| Original | NUTS | 0.898 | −0.597 to 2.467 |
| Replication | Wald | 1.136 | 0.345 to 1.927 |
| Replication | NUTS | 1.016 | 0.266 to 1.785 |
| Change | Wald | −0.103 | −1.970 to 1.764 |
| Change | NUTS | 0.118 | −1.624 to 1.809 |

The estimate compares the odds of success in group B with those in group A at age 12. The change is the replication
minus the original. Both intervals of the change contain zero, and both are wide. The two studies are too small to show
that the effects are equal.

`Verified.` says that the files belong together and that the calculations can be repeated. It does not say that the
studies agree, or that the plan was a good one.

## Make your own files

Choose a new folder. The programs refuse to overwrite a file.

```shell
dotnet run --file bayesian/samples/Replication/Replication.cs -c Release -- original study
dotnet fsi --exec bayesian/samples/Replication/Replication.fsx replicate study
dotnet run --file bayesian/samples/Replication/Replication.cs -c Release -- verify study
```

To go the other way, use the script for `original` and the app for `replicate`.

| File | Contents | Written by |
| --- | --- | --- |
| `study.plan.json` | The question, the sample rule and every setting of both methods | `original` |
| `original.csv`, `replication.csv` | The rows of each study, copied from the supplied files | `original`, `replicate` |
| `original.run`, `replication.run` | The outcome of each method, the seed, the expected grid and the environment | `original`, `replicate` |
| `original.posterior`, `replication.posterior` | The draws of the log odds ratio | `original`, `replicate` |

`replicate` reads the plan and the record of the first study, and never its draws. It needs the record to check that the
second study has other rows and other random numbers. Only `verify` opens both files of draws, after both fits.

## Reuse the seed by mistake

The first study has seed 4101. Give the replication the same one, in a folder that has only the first study.

```shell
dotnet run --file bayesian/samples/Replication/Replication.cs -c Release -- original reused
dotnet fsi --exec bayesian/samples/Replication/Replication.fsx replicate reused 4101
dotnet fsi --exec bayesian/samples/Replication/Replication.fsx verify reused
```

The replication is `Partial`. NUTS is blocked with `StreamOverlap` before it draws anything, because the two studies would
share random numbers. The Wald method draws none, so its estimate and its change are the same as before. The folder is still
verified, because the replay is blocked for the same reason.

## Compare results from another computer

On the computer that made the files, `verify` prints `repeated exactly`. Another processor can round the last digit in
another way, and NUTS can then give [other draws](../../Analysis-plans.md#repeat-the-draws-of-a-plan). In another
environment, the programs allow a difference of 1e-9 for the Wald method. For NUTS they allow five times the largest
simulation error of the estimate and its limits. They print the limit that they used, such as `repeated within 0.18`.

Each record names the versions of the library and of .NET, the operating system and the processor. The versions of the
packages are in [Directory.Packages.props](../../../Directory.Packages.props) and that of the SDK in
[global.json](../../../global.json).

## Share a folder

These rows are synthetic. With real data, keep the whole folder private. A record has no rows, but it has fingerprints of
them, and someone can [guess the rows of a small study](../../../site/guides/modeling/record-a-run.qmd#read-a-record)
from these. [Share a report](../PublicReports/README.md) of each record instead. The two files in [bundle](bundle/) that
end with `.report.json` are such reports.

See [how the plans work](../../Analysis-plans.md) and
[how the tests get the expected numbers](../../test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#grouped-binomial-replication).
