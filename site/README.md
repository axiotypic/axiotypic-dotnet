# Documentation site

This directory holds the sources of the documentation site. The [plan](../docs/documentation-site.md) describes its
design. The site has two halves. [Quarto](https://quarto.org/) builds the guides, the method pages and the bibliography,
and [docfx](https://dotnet.github.io/docfx/) builds the API reference in `/api/`.

Build the site from the root of the repository:

```shell
dotnet run --file site/Build.cs
```

The script writes the site to `artifacts/site`. It uses the version of docfx that `dotnet-tools.json` pins. The first
time, it downloads the version of Quarto that `QuartoRelease.cs` pins, checks its SHA-256 checksum and keeps it in
`artifacts/tools`. It does not use a copy of Quarto that you installed.

To read the site, serve that directory over HTTP. The search and the sidebar do not work when a browser opens the files
directly.

```shell
dotnet docfx serve artifacts/site
```

Then open `http://localhost:8080/`.

## Publish the site

Each push to `main` publishes the site on GitHub Pages, at `https://axiotypic.github.io/axiotypic-dotnet/`. The
[plan](../docs/documentation-site.md#hosting) gives the reasons and the one setting that it needs.

Every page says that the site describes `main`, and asks search engines to leave it out. The banners are in `_quarto.yml`,
`api/docfx.json` and `api/index.md`. `Build.cs` adds the tag for search engines.

## What fails the build

docfx and Quarto both exit with code 0 when a link or a reference is broken, so the script searches their output. The
build fails when:

- docfx reports a warning or an error, such as an unknown API name in a page
- docfx leaves out a documented member of an F# library, or its summary
- a comment in an F# library describes a parameter twice, so that docfx would drop the later text
- a comment has text of its own after `<inheritdoc>`, so that docfx would drop that text
- a comment refers to a name in our libraries that does not exist
- Quarto reports a warning or an error, such as an unknown citation key, equation or section
- a page has no title, has an empty list of APIs, or is not a chapter in `_quarto.yml`
- two pages give the same label to an equation, section, figure or table, or a shortcode such as `{{< include >}}` is
  not closed
- a work in `references.bib` has no DOI and no URL, or two works have the same key or DOI
- a source file, script or page in the repository, outside `eng/`, contains a DOI that is not in `references.bib`
- a method page lists an API that is not in the API reference, or whose page cannot link back
- a link or an image in the finished site points to a file in the site that does not exist

The last check does not look at the part of a link after `#`. A [weekly run](#weekly-checks) checks links to other sites.

The C# compiler checks the names in comments, but the F# compiler does not. docfx shows an unknown name as plain text,
without a warning. The check does not cover names from .NET or from other packages.

The script allows three things:

- **Internal types.** Some comments on public types name internal ones, which have no page. `Build.cs` lists them.
- **Inherited parameters.** docfx reports a duplicate when a method documents a parameter and also inherits its text with
  `<inheritdoc>`. It keeps the first text, so `<inheritdoc>` must come last. The C# compiler rejects a real duplicate.
- **Links to method pages.** docfx does not know the pages that Quarto builds, so it reports each link to one. The check
  of the finished site covers these links.

## Weekly checks

A [workflow](../.github/workflows/site-links.yml) runs two checks each Monday. They need other servers, so they are not
part of the build and never run on a pull request. You can start the workflow by hand on GitHub, or run the checks
yourself:

```shell
dotnet run --file site/CheckWeb.cs
```

- **Links to other sites.** The script asks for each address in the pages, the settings and the README files of this
  directory, and in the entries of `references.bib`. It looks for links to files on `main` in the checkout instead. It
  leaves out the part of a link after `#`, and the links in the comments of source files.
- **Works with a DOI.** The script reads the record of each DOI in `references.bib` from Crossref or, if Crossref has
  none, from DataCite. It compares the title, the year and the authors.

The report is in the log and in the summary of the run. It has two kinds of result:

- **Failed** means that something is certainly wrong, and it fails the run. A page does not exist (404 or 410), or the
  name of its server does not. A DOI does not exist, or its record gives another title, year or author.
- **Uncertain** means that the script could not find out. Some publishers refuse programs (403), and a server can be busy
  or slow. A record can lack a detail, or belong to an agency other than those two. These results do not fail the run,
  but look at one that returns each week.

The script pauses for a second between requests to the same server. After a fault that can pass, it tries up to three
more times. It gives up on a server when three requests in a row fail like that, or when the server asks for a pause of
more than a minute.

The comparison ignores case, accents, punctuation, Greek letters and markup. It accepts the year online, the year in
print or the year of any version of a preprint. For each person it compares the family name and the first initial.

A server can send an old address to an unrelated page, or say "not found" without the status 404. The script cannot tell,
so such a link passes.

Records contain mistakes too. If the record is wrong and the entry is right, copy the line from the report into
`accepted` in `CheckWeb.cs`. The report then lists it without failing, until the entry or the record changes.

## Add a method page

1. Write `methods/<area>/<method>.qmd` with the sections that the
   [plan](../docs/documentation-site.md#method-pages) lists, and add it to `_quarto.yml`.
2. List the APIs in the front matter, by the name that docfx gives them. The names are the `uid` values in
   `artifacts/site/api/xrefmap.yml`. The script links the page to each API and each API to the page. An enum member or
   a group of overloads, whose name ends in `*`, has no place for the link back, so list the type or one overload.
3. Add each new work to `references.bib`. Copy the details from the publisher or from Crossref, not from memory.
4. Write a numbered equation on one line, as in `$$ y = x $$ {#eq-name}`. The Markdown lint reads the longer form as an
   equation that never ends and then skips the rest of the page.

## Add a guide

A guide shows how to do one task with a library. A method page explains the statistics instead.

1. Write the example as a sample in `<family>/samples/<Sample>/`, in C# and F#, with the output of both in
   `<Sample>.txt`. A test project such as
   [Axiotypic.Measurements.Samples.Tests](../measurements/test/Axiotypic.Measurements.Samples.Tests/GuideSampleTests.cs)
   builds and runs both programs, and compares what they print with that file.
2. Write `guides/<family>/<task>.qmd` with a `title` and a `description`, and add it to `_quarto.yml`. Include the
   programs and their output with `{{< include >}}`, as [this page](guides/measurements/define-variables.qmd) does. Say
   in the text when a code block cannot compile alone. Do not end a heading with "F#", because Quarto drops the `#`.
3. Do not list APIs in the front matter. The script would label the link from the API page "Method".
4. If the library has no package, show a notice, as the
   [model comparison](methods/bayesian-model-comparison/_package.qmd) pages do.
5. When you move text from a README, delete it there and link to the page. A package README needs full addresses, because
   NuGet shows it. Then search the repository for links to the headings that you moved, and correct them.

## Add a library

1. Add its project to the list in `Build.cs`. If it is an F# library, add its name to the F# list too.
2. Add its assembly to `api/docfx.json`. If it has no package, or if it is an F# library, add a notice there.
3. Add it to the tables in `index.qmd` and `api/index.md`, and correct the number of libraries in `api/index.md`.
