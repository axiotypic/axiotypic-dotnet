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
- docfx leaves out a documented member of an F# library, or its summary
- a comment refers to a name in our libraries that does not exist

The C# compiler checks the names in comments, but the F# compiler does not. docfx shows an unknown name as plain text,
without a warning. The check does not cover names from .NET or from other packages.

A few exceptions are listed by name in the scripts:

- **Internal types.** Some comments on public types name internal ones, which have no page. `Build.cs` lists them.
- **Inherited parameters.** `LevenbergMarquardt.Minimize` documents four parameters and also inherits their text with
  `<inheritdoc>`, so docfx reports each as a duplicate. `ApiReference.cs` allows each of the four once.

## Add a library

1. Add its project to the list in `Build.cs`. If it is an F# library, add its name to the F# list too.
2. Add its assembly to `api/docfx.json`. If it has no package, or if it is an F# library, add a notice there.
3. Add it to the table in `api/index.md`.
