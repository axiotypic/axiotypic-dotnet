# Count the lines in a file

The `count` command prints the number of lines and returns exit code 0 for a nonempty file. An empty file prints
`0` and returns 1. A missing argument returns 2. If the file does not exist, the command prints an error and
returns 3. Add `--trace` to see a stack trace for an unexpected error.

## Run the sample

From the repository root, run [CountLines.cs](CountLines.cs) or [CountLines.fsx](CountLines.fsx)
with the .NET SDK. Both commands build the local libraries as needed.

```shell
dotnet run --file commandline/samples/CountLines/CountLines.cs -c Release -- count README.md
dotnet fsi commandline/samples/CountLines/CountLines.fsx count README.md
```

On macOS and Linux, you can also run `./commandline/samples/CountLines/CountLines.cs count README.md`
or `./commandline/samples/CountLines/CountLines.fsx count README.md` directly.
