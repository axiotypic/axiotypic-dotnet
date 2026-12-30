# Reference values

`graphs.json` holds small causal graphs and what [DAGitty](https://github.com/jtextor/dagitty) says about each one.
`graphs.R` writes it. The .NET build and tests only read the file, so they do not need R.

`identification.json` holds the answers of the R package [`causaleffect`](https://cran.r-project.org/package=causaleffect).
`identification.R` writes it. Both R packages use the GPL. This directory holds none of their code.

## Check the text format

After restoring the locked packages as described [below](#check-the-values), run `Rscript dagitty.R --check` here.
Use a UTF-8 locale so R reads the Greek letter in one of the quoted IDs correctly. The script checks both
directions of the exchange.

- `dagitty.json` records how DAGitty reads the texts in `dagitty.R`. A line and column of zero mark a text in the
  supported subset. For the others, the script gives the expected fault location by hand. DAGitty accepts these
  texts, so its answers show what the stricter reader refuses.
- `dagitty-written.json` holds the output of `Dagitty.Write` for each graph in `graphs.json`, keyed by graph name.
  The script asks DAGitty to read each text and compares the IDs, latent variables and arrows with the original graph.
  DAGitty sorts variable names, so this check compares sets. The .NET tests also check declaration order.

Run `Rscript dagitty.R` to update `dagitty.json` after changing a case. The script never writes `dagitty-written.json`.
If the writer changes, review its output against the saved text in
[`DagittyReferenceTests`](../DagittyReferenceTests.cs) and check any new text with the R script.

## What `graphs.json` holds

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

### Front-door sets

[`FrontDoorReferenceTests`](../FrontDoorReferenceTests.cs) checks each nonempty observed set for every observed pair
with a directed path. It compares each failed condition and the path that explains it with `PathOracle`. For each
passing set, it multiplies the coefficient of treatment for each member by that member's coefficient in a regression
of the outcome on treatment and the whole set. The products must sum to the total effect, with no rounding.

`identification.json` lists the pairs that the general identification algorithm in `causaleffect` accepts. A pair is
the treatment name, a space and the outcome name. Every pair with a front-door set must appear. The general algorithm
can also identify other effects.

- `graphs` uses the names in `graphs.json`. No two latent variables are adjacent. The script replaces each hidden
  variable with arrows from each parent to each child and a bidirected edge between each pair of children.
- `ordered` has one list for each graph number from 0 to 1,023 in [`GraphRecord`](../GraphRecord.cs). For each pair
  with a directed path, the script adds a hidden common cause of just that pair as a bidirected edge.

[`FrontDoorDistributionTests`](../FrontDoorDistributionTests.cs) checks the formula on seeded binary distributions with
two dependent mediators. It compares exact fractions with the probabilities obtained by setting the treatment directly.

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

Then compare the files with new results:

```shell
Rscript graphs.R --check
Rscript identification.R --check
Rscript dagitty.R --check
```

Each check leaves the files unchanged and compares the generated text line by line. Each script stops if R or a
package does not have the locked version.

## Update the values

To add a graph, add it to `graphs` in `graphs.R`, run `Rscript graphs.R`, then run `Rscript identification.R`. Add the
graph's `Dagitty.Write` output to `dagitty-written.json` and run `Rscript dagitty.R --check`. The oracles list every
path, so use at most eight variables.

To move to newer packages, change the date in the repository URL in `renv.lock`, and then run:

```shell
Rscript -e 'renv::load()' -e 'renv::update(prompt = FALSE)' -e 'options(renv.lockfile.version = 1)' \
  -e 'renv::snapshot(packages = c("causaleffect", "dagitty", "jsonlite", "renv"), prompt = FALSE)'
```

Run all three checks next. Explain any answer that changed before you write the files. Commit the updated reference files
with `renv.lock`.
