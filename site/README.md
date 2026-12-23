# Documentation site

This directory holds the sources of the documentation site. The [plan](../docs/documentation-site.md) describes its
design. So far it builds the API reference.

Build the site from the root of the repository:

```shell
dotnet run --file site/Build.cs
```

The script compiles the libraries, runs the version of [docfx](https://dotnet.github.io/docfx/) that
`dotnet-tools.json` pins, and writes the site to `artifacts/site`. To read it, serve that directory over HTTP. The search
and the sidebar do not work when a browser opens the files directly.

```shell
dotnet docfx serve artifacts/site
```

Then open `http://localhost:8080/api/`.

## What fails the build

docfx exits with code 0 when a link or a reference is broken, so the script searches its output. The build fails when:

- docfx reports a warning or an error, such as an unknown API name in a page
- docfx leaves out the documentation of a member of an F# library

One warning is allowed. docfx reports a duplicate parameter when `<inheritdoc>` supplies text for a parameter that the
method already documents. It keeps the method's own text, and the C# compiler rejects real duplicates.

## Add a library

1. Add its project to the list in `Build.cs`. If it is an F# library, add its name to the F# list too.
2. Add its assembly to `api/docfx.json`. If it has no package, or if it is an F# library, add a notice there.
3. Add it to the table in `api/index.md`.
