# Validate the command-line packages

This family uses the [shared package checks](../../eng/packages/README.md), which explain what each check does and when
it runs. From the root of a Git checkout with the release tags, run:

```shell
dotnet run --project eng/src/Axiotypic.Engineering -- check-packages commandline
```

The [package contract](PackageContract.jsonc) lists the packages, their dependencies and the graph of each consumer. The
[consumer applications](../test/PackageConsumers) use only package references and run outside the solution. The first two
run `git`, which must be in `PATH`.

| Consumer | Checks |
| --- | --- |
| Running.Tests | Lines, lines that are not kept, bytes, input, `Redact`, a failure, a missing program, a timeout, a cancellation and the terminal, with Native AOT |
| Running.FSharp.Tests | The same package from F# |
| Tools.Tests | A tool's exit codes, errors, help and cancellation, and its result as text, a table, Markdown, HTML and JSON, with Native AOT |
| Tools.FSharp.Tests | The same tool in F# |

Native AOT needs the [C compiler and libraries](https://learn.microsoft.com/dotnet/core/deploying/native-aot/#prerequisites)
for your platform.
