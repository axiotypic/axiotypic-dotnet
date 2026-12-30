# A documentation site for Axiotypic

**Accepted on 23 December 2026.** Publish one public site for every library. Write the guides and method pages in
[Quarto](https://quarto.org/), generate the API reference with [docfx](https://dotnet.github.io/docfx/), and host
both on GitHub Pages. Cite the original source of every numerical, statistical and modeling method from one checked
bibliography.

The plan first chose Azure Static Web Apps. On 27 December 2026 we chose GitHub Pages [for now](#hosting).

The [website issue](https://github.com/axiotypic/axiotypic-dotnet/issues/42) shows what is built.

## What the site must do

- Take a reader from an API to an account of its method, and from there to the original paper.
- Say which algorithm a method implements, where it departs from the source and how it was validated.
- Cite the section, equation or algorithm in a source, not only the paper.
- Fail its build when a citation, cross-reference or API link is broken.
- Match the released packages, and let reviewers read a change before it merges.

## Where we start

The repository has substantial guides in Markdown, but few of them lead to a source.

- The repository cites 20 distinct DOIs. Only three appear in XML documentation comments. The others are in internal
  comments, which API readers never see, or in a few Markdown pages.
- None of the topic guides in `numerics/`, such as [Optimization](../numerics/Optimization.md), links to a DOI.
- In a keyword search of `numerics/src` and `bayesian/src`, 37 of the 47 C# files whose comments name a well-known
  method had no link to a source. The search is rough, but it shows the size of the audit.
- No Markdown page uses mathematical notation.

The [reference values](../numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/README.md) are a strong start on
validation. They compare Numerics, DataFrames and Statistics with NumPy, SciPy, pandas, mpmath and NIST.

## Why Quarto and docfx

| Tool | Provides | Does not provide |
| --- | --- | --- |
| Quarto | [Citations with locators and CSL styles](https://quarto.org/docs/authoring/citations.html), numbered equations, cross-references, search | A .NET API reference |
| docfx | API pages from assemblies and XML comments, source links, a map of API names to pages | A bibliography or citation syntax |

Quarto is already part of our research toolchain, so authors can use the same bibliography files, citation syntax and
Zotero exports for papers and documentation.

We also considered docfx alone, with a generated bibliography. It gives one search and one navigation, but we would
have to write and maintain the citation support. MyST has native citations but
[no CSL styles yet](https://github.com/jupyter-book/mystmd/issues/3133).

The cost of this choice is two tools, two search indexes and links that cross between them. The
[link checks](#links-between-methods-and-apis) keep the two halves connected.

## Structure of the site

| Path | Content | Built by |
| --- | --- | --- |
| `/` | Introduction, installation and a list of libraries | Quarto |
| `/guides/` | Task-based guides for each family, in C# and F# | Quarto |
| `/methods/` | One page for each numerical, statistical or modeling method | Quarto |
| `/references.html` | Every work cited | Quarto |
| `/api/` | API reference | docfx |

Keep the sources together in a new `site/` directory:

```text
site/
  _quarto.yml
  references.bib
  references.qmd
  guides/<family>/
  methods/<area>/
  api/docfx.json
  staticwebapp.config.json
```

Use a Quarto book, not a plain Quarto website. In a trial with Quarto 1.11.10, a book resolved a reference to an
equation in another chapter and a website did not. A book is
[a website with chapter numbers](https://quarto.org/docs/books/), so it keeps the navigation and search.

Package READMEs stay in place because NuGet shows them. Shorten the longest, such as that of
[Statistics](../numerics/src/Axiotypic.Statistics/README.md), to an introduction and links once their content is on the
site. The [Bayesian README](../bayesian/src/Axiotypic.Statistics.Bayesian/README.md) links to guides beside the family.
The plans and proposals in `docs/` stay in the repository and are not published on the site.

Version 0.22.0 and earlier have no package for Bayesian, and versions 0.23.0 and 0.24.0 call it `Axiotypic.Bayesian`.
Say so in a notice on each of its pages.

## Citing sources

### One bibliography

`site/references.bib` holds every work once. Each entry has a DOI or, where none exists, a stable URL. Keys take the
first author and year, such as `hoffman2014`, with a letter to separate duplicates. Authors can maintain entries by
hand or export them from Zotero.

Guides and method pages use Quarto's citation syntax, with a locator wherever the source allows one:

```markdown
Doubling and recursive stopping follow @hoffman2014 [Algorithm 3].
```

In the trial, each citation linked to its entry on the shared references page. Quarto also wrote the cited works into
each chapter but hid them. Show them with a stylesheet rule, so that each method page ends with its own references.

### XML documentation comments

A public API that implements a published method names its source in `<remarks>`, with a full link:

```xml
<remarks>
See <see href="https://doi.org/10.1007/s11222-016-9696-4">Vehtari, Gelman and Gabry (2017)</see>.
</remarks>
```

The link works in an IDE and in the API reference without the site. Citation keys do not belong in XML comments,
because an IDE would show them as plain text.

### Method pages

Each method page has the same sections.

| Section | Content |
| --- | --- |
| Definition | The quantity or problem, in mathematical notation, with its assumptions |
| Algorithm | What the code does, with a citation and locator for each step taken from a source |
| Departures | Each difference from the source and the reason for it if known, or a statement that there is none |
| Accuracy and limits | Valid inputs, known failures and expected error |
| Validation | The reference implementation or published values, with versions and tolerances |
| References | Generated from the citations on the page |

Label the role of each source. The paper that introduced a method is often not the one that describes the algorithm we
implement, and neither need be the source of the test values. For example, a page on the Shapiro–Wilk test would cite
the original test and, separately, the Royston approximation that
[the code](../numerics/src/Axiotypic.Statistics/ShapiroWilkTest.cs) follows.

Read the part of a work that you cite. If you cannot get the work, you can still cite it in two cases:

- **The source code names it.** Add a note to the page with the title "Citation not checked". Say what nobody has checked.
- **A work that you have read refers to it.** Name both works in the text, so that the reader can see which one you read.

Paraphrase each source and write the equations in our own notation. Do not copy figures or passages.

### Links between methods and APIs

A method page lists the APIs it documents in its front matter:

```yaml
title: Shapiro–Wilk test
apis:
  - Axiotypic.Statistics.ShapiroWilkTest
```

A script reads these lists and the `xrefmap.yml` file that docfx generates. It adds API links to each method page and
writes [docfx overwrite files](https://github.com/dotnet/docfx/blob/main/docs/tutorial/intro_overwrite_files.md) that
link each API page back to its method. One list then maintains both directions.

## API reference

Generate the reference from Release assemblies and their XML files. This avoids a second compilation inside docfx and
is the approach docfx [recommends for F# projects](https://github.com/dotnet/docfx/blob/main/docs/docs/dotnet-api-docs.md).
Pin docfx in `dotnet-tools.json` and treat its warnings as errors. docfx exits with code 0 after a broken reference, so
the build script must search its output.

| Limit in docfx | Effect here | Response |
| --- | --- | --- |
| [F# appears in C# syntax](https://github.com/dotnet/docfx/issues/8375) | Four F# libraries, including the `bayes` computation expression | Document F# use in the guides |
| F# units of measure are lost. The XML file counts a unit as a type parameter and the compiled method does not, so docfx also drops the text without a warning | Functions in DataFrames.FSharp, Statistics.FSharp and Values.FSharp | Correct the IDs in the XML file before docfx reads it, and fail if any text is still lost |
| [Extension blocks are not documented](https://github.com/dotnet/docfx/issues/11010) | Formula operators in [SeriesFormula.cs](../numerics/src/Axiotypic.Statistics.Modeling/Formulas/SeriesFormula.cs) | Document the operators in [a Modeling guide](../site/guides/modeling/write-a-formula.qmd#operators-over-series) |
| [Unions have no special display](https://github.com/dotnet/docfx/pull/11224) | Outcome types that callers declare | Explain the pattern in the Outcomes guide |

## Examples and computed output

Keep C# and F# examples in files that CI compiles, and include them in pages. CI already runs several F# scripts in
`docs/` this way. Prose fragments that cannot compile alone are marked as such.

Start with no executable cells in Quarto pages. If a page later needs a figure or table computed in Python or R, commit
its results with Quarto's [freeze](https://quarto.org/docs/projects/code-execution.html#freeze) feature and pin the
Python environment with uv. The .NET build and tests must not need Quarto, Python or R.

## Checks

Quarto does not fail on a broken reference. In the trial, an unknown citation, an unresolved equation and a missing page
each produced a warning, and `quarto render` still exited with code 0. The JSON log recorded the citation warning at
the level `INFO`, so a check cannot rely on levels. The build script must search the log text for warnings and fail
if it finds any.

| Check | When | Fails on |
| --- | --- | --- |
| Quarto log | Every site build | Unknown citation keys, unresolved cross-references, missing pages |
| docfx warnings | Every site build | Broken `cref` values and API links |
| Bibliography | Every site build | An entry with no DOI or URL, a duplicate DOI, or a DOI in source code or Markdown that has no entry |
| Method coverage | Every site build | An API named in front matter that does not exist |
| Links inside the site | Every site build | A link or image whose file does not exist. Quarto does not report a missing HTML page |
| Crossref or DataCite metadata | Weekly | A DOI that does not exist, or whose title, authors or year differ from the entry |
| External links | Weekly | Links that no longer resolve |

The bibliography check can convert the file to JSON with `quarto pandoc`, so it needs no BibTeX parser. Weekly checks
use the network and must not block a pull request. No check can confirm that a source supports a claim. That is for
the reviewer.

`pnpm lint` checks the spelling and the Markdown of `.qmd` files.

## Hosting

Use GitHub Pages for now. It is free for a public repository, and it needs no other account and no stored token.

| | [Limit of GitHub Pages](https://docs.github.com/en/pages/getting-started-with-github-pages/github-pages-limits) | The site in December 2026 |
| --- | --- | --- |
| Size | 1 GB | 55 MB in 656 files, for three libraries |
| Bandwidth each month | 100 GB, a soft limit | Not known yet |
| Time to deploy | 10 minutes | Not known yet |

docfx writes one page for each type. The published C# libraries have roughly 500 public types, so the whole site
should fit well within the limit on size.

### What the site shows

GitHub Pages gives a repository one site, so the site shows the `main` branch. A push to `main` publishes it at
`https://axiotypic.github.io/axiotypic-dotnet/`. After several quick pushes, only the newest one waits its turn.

- **The site can be ahead of the packages.** Every method page and API page says so, with a banner.
- **Search engines leave it out.** It shows unreleased work, and its address will change if we choose a domain. GitHub
  Pages cannot send an `X-Robots-Tag` header, so the build adds a `robots` tag to each page.
- **A pull request has no preview.** The build still checks it. To read a change, [build the site](../site/README.md).
- **Links inside the site must be relative.** The site is not at the root of its server.

### Deployment

The [workflow](../.github/workflows/site.yml) has two jobs.

1. **Build.** Compile the libraries, run docfx and Quarto, and run the checks. This job runs code from the pull request,
   so it has read-only permissions and no secrets. On `main` it also keeps the site as an artifact.
2. **Deploy.** Publish the artifact. This job runs only on `main`, and it does not check out or run code from the
   repository. Only this job has permission to publish.

An administrator turns GitHub Pages on once: in the repository's settings, under Pages, set the source to GitHub
Actions. Until then the deploy job fails.

### When to change the hosting

Return to this choice before the site has readers who depend on it matching a release. That needs a site for the latest
release beside the one for `main`. The [versioning policy](versioning.md) supports only the latest release, so one
version is enough.

- **On GitHub Pages,** build both and publish them together, with `main` in a directory of its own.
- **On Azure Static Web Apps,** publish them as separate environments. A pull request can then have a preview too. The
  Standard plan has 10 preview environments. Its lowest list price in December 2026 was $9 a month for an app.

## Making the libraries citable

Researchers who use the libraries should be able to cite them. Add a `CITATION.cff` file and archive each final release
on Zenodo, which gives it a DOI. Show the citation on the site's home page.

A PDF of the method pages would also be useful. The first trial of Quarto's Typst output did not compile, so treat
the PDF as later work and not as part of the first release.

## Work plan

Each step is one or more pull requests.

1. **Prototype.** Build the site locally with two method areas, Optimization and Bayesian model comparison, and the API
   reference for Numerics, DataFrames, Statistics, their F# packages and Bayesian. Add the bibliography, the links in
   both directions and the checks that run on every build.
2. **Hosting.** Publish `main` on GitHub Pages. Later, publish the latest release beside it and connect a domain.
3. **Citation audit.** Work through one area at a time, checking each citation against the source. Start with
   Regression and Bayesian, then hypothesis tests and distributions, then the topics of Numerics.
4. **Guides.** Move the topic guides and long READMEs to the site, one family at a time.
5. **Citable releases.** Add `CITATION.cff` and Zenodo, then revisit the PDF.

The citation audit is the largest step. It can start as soon as the prototype fixes the format.

The prototype succeeds when:

- docfx documents the .NET 11 assemblies without errors, including the F# library;
- a reader can follow links from an API to its method page, to the source, and back;
- a deliberate error in a citation, a cross-reference and an API name each fail the build;
- the whole site builds from a clean checkout with pinned tools.

If docfx cannot document the assemblies well enough, reconsider the API reference and keep Quarto for the rest.

## Decisions

Two choices were accepted with this plan:

- **Citation style.** Use author and date, Quarto's default. Readers can then recognize a source in the text.
- **Unpublished libraries.** Include them, with a notice.

One was [made for now](https://github.com/axiotypic/axiotypic-dotnet/issues/47):

- **Hosting.** Use GitHub Pages at its default address. Choose a domain before the first public release of the site, so
  that links do not change after it.
