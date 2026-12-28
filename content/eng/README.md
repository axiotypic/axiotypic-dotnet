# Validate the content package

This family uses the [shared package checks](../../eng/packages/README.md), which explain what each check does and when
it runs. From the root of a Git checkout with the release tags, run:

```shell
dotnet run --project eng/src/Axiotypic.Engineering -- check-family content
```

The [package contract](PackageContract.jsonc) says that the package depends on nothing. The
[consumer](../test/PackageConsumers/Writing.Tests/Program.cs) writes a heading, a line, a value, a table and a value
with a formatter. It runs as an ordinary, a trimmed and a Native AOT program, and in the browser runtime. It also writes
Markdown and a complete HTML page, each with an image. Outside the browser it writes for a terminal too, and saves a
figure as a page. A second build of it puts a number in the text of a block, which must not compile.
