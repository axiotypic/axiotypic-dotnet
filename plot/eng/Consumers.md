# Standalone clients for text, pictures and figures

Measured on Windows x64 with SDK 11.0.101, runtime 11.0.1 and Node.js 26.13.1, December 27, 2026.
Sizes in MB include the runtime and exclude symbols. Files are uncompressed. The empty C# program writes one
line and references no packages. Compare each column with the first row, as the runtime size varies by column.

| Program | Ordinary | Trimmed | Native AOT | Browser |
| --- | ---: | ---: | ---: | ---: |
| Empty C# program | 87.2 | 21.6 | 0.9 | 6.9 |
| Typography label | 89.3 | 22.9 | 2.8 | 8.2 |
| Drawing rectangle | 87.3 | 22.3 | 1.7 | 7.6 |
| Drawing with text | 89.4 | 23.5 | 3.3 | 8.8 |
| C# figure with an explicit Noto Sans style | 92.4 | 23.6 | 3.8 | 8.9 |
| F# figure with the default DejaVu Sans style | 94.8 | 24.3 | 4.0 | 9.4 |

Run the [package checks](../../eng/packages/README.md) from the repository root to repeat the comparison.

```shell
dotnet run --project eng/src/Axiotypic.Engineering -- check-family typography
dotnet run --project eng/src/Axiotypic.Engineering -- check-family drawing
dotnet run --project eng/src/Axiotypic.Engineering -- check-family plot
```

Every program uses invariant globalization. Both C# and F# run on the browser CoreCLR runtime in Node.js with
native rebuilding off. The checker compares the complete output with the ordinary program, including all SVG paths.
The label prints its advance. The C# figure checks the linked assemblies for the unused default font. The separate
SharpAstro compatibility program checks the ordinary build only.

The contracts list the full dependency graphs for the programs. In particular the rectangle uses no Typography
package and the label uses no Drawing package. The archive check accepts only the named managed library, XML,
package metadata, README and any declared notices or license. Adding a native file fails that check.
