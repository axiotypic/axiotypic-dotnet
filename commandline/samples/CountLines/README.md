# Count the lines in a file

Both versions of `count` read one line at a time and print a 64-bit count. The exit code is 0 for a nonempty file,
1 for an empty file, 2 for a missing argument and 3 if the file does not exist. Add `--trace` to see a stack trace
for an unexpected error.

## Run the sample

From the repository root, run [CountLines.cs](CountLines.cs) or [CountLines.fsx](CountLines.fsx)
with the .NET SDK. Both commands build the local libraries as needed.

```shell
dotnet run --file commandline/samples/CountLines/CountLines.cs -c Release -- count README.md
dotnet fsi commandline/samples/CountLines/CountLines.fsx count README.md
```

On macOS and Linux, you can also run `./commandline/samples/CountLines/CountLines.cs count README.md`
or `./commandline/samples/CountLines/CountLines.fsx count README.md` directly.
