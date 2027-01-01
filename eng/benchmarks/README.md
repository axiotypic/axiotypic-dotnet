# Compare the speed of a library

The code here times Axiotypic against another library and against an older version of itself. A comparison is one
program, `Compare.cs`, which includes this code and says what to time. There are two:

- [SciPyComparison](../../numerics/benchmarks/SciPyComparison/README.md) times numerical methods against SciPy.
- [PyMCComparison](../../bayesian/benchmarks/PyMCComparison/README.md) times Bayesian models against PyMC and nutpie. It
  has its own way to run fits and score their draws, so it does not use the `suite` directory.

Each has three commands. `run` times everything on one machine and writes a file. `report` makes tables from one or more
files. `versions` compares a checkout with an older commit, and exits with 1 when something is slower in two measurements
or cannot be compared.

## The weekly check

The [workflow](../../.github/workflows/benchmarks.yml) runs every Sunday on five runners. On each one it compares `main`
with an older commit. `Weekly.cs` in the `weekly` directory chooses that commit and sums up the result.

- **The baseline** is the commit that the last complete weekly run timed, so no change falls between two runs. Until
  there is such a run, it is the last commit that was a week old when the first weekly run started. The report names it
  and says which of the two it is.
- **A run is complete** when every job finished its comparison, even if something was slower. If a job broke, for example
  because a process crashed, the next run keeps the older baseline.
- **Nothing is timed** when no file under a `src` directory of a family changed since the baseline, nor a
  `Directory.*` file at the root, which sets packages and compiler options.
- **The report** starts with one row for each job. It says whether something was slower, whether something could not be
  compared, or whether the job broke. A job that broke says nothing about the speed.

"Not compared" means that the two versions give different answers, that a sampler did not move, or that the timing code
does not compile with the older library. The run still counts as complete, because repeating it would give the same
result. A slowdown in that case or model can then go unnoticed, so check it by hand.

## Where the results are kept

