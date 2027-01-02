# Develop the libraries

This page covers the layout of the repository, the checks that CI runs and the tasks that come up less often. The
[contributor guide](../CONTRIBUTING.md) covers what every change needs, such as how to build, test and lint.

## Layout of a family

```text
<family>/
  src/<project>/
  test/<project>.Tests/
  benchmarks/<project>.Benchmarks/
  samples/<sample>/
  <family>.slnf
```

- **Build properties.** Every project takes the root `Directory.Build.props`, including the shared version. A family
  that needs settings of its own adds a `Directory.Build.props` that imports the root one with `GetPathOfFileAbove`.
  It never sets a version.
- **Target frameworks.** Libraries target `$(LibraryTargetFrameworks)` by default. Source generators and analyzers target
  `netstandard2.0`. Generators link the code they share from `eng/generators`.
- **Libraries in the browser.** The build fails if a C# library calls a .NET API that is marked as not working in a browser
  (CA1416). A library that cannot run there sets `CheckBrowserCalls` to `false` in its project, with a comment that says
  why. The build [misses some calls](../eng/packages/README.md#programs-for-the-browser), so it does not prove that a
  library works in a browser.
- **Tests.** Projects named `*.Tests` are test projects. `Directory.Build.targets` sets them up with xUnit v3
  on Microsoft.Testing.Platform.
- **Benchmarks.** Optional `*.Benchmarks` projects use BenchmarkDotNet. CI builds them without running them.
- **Samples.** Give each example a folder with a short name, such as [QuickStart](../bayesian/samples/QuickStart/).
  Keep the C# file-based app, F# script and README together. A test project runs the samples, so CI does too.
  Each family's `samples/Directory.Build.props` imports [Samples.props](../eng/samples/Samples.props) to keep
  the apps out of packages. The F# scripts load the family's [Build.fsx](../numerics/samples/Build.fsx) first.
  It calls the [shared helper](../eng/samples/Sample.fs) to publish the local library and its dependencies into
  `samples/bin`. A separate [References.fsx](../numerics/samples/References.fsx) loads the assemblies once they
  exist. The [sample tests](../eng/samples/SampleTests.targets) put the libraries beside the scripts at build
  time, so running the tests needs no source tree.
- **Larger samples.** An app that brings several families together goes in the root [samples](../samples/) folder, with
  `src` and `test` folders of its own, such as [Study Designer](../samples/StudyDesigner/). Keep its logic in a project
  that runs on every operating system, and add that project and its tests to `Axiotypic.slnx`. Leave out a project that
  needs one operating system, because CI builds the solution on several.
- **Versions and releases.** All families share one version and release together. See the
  [versioning policy](versioning.md).

## What CI checks

- **Drafts.** A draft runs lint, the Ubuntu x64 build with the code analyzers, and the tests that the change can affect.
  Workflows that start only for certain files, such as the proofs, run as usual. The other builds, the samples, the
  packages and the site wait until you mark the pull request as ready for review, and any of them can then fail.
- **Every pull request that is ready for review.** CI builds the whole solution on Ubuntu and Windows (x64 and Arm64),
  runs [the tests that the change can affect](#which-tests-a-pull-request-runs), and
  [checks spelling and lint](../CONTRIBUTING.md#check-spelling-and-lint). The code analyzers run once, on Ubuntu Arm64,
  except on the sample programs. The other builds also run F# scripts from `docs/`. The
  [site workflow](../.github/workflows/site.yml) builds the [documentation site](../site/README.md) and publishes
  nothing.
- **Samples.** Two jobs on Ubuntu x64, one for the Bayesian samples and one for the rest, publish the sample programs of
  each family that the change can affect. They run the analyzers on the C# code of the programs, and run their tests.
  The five builds compile those tests but do not run them. If the change touches the samples, a project file or the
  shared settings, [more jobs](../.github/workflows/samples.yml) on Ubuntu Arm64 run each C# and F# sample in a clean
  checkout, where it must build its own libraries. The required Ubuntu x64 check waits for the x64 build and all these
  jobs.
- **The merge queue.** GitHub repeats the required checks on a commit that holds the pull request, `main` and the pull
  requests ahead of it. This finds two changes that pass alone and fail together. A pull request that fails leaves the
  queue.
- **`main`.** The builds and lint do not run after a merge, because `main` moves to a commit that the merge queue has
  already checked. The site is built and published, and the packages that the change can affect are checked.
- **Each night, and before a release.** The [full checks](../.github/workflows/full.yml) run every test on every runner,
  including the sample tests. Seven slow test classes run on all five builds here, but only on Windows Arm64 for a pull
  request. They are [PublishedPosteriorTests](numerical-validation.md#what-the-posterior-check-does), and
  `AbilityCheckSimulationTests`, `ItemCheckSimulationTests`, `ItemFitSimulationTests`, `ItemGroupCheckSimulationTests`,
  `ItemPairCheckSimulationTests` and `PersonCheckSimulationTests` for item response models. The full checks add the
  tests that need a SQL Server, every sample in a clean checkout and the packages of every family. If a pull request
  breaks something that its own checks left out, it shows here, up to a day later.
- **Prose.** CI skips the five builds for changes confined to Markdown, `.qmd` files, `site/references.bib` and
  `cspell.config.yaml`, except for Markdown that the compiler or tests read. The engineering tests check links in package
  READMEs. Other tests run for a README only if a project links it as test data. Lint still compiles the plotting
  examples and compares the example in the root README with its sample. The site build runs once the pull request is
  ready for review.
- **Proofs.** If a pull request changes `proofs/`, the [proofs workflow](../.github/workflows/proofs.yml) checks the
  [Lean proofs](../proofs/README.md). The .NET build does not need Lean.
- **Benchmarks.** The [benchmark workflow](../.github/workflows/benchmarks.yml) times the Bayesian models and the SciPy
  cases on five runners [every week](../eng/benchmarks/README.md#the-weekly-check) and when you
  [start it by hand](../bayesian/benchmarks/PyMCComparison/README.md#run-it-on-the-github-runners). A pull request that
  changes one of these benchmarks runs a short version.
- **Names of the required checks.** A GitHub ruleset lists the checks that `main` requires by name, and a build's name
  includes its runner. If a change renames a check, an administrator must update the ruleset before it can merge.

### Which tests a pull request runs

A test project runs if the change touches one of these:

- its own directory
- the directory of a project that it references, directly or through others
- a file that any of these projects links from another directory

CI selects the projects once. All five builds get the same solution filter, which leaves out the sample tests. Those run
in jobs of their own. Each family with samples must have a `*.Samples.Tests.csproj` that names the libraries the
samples use, directly or through other projects. Add a `SampleLibrary` item for a library that the project does not
already cover.

The tests of the engineering commands always run, because they read files of every family. Every test runs if the change
touches `eng/`, or a file that no project names, such as `Directory.Packages.props` or a workflow. Files that other
checks cover do not count. These are `docs/`, `notes/`, `proofs/`, `site/`, and a family's `eng/`, `arviz-export/` and
`test/PackageConsumers/`.

[TestSelection.cs](../eng/src/Axiotypic.Engineering/TestSelection.cs) reads this from the project files. A project must
name a file outside its directory with a path that starts with `../` and uses no MSBuild property. If a test reads
Markdown, also list it in `ProseThatBuildsRead` and in the second `git diff` in [ci.yml](../.github/workflows/ci.yml).
Otherwise a change to that file alone will skip the test.

To see what CI would run for your commits, compare with the commit where your branch left `main`:

```shell
dotnet run --project eng/src/Axiotypic.Engineering -- select-tests artifacts/tests.slnf --since "$(git merge-base origin/main HEAD)"
```

## Tests that need a database server

Some tests need a server. Each of them is skipped unless a variable holds a connection string, and the skipped test names
the variable. Use a local server.

| Tests | Variable | Login and workflow |
| --- | --- | --- |
| Deployment of SQL databases, in `sql/` | `AXIOTYPIC_SQL_TESTS_CONNECTION` | May create databases. [SQL Server](../.github/workflows/sql-server.yml) |
| Load from and save to SQL Server, in `numerics/` | `AXIOTYPIC_SQL_TESTS_CONNECTION` | May connect. [SQL Server](../.github/workflows/sql-server.yml) |
| Load from and save to PostgreSQL, in `numerics/` | `AXIOTYPIC_POSTGRESQL_TESTS_CONNECTION` | May connect and create temporary tables. [PostgreSQL](../.github/workflows/postgresql.yml) |

The deployment tests also need `sqlpackage` on the path. They create databases whose names start with
`axiotypic-sql-test-` and drop each one. The import tests create only temporary tables. Each workflow shows how to start
its server in a container.

## Tests that need BridgeStan

[One project](../bayesian/test/Axiotypic.Statistics.Bayesian.Stan.Tests/) runs our sampler on log densities that Stan
calculates, and compares the draws with published ones. [BridgeStan](https://roualdes.us/bridgestan/latest/) compiles
each Stan program into a library that the tests call. The [plan for validation](numerical-validation.md#what-the-check-on-stans-densities-does)
says what the tests show. They are skipped unless the variable `AXIOTYPIC_BRIDGESTAN_TESTS_DIRECTORY` holds the full path
of the directory of BridgeStan 2.9.0.

You need Linux, `make`, `curl` and a C++ compiler. Download BridgeStan, which includes the source code of Stan:

```shell
curl --fail --location https://github.com/roualdes/bridgestan/releases/download/v2.9.0/bridgestan-2.9.0.tar.gz |
  tar --extract --gzip --directory ~
```

Then run the tests:

```shell
export AXIOTYPIC_BRIDGESTAN_TESTS_DIRECTORY=~/bridgestan-2.9.0
dotnet test --project bayesian/test/Axiotypic.Statistics.Bayesian.Stan.Tests -c Release --output Detailed --show-stdout All
```

- **The first run** downloads the Stan compiler, and the programs, data and results from posteriordb. It then compiles
  the programs. This took 3 minutes 20 seconds on four processors. Up to four compilers run at once. The files stay in
  `axiotypic-tests` in the directory of BridgeStan, so later runs skip this.
- **Time.** The tests themselves take about 43 minutes on four processors.
- **One posterior.** To run only some of them, add a filter such as `--filter-display-name "*garch*"`.
- **The workflow.** [Stan](../.github/workflows/stan.yml) runs the tests each week, when you start it by hand, and for a
  pull request that changes them. It uses one Linux Arm64 runner.

To move to another version of BridgeStan, change it in `StanPrograms.cs`, in the workflow with the checksum of the archive,
and above. The [gradients from Stan](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#gradients-from-stan)
have a version of their own, in `pyproject.toml`.

## Write a script

Write a new script in C#, and not in PowerShell. Choose between two places:

- **A task on packages or releases** is a command of
  [`eng/src/Axiotypic.Engineering`](../eng/src/Axiotypic.Engineering/Program.cs), an ordinary console project. Its commands
  share code and tests. To list them, run `dotnet run --project eng/src/Axiotypic.Engineering`. The command that
  publishes holds a secret, so the project references no packages.
- **A script that shares no code with those commands** is a
  [file-based app](https://learn.microsoft.com/dotnet/core/sdk/file-based-apps). The SDK that `global.json` names builds
  the file and runs it. The [check of the plotting examples](plotting-contracts/Check.cs) is one to copy.

Run a file-based app with this command:

```shell
dotnet run --file path/to/Script.cs -- <arguments>
```

When you write one, follow these rules:

- **Logic in a second file.** Keep the script short. Put the rest in a file that it names with `#:include`, and compile
  that file into `eng/test/Axiotypic.Engineering.Tests` to test it. The SDK then keeps the built script and rebuilds it
  when either file changes. With `#:project`, or a wildcard in `#:include`, it does more work on every run.
- **`--` before the arguments.** Without it, a script that is already built takes longer to start.
- **`#:property IsPackable=false`.** Otherwise the script gets the settings of a published library.
- **Paths.** Find the script's own directory with `AppContext.GetData("EntryPointFileDirectoryPath")`. CI changes the
  value of `[CallerFilePath]`.
- **Secrets.** Build the script in an earlier step that has no secret. Then give the secret to
  `dotnet run --no-build --file`, so that no build can read it.

The SDK builds a file-based app with the same rules as the rest of the C#, but only when it runs. The solution holds the
files that the tests compile, and not the app itself. To format the app, run `dotnet format path/to/Script.cs`.

## Validate packages

Use the .NET SDK and a checkout with release tags. The command checks one family's packages: it compares their public
APIs with a baseline release, checks their contents, and restores them from a local NuGet feed into standalone programs
that it then runs. It needs no package credentials. [Measurements](../measurements/eng/README.md) is one family that has
these checks. To add another family, follow the [guide](../eng/packages/README.md#add-a-family).

```shell
git fetch origin --tags
dotnet run --project eng/src/Axiotypic.Engineering -- check-packages measurements
```

## Update the Python reference values

The tests of Numerics, DataFrames and Statistics compare results with values recorded from NumPy, SciPy, pandas, mpmath,
R and NIST. The tests read JSON files, so building and testing need no Python or R. To add a case or move to newer
Python packages, follow the
[reference values guide](../numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/README.md). It lists what each script
writes and the uv commands to run.

## Run benchmarks

Run the Numerics benchmarks in Release mode from the repository root.
See [decimal series measurements](../numerics/benchmarks/Decimal-series.md) for the cost of decimals and boxed cells.

```shell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- --filter "*"
```

Use a narrower filter such as `"*Sum*"` or `"*SeriesValue*"` to select benchmarks. Add `--job Dry` for
a quick check that the selected cases run. BenchmarkDotNet writes reports to `BenchmarkDotNet.Artifacts/results/`.

See the measurements for [distances and clustering](../numerics/benchmarks/Clustering-performance.md),
[tensor reductions](../numerics/benchmarks/Tensor-reductions-performance.md),
[dense linear algebra](../numerics/benchmarks/Linear-algebra-performance.md),
[matrix products and batched solves](../numerics/benchmarks/Dense-operations-performance.md),
[sparse matrix products](../numerics/Sparse-matrices.md#choose-between-sparse-and-dense),
[least squares and regression](../numerics/benchmarks/Least-squares-performance.md),
[MachineLearning pipelines and Gaussian processes](../learning/benchmarks/Learning-performance.md),
[SVD, symmetric eigenproblems and minimum-norm solves](../numerics/benchmarks/Spectral-performance.md),
[interpolation and smoothing](../numerics/benchmarks/Interpolation-performance.md),
[statistical resampling](../numerics/benchmarks/Statistical-resampling-performance.md),
[optimization and root finding](../numerics/benchmarks/Optimization-performance.md),
[batch losses and gradients](../numerics/benchmarks/Losses-performance.md),
[reverse-mode differentiation](../numerics/benchmarks/Differentiation-performance.md),
[Bayesian gradients and sampling](../bayesian/benchmarks/Row-blocks-performance.md),
[NUTS compared with PyMC](../bayesian/benchmarks/PyMCComparison/README.md),
[numerical methods compared with SciPy](../numerics/benchmarks/SciPyComparison/README.md),
[SGD and Adam updates](../numerics/benchmarks/Stochastic-optimizers-performance.md),
[numerical integration](../numerics/benchmarks/Integration-performance.md),
[differential equations](../numerics/benchmarks/Differential-equations-performance.md),
[Gaussian conditioning and weighted level fits](../numerics/benchmarks/Conditioning-performance.md) and
[Fourier transforms and signal processing](../numerics/benchmarks/Signal-processing-performance.md).
The [causal diagram layout](../causal/benchmarks/Layout-performance.md) has measurements of time and arrow crossings.

To compare another calculation with a Python library, or with an older version of Axiotypic, add a case to the
[shared benchmark code](../eng/benchmarks/README.md).
