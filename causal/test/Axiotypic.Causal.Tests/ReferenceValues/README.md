# Reference values

`graphs.json` holds small causal graphs and what [DAGitty](https://github.com/jtextor/dagitty) says about each one.
`graphs.R` writes it. The .NET build and tests only read the file, so they do not need R.

DAGitty uses the GPL. The script runs it, and this directory holds none of its code.

## Check the text format

After restoring the locked packages as described [below](#check-the-values), run `Rscript dagitty.R --check` here.
The script checks both directions of the exchange.

- `dagitty.json` records how DAGitty reads the texts in `dagitty.R`. A line and column of zero mark a text in the
  supported subset. For the others, the script gives the expected fault location by hand. DAGitty accepts these
  texts, so its answers show what the stricter reader refuses.
- `dagitty-written.json` holds the output of `Dagitty.Write` for each graph in `graphs.json`, keyed by graph name.
  The script asks DAGitty to read each text and compares the IDs, latent variables and arrows with the original graph.
  DAGitty sorts variable names, so this check compares sets. The .NET tests also check declaration order.

Run `Rscript dagitty.R` to update `dagitty.json` after changing a case. The script never writes `dagitty-written.json`.
If the writer changes, review its output against the saved text in
[`DagittyReferenceTests`](../DagittyReferenceTests.cs) and check any new text with the R script.

## What the file holds

The file starts with the command that wrote it and the versions of R and DAGitty. Each graph has a name, a source, its
variables and its arrows. Latent variables are unobserved. The answers from DAGitty list the members of each set in
variable order.

| Field | Contents |
| --- | --- |
| `relatives` | The parents, children, ancestors and descendants of each variable. No list holds the variable itself. |
| `separation` | For each pair, every set of the other variables that separates it, latent ones included. A graph of more than seven variables has `null` here, because the number of sets doubles with each variable. |
| `minimalSeparators` | For each pair of observed variables, every minimal set of observed variables that separates it. |
| `adjustment` | For each treatment and outcome that are both observed, every set of observed variables that is valid for the total effect, and the minimal ones. |

A set is minimal if no smaller set inside it works. If `separation` or `valid` leaves out a set, DAGitty says that the set
does not work. Take care with two cases that look alike. `[]` means that no set works, and `[[]]` means that the empty
set works.

DAGitty uses the [adjustment criterion](https://arxiv.org/abs/1203.3515). It can accept a descendant of the treatment,
which the older back-door criterion never does.

## What the tests compare

The [tests](../ReferenceGraphTests.cs) compare the file with two calculations that share no code with DAGitty or with
any Axiotypic library:

- [`PathOracle`](../PathOracle.cs) lists every path between two variables and applies each definition to it. It must
  give every answer in the file.
- [`LinearOracle`](../LinearOracle.cs) gives each arrow a coefficient and works out what a regression would estimate. For
  every set in the file that is valid, this must equal the total effect.

[`OracleTests`](../OracleTests.cs) also compares the two with each other on every graph of five ordered variables.

## Where the graphs come from

Each graph was typed as arrows from a description. No figure was copied.

- **The [proposal](../../../../docs/causal-modeling.md) and the [plan](../../../../docs/causal-modeling-plan.md) for causal
  modeling.** These graphs include the tutoring example, the patterns that every path is made of, and cases that a wrong
  implementation can fail.
- **The catalog of good and bad controls.** The graphs named `controlsModel1` to `controlsModel18`, and two variations,
  come from [Cinelli, Forney and Pearl (2022)](https://doi.org/10.1177/00491241221099552). The arrows were checked
  against the covariances in its appendix on 27 December 2026.
- **Graphs written for these tests.** Four graphs have two latent variables each. In `unequalSeparators`, X and Y have
  minimal separating sets of different sizes.

Each graph from the catalog also has the `verdict` that the paper gives on adding Z to a regression of Y on X:

| Verdict | Meaning |
| --- | --- |
| `good` | Z removes bias |
| `neutral` | There is no bias with Z or without it |
| `bad` | Z introduces bias or, in Model 10, increases an existing bias |
| `undecidable` | There is bias with Z and without it, and either can be larger |

The paper gives the verdict in a heading, except for the variation of Model 11. There the text says that the estimate
has no bias as long as we do not adjust for Z, so the file has `bad`. The paper also comments on precision, which the
file leaves out.

## Check the values

Install the version of R that `renv.lock` names, and then [renv](https://rstudio.github.io/renv/):

```shell
Rscript -e 'install.packages("renv", repos = "https://cloud.r-project.org")'
```

Run everything else from this directory. This installs the locked packages in `renv/`, which Git ignores:

```shell
Rscript -e 'renv::load()' -e 'renv::restore(prompt = FALSE)'
```

Then compare the file with new results, which takes about half a minute:

```shell
Rscript graphs.R --check
```

This leaves the file unchanged. If any line differs, it shows the first one and fails. The file holds only names and
flags, so rounding cannot change it. The script stops if R or a package does not have the locked version.

## Update the values

To add a graph, add it to `graphs` in the script and run `Rscript graphs.R`. The tests read every graph in the file, and
their oracles list every path, so use at most eight variables.

To move to newer packages, change the date in the repository URL in `renv.lock`, and then run:

```shell
Rscript -e 'renv::load()' -e 'renv::update(prompt = FALSE)' -e 'options(renv.lockfile.version = 1)' \
  -e 'renv::snapshot(packages = c("dagitty", "jsonlite", "renv"), prompt = FALSE)'
```

Run the check next, and explain any answer that changed before you write the file. Commit `renv.lock` and `graphs.json`
together.