GitHub deletes the results of a workflow run after 90 days. So the workflow also adds them to the branch
[benchmark-results](https://github.com/axiotypic/axiotypic-dotnet/tree/benchmark-results), which holds only data. It
keeps each run on `main` that times every case of its suites, weekly or started by hand. It keeps none from a pull
request, from another branch or of chosen cases alone.

Each run has one directory, `runs/<run id>`, and no run changes the directory of another. It holds:

- `run.json`, which describes the run: the commit, the runners, the suites, and the baseline with the reason for it. The
  baseline is null without a comparison. `format` is the version of everything in the directory.
- `report.md`, the report of the run.
- `<suite>/<runner>.jsonl`, the times of this commit. The first line describes the machine: its processor, operating
  system, .NET version and, when Python ran, the versions of its packages.
- `<suite>/<runner>.versions.jsonl`, the comparison with the baseline. Its first line also gives the commit of the
  baseline and the limit, and its `repeats` is the number of pairs. Each other line has one of these kinds:
  - `ratio`: new divided by old, once for each pair. `round` is 2 when a slow result was measured again.
  - `new`: the older version does not have this case.
  - `incomparable`: the two versions do not compare, and `reason` says why. Such a case has no `ratio` lines. `name` is
    null when no case compares, because the timing code does not compile with the older library.
- `<suite>/<runner>.versions.md`, the same comparison as a table. Without its last lines, the job broke before the end.

**Use the ratios, not the times, to follow speed over the weeks.** The same runner label can give another processor from
one run to the next.

When you change what a file means, raise `format` in the workflow and describe the difference here. Code that reads the
branch must check it, because the older runs stay as they are. In format 1, the run 52830783397 has no
`versions.jsonl` files, because it is older than they are.

To write the same data on your machine, give `versions` a new file:

```bash
dotnet run --file Compare.cs -c Release -- versions origin/main --results ratios.jsonl
```

## Add a case

A case is one calculation at two or more sizes. You need two edits, both in the directory of the comparison. To add one
to the SciPy comparison:

1. Add a file to `Cases` with one class that derives from [Case](suite/Case.cs). Copy a short one, such as
   [LeastSquaresCase.cs](../../numerics/benchmarks/SciPyComparison/Cases/LeastSquaresCase.cs). The program finds the class
   by itself, so there is no list to edit. The class supplies:
   - a name, a unit such as "columns", and the sizes
   - `Inputs`, which makes the arrays that both libraries get, from a fixed seed. Use
     [FixedRandom](suite/FixedRandom.cs), so that the inputs do not depend on the version of the library.
   - `Prepare`, which does the work that is not timed and returns the call to time, with a function that turns its result
     into numbers to compare
   - `Tolerance`, the largest gap between the two answers. The gap is the largest difference divided by the largest
     number. Override `Gap` when that does not fit, as the bootstrap case does.
   - `UsesThreads`, if Axiotypic can use more than one thread
   - `HasPython`, set to false if there is nothing to compare with in Python. `run` then times Axiotypic alone. Leave out
     step 2.
2. Add a function to `cases.py` and to its dictionary `CASES`, under the same name. It gets the size and the arrays. It
   returns the call to time and a function that turns the result into numbers in the same order as in C#. Choose options
   that ask both libraries for the same accuracy, and say why in a comment.
3. Check that the answers agree. `run` compares them before it times anything. This takes about half a minute:

   ```bash
   dotnet run --file Compare.cs -c Release -- run try.jsonl least-squares --repeats 1
   ```

4. Check that the same code on both sides passes. If a case is unclear here, its calls are too noisy to catch a slowdown:

   ```bash
   dotnet run --file Compare.cs -c Release -- versions HEAD least-squares
   ```

5. Describe the case in the README of the comparison, and add its results even when Axiotypic is slower.

Keep one case in each file. An older version may lack a member that a new case uses. `versions` then leaves out the file
of that case, reports the case as new, and still times the others. It also leaves out a project that the older version
lacks. So name no library type in `Compare.cs`, and give each project that a case needs its own `#:project` line.

## Add a comparison

To time another family or compare with another library, make a directory `<family>/benchmarks/<Library>Comparison` with
these files:

- `Compare.cs`, the program. Copy the one of the SciPy comparison, then change the assembly name, the project that it
  references and the name of the other library.
- `Cases/*.cs` and `cases.py`, as above. `PACKAGES` in `cases.py` names the packages whose versions the results record.
- `pyproject.toml` and `uv.lock`, which pin the Python packages. They must include NumPy, SciPy and
  threadpoolctl, because [serve.py](suite/serve.py) uses them.

Then add the directory to the list of suites and to the paths in the [workflow](../../.github/workflows/benchmarks.yml).

## How it times a call

- **Answers first.** Each new process gives an answer before its times count, also when Axiotypic runs alone. The command
  does not time a case if a solver stops early, if an answer is not finite, or if two answers differ by more than the
  tolerance of the case. It names the case and exits with 1.
- **Separate processes.** Each library, and each version of Axiotypic, runs in its own process.
- **In turns.** The processes take turns with timings of about 0.05 seconds, so a slow spell of the machine falls on all
  of them. The first timings do not count. They go on until no process is still getting faster, because the .NET compiler
  keeps improving code for some seconds. This also leaves out the time to compile.
- **The lower quartile.** A measurement is the lower quartile of 24 more timings. Other work on the machine can only add
  time, so the lower quartile varies less than the median.
- **New processes for each repeat.** The place of an array in memory can change the time of a short calculation by a
  quarter. In one test, the same code in two directories differed by 17%, because the runtime puts the path of the program
  in memory first. So each repeat or pair of processes shifts its arrays by another 8 bytes, and both versions go through
  the same shifts. The differences then widen the interval instead of favoring one side.
- **Threads.** The part `one-thread` limits both libraries to one thread. The part `all-threads` leaves Python at its
  defaults and lets Axiotypic use every processor. A case that uses one thread in Axiotypic anyway appears in it only next
  to the other library. Each row of the results holds the most threads that its library may use, or null when the library
  does not tell.
- **Old and new.** `versions` uses new processes for each of nine pairs. The PyMC comparison explains
  [how it decides](../../bayesian/benchmarks/PyMCComparison/README.md#check-a-change-for-slowdowns) that something is
  slower.
