# A documentation site for Axiotypic

**Accepted on 23 December 2026.** Publish one public site for every library. Write the guides and method pages in
[Quarto](https://quarto.org/), generate the API reference with [docfx](https://dotnet.github.io/docfx/), and host
both on Azure Static Web Apps with a preview for each documentation pull request. Cite the original source of every
numerical, statistical and modeling method from one checked bibliography.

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
validation. They compare Numerics with NumPy, SciPy, pandas, mpmath and NIST.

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

Package READMEs stay in place because NuGet shows them. Shorten the longest, such as those of
[Numerics](../numerics/src/Axiotypic.Numerics/README.md) and [Bayesian](../bayesian/src/Axiotypic.Bayesian/README.md),
to an introduction and links once their content is on the site. The plans and proposals in `docs/` stay in the
repository and are not published on the site.

Version 0.22.0 and earlier have no package for Bayesian. Say so in a notice on each of its pages.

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
[the code](../numerics/src/Axiotypic.Numerics/Statistics/ShapiroWilkTest.cs) follows.

Read the part of a work that you cite. If you cannot get the work, you can still cite it in two cases:

- **The source code names it.** Add a note to the page with the title "Citation not checked". Say what nobody has checked.
- **A work that you have read refers to it.** Name both works in the text, so that the reader can see which one you read.

Paraphrase each source and write the equations in our own notation. Do not copy figures or passages.

### Links between methods and APIs

A method page lists the APIs it documents in its front matter:

```yaml
title: Shapiro–Wilk test
apis:
  - Axiotypic.Numerics.Statistics.ShapiroWilkTest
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
| F# units of measure are lost. The XML file counts a unit as a type parameter and the compiled method does not, so docfx also drops the text without a warning | Functions in Numerics.FSharp and Values.FSharp | Correct the IDs in the XML file before docfx reads it, and fail if any text is still lost |
| [Extension blocks are not documented](https://github.com/dotnet/docfx/issues/11010) | Formula operators in [SeriesFormula.cs](../numerics/src/Axiotypic.Modeling/SeriesFormula.cs) | Document the operators in the Modeling guide |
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
| Crossref metadata | Weekly | A DOI whose title, authors or year differ from the entry |
| External links | Weekly | Links that no longer resolve |

The bibliography check can convert the file to JSON with `quarto pandoc`, so it needs no BibTeX parser. Weekly checks
use the network and must not block a pull request. No check can confirm that a source supports a claim. That is for
the reviewer.

`pnpm lint` checks the spelling and the Markdown of `.qmd` files.

## Hosting

Use one Azure Static Web App on the Standard plan.

| | Free | Standard |
| --- | --- | --- |
| Preview environments | 3 | 10 |
| Storage for one environment | 250 MB | 500 MB |
| Files | 15,000 | 15,000 |
| Bandwidth included each month | 100 GB, no overage | 100 GB, then charged |
| Service level agreement | None | Yes |

The figures come from the [plans](https://learn.microsoft.com/en-us/azure/static-web-apps/plans) and
[quotas](https://learn.microsoft.com/en-us/azure/static-web-apps/quotas) pages in December 2026. Microsoft describes
Free as for personal projects. Three previews would also run out when several documentation pull requests are open. The
lowest US dollar list price for Standard was $9 a month for an app, and some regions cost more.

The prototype has about 600 files and takes 52 MB. It documents three libraries, and docfx writes one page for each
type. The published C# libraries have roughly 500 public types, so the whole site should fit well within both limits.

### Environments

| Environment | Source | Address |
| --- | --- | --- |
| Production | A final release tag | The custom domain |
| `next` | Each push to `main` that changes the site or a library | A stable preview address |
| Pull request | A pull request that changes `site/`, or has the `docs-preview` label | A temporary address, posted on the pull request |

- **Production matches the packages.** Deploy it after `publish.yml` has pushed a final release. A pre-release does not
  replace it. The [versioning policy](versioning.md) supports only the latest release, so the site needs one version.
- **`next` shows unreleased work.** A banner on `next` and on previews says that the content is not released.
- **Previews are public.** [Anyone with the address can open one](https://learn.microsoft.com/en-us/azure/static-web-apps/review-publish-pull-requests#limitations).
  Send `X-Robots-Tag: noindex` from `next` and from previews to keep them out of search results.
- **Previews are limited.** `next` uses one of the ten environments. Closing a pull request deletes its preview. The
  label lets a change to XML comments have a preview without giving one to every code change.
- **Previews do not use the custom domain.** Links inside the site must be relative.

### Deployment

Add a `site.yml` workflow with separate jobs.

1. **Build.** Compile the libraries, run docfx and Quarto, run the checks and upload the site as an artifact. This job
   runs code from the pull request, so it has read-only permissions and no secrets.
2. **Deploy.** Download the artifact and upload it to Azure with the build step skipped. This job does not check out or
   run code from the pull request. Only this job has the deployment token.
3. **Close.** Delete the preview when its pull request closes.

Pull requests from forks run the build job only, because GitHub does not give them secrets. Reviewers can download the
artifact. Do not use `pull_request_target` to work around this, because it would expose the token to untrusted code.

Two security points need a decision when we add the workflow:

- The [deployment action](https://github.com/Azure/static-web-apps-deploy) runs a container image with the tag
  `stable`. Pinning the action to a commit, as this repository requires, does not pin that image. The separate deploy
  job limits what a changed image could reach.
- The deployment token belongs to the whole app, so a workflow that can deploy a preview can also deploy to production.
  If that is too broad, use a second app for `next` and previews, at the cost of a second plan.

The Azure resource and the token are set up outside this repository. Store the token as a GitHub secret. Do not commit
subscription, tenant or resource identifiers.

## Making the libraries citable

Researchers who use the libraries should be able to cite them. Add a `CITATION.cff` file and archive each final release
on Zenodo, which gives it a DOI. Show the citation on the site's home page.

A PDF of the method pages would also be useful. The first trial of Quarto's Typst output did not compile, so treat
the PDF as later work and not as part of the first release.

## Work plan

Each step is one or more pull requests.

1. **Prototype.** Build the site locally with two method areas, Optimization and Bayesian model comparison, and the API
   reference for Numerics, Numerics.FSharp and Bayesian. Add the bibliography, the links in both directions and the
   checks that run on every build.
2. **Hosting.** Create the Azure app, add the workflow, and test a pull request preview, `next` and production. Connect
   the custom domain last.
3. **Citation audit.** Work through one area at a time, checking each citation against the source. Start with
   Regression and Bayesian, then hypothesis tests and distributions, then the other Numerics topics.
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

Two are [still open](https://github.com/axiotypic/axiotypic-dotnet/issues/47):

| Decision | Recommendation |
| --- | --- |
| Custom domain | Choose it before the first public release, so that links do not change |
| One app or two | One, unless the shared deployment token is unacceptable |
