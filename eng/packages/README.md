# Check a family's packages

These checks prove that a family's packages work for someone who installs them. They build the packages, restore them
into small standalone programs called consumers, and run those programs. A family joins by adding data and consumers. It
needs no script and no workflow of its own.

Run the checks for a family from the root of a Git checkout that has the release tags. Use the SDK in
[global.json](../../global.json):

```shell
git fetch origin --tags
dotnet run --project eng/src/Axiotypic.Engineering -- check-packages measurements
```

Each run prints a fresh directory under `artifacts/<family>`. The checks need no credentials and never push a package.

Two more commands check that the packages also work in [trimmed and Native AOT
programs](#trimmed-and-native-aot-programs) and in [programs for the browser](#programs-for-the-browser). Use
`check-family` to run all three with one build of the packages. It leaves out what the family lists no consumers for.

Add `--offline` to take third-party packages from your NuGet cache. The cache must already hold them. For a trimmed
consumer that includes the runtime and trimming packages for your platform, for Native AOT the compiler, and for the
browser its runtime and build tasks. With or without `--offline`, every `Axiotypic.*` package comes from a local feed.

## What the checks cover

1. **API.** The checks rebuild the family's packages from the baseline release, and the SDK compares each new package with
   its baseline. A library that the baseline did not publish skips only this comparison. Builds of the baseline allow new
   SDK warnings. The checkout still treats warnings as errors.
2. **Contents.** Each package must have exactly the expected files, dependencies and versions. It must name the commit it
   was built from, and have a license, a README, XML documentation and symbols. A stable package must have release notes
   and only stable dependencies. The license is the expression `MIT`. The exceptions are
   `Axiotypic.Typography.Fonts.DejaVuSans` and `Axiotypic.Typography.Fonts.NotoSansMath`. Each holds a font under another
   license. It must name a license file with the text that
   [ReleasePackages.cs](../src/Axiotypic.Engineering/ReleasePackages.cs) records.
3. **Consumers.** Each consumer restores from the local feed with a clean cache. It must resolve exactly the expected
   packages, and each `Axiotypic.*` archive must match the one just built, by SHA-256. The consumer must then build, run
   and exit with code 0. Any builds that must fail have to fail with the expected error.

## When they run

The [Packages workflow](../../.github/workflows/packages.yml) finds every family with a contract. For a pull request, or
a push to `main`, it checks the families that the change can affect. A change affects a family if it touches one of
these:

- the family itself or a file that one of its consumers links from another family
- another family that it builds from, except that family's `arviz-export/`, `benchmarks/`, `eng/`, `samples/` and `test/`
- `eng/`, `.editorconfig`, `global.json`, `NuGet.config` or a root `Directory.*` file
- the Packages, Full checks or Publish workflow

One job runs `check-family` for each of those families. Another [tests the checks](#test-the-checks), if the change
touches one of the last two.

The [full checks](../../.github/workflows/full.yml) check every family with a contract each night. The
[Publish workflow](../../.github/workflows/publish.yml) runs them too, and pushes nothing unless they all pass.

## Add a family

Start from the [starter sample](samples/starter), which has only what a family needs. The
[widgets sample](samples/widgets) uses most of the optional settings.

1. Copy `test/PackageConsumers` from the starter into the family. In `Directory.Packages.props`, pin each `Axiotypic.*`
   package that a consumer references to `$(AxiotypicVersion)`.
2. Write the consumers, one directory each, as programs named `*.Tests`. Use `PackageReference` and never
   `ProjectReference`. Throw an exception when a result is wrong. Between them, the consumers should restore every package.
   Leave them out of the solution.
3. Write `eng/PackageContract.jsonc` with the settings below. It is JSON that can also hold comments. Each library in
   `src/` needs an entry, except one with `IsPackable` set to `false`, which may wait.
4. Run the checks. If the graph or the dependencies differ, the error lists what it found. Decide whether
   the contract or the package is wrong before you change either.

The workflows find the new contract by themselves.

### Contract settings

| Setting | Needed | Meaning |
| --- | --- | --- |
| `baseline` | Yes | The tag of the release to compare with. For a new family, use the latest release. |
| `releaseOrder` | Yes | Every package in `packages`, in the order to check them. |
| `packages` | Yes | The direct dependencies of each package, without those in `commonDependencies`. |
| `consumers` | Yes | The packages that each consumer resolves, direct and transitive, without the two common lists. |
| `commonDependencies` | No | Dependencies that every package and every consumer has. The SDK adds some centrally pinned packages to each manifest. |
| `commonGraph` | No | Other packages that every consumer resolves. |
| `families` | No | The packages from other families that the consumers resolve, by family directory. The checks build them from the checkout. |
| `files` | No | Extra files in a package, such as `THIRD-PARTY-NOTICES.txt`. |
| `fixtures` | No | A directory of exchange files, relative to the family. |
| `failingBuilds` | No | Builds that must fail, each with its `consumer`, `property` and `error`. |
| `trimmedConsumers` | No | The consumers to publish trimmed and with Native AOT too. |
| `browserConsumers` | No | The consumers to publish for the browser too. |

A misspelled or repeated setting is an error, so it cannot turn a check off.

If a consumer resolves a third-party package that the root [Directory.Packages.props](../../Directory.Packages.props) does
not pin, add its version to the `Directory.Packages.props` beside the consumers.

### Libraries that are not published yet

A library with `IsPackable` set to `false` can have a contract. The checks pack it as they would after its first release.
It needs a README. It needs no API lists and no documentation comments unless its project sets `TrackPublicApi` or
`RequireDocumentation`. The release still leaves it out.

### Fixtures

Fixtures prove that a new version still reads files that an older one wrote. The consumers run twice: once with the
files in this checkout and once with those in the baseline. A consumer finds them through the MSBuild property
`FixtureDirectory`. Copy the default for that property from the
[widgets](samples/widgets/test/PackageConsumers/Directory.Build.props), so that you can also build a consumer by hand.

### Builds that must fail

Some mistakes should not compile, such as passing seconds where a method expects minutes. Put the mistake in a consumer
behind a conditional compilation symbol, and let an MSBuild property define the symbol. The
[widgets consumer](samples/widgets/test/PackageConsumers/Labels.Tests/Labels.Tests.csproj) shows how. The checks first
build the consumer without the property, which must succeed. They then set the property to `true`, and the build must fail
with output that matches `error`, a case-sensitive regular expression. Include the error code and the types involved, so
that no other error can match.

A package can also stop a build that would run wrongly. To check that, name a property that
[PackageConsumer.props](PackageConsumer.props) reads. For example, `IsBrowserConsumer` builds a consumer for the browser
on Mono, which Numerics must reject.

### Trimmed and Native AOT programs

Trimming removes code that a program does not seem to use, and Native AOT compiles the rest before it runs. Both can break
code that finds types or members by name. List a consumer in `trimmedConsumers` to check that the packages it uses still
work. It needs no settings in its project. Then run:

```shell
dotnet run --project eng/src/Axiotypic.Engineering -- check-trimming measurements
```

The command builds the packages. It publishes each listed consumer as an ordinary, a trimmed and a Native AOT program for
your platform, and runs all three. Native AOT needs a
[C compiler and linker](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/#prerequisites). The check
fails if:

- the trimmer or the Native AOT compiler gives a warning
- a program exits with another code than 0, or runs for more than five minutes
- a program prints something else than the ordinary one, or the ordinary one prints nothing

So a listed consumer must print its results, and nothing that changes from run to run, such as a time or a process number.
The Packages workflow adds the size of each published program to the job summary. There is no limit on the size.

F# needs some care, because `printf` and `sprintf` use reflection that gives warnings. A plain string is safe, but these
are not:

- a call to one of those functions, in the consumer or in a package that it uses
- a record, unless it overrides `ToString`. The one that F# writes calls `sprintf`.
- a union, unless it overrides `ToString` and has a `DebuggerDisplay` attribute. Without the attribute, F# adds a method
  for the debugger that also calls `sprintf`.

One warning, IL2040, can appear without a failure. FSharp.Core and the F# SDK ask the trimmer to remove some F# metadata
that is not there, so every trimmed program that uses FSharp.Core gets it, also in C#. The check still fails if IL2040
names any other resource.

### Programs for the browser

A .NET program can run in a browser as WebAssembly. List a consumer in `browserConsumers` to check that the packages it
uses work there. Then run:

```shell
dotnet run --project eng/src/Axiotypic.Engineering -- check-browser measurements
```

The command builds the packages. It publishes each listed consumer as an ordinary program for your platform and as a
trimmed program for the browser, and runs both. The second one runs in [Node.js](https://nodejs.org), so the check needs
no browser and no .NET workload. Use Node.js 22.19 or later in version 22, 24.15 or later in version 24, or any version
from 25. The others lack a part of WebAssembly exception handling that the runtime needs. The check fails for the same
reasons as the one above.

The program for the browser uses the CoreCLR runtime. An application must choose it too, with this property in its
project:

```xml
<UseMonoRuntime>false</UseMonoRuntime>
```

Without the property, the .NET 11 SDK chooses the Mono runtime. These checks do not cover it, and
[some Numerics results are wrong there](../../README.md#use-a-package-in-a-browser-app). So the Numerics package holds
[a build rule](../../numerics/src/Axiotypic.Numerics/buildTransitive/Axiotypic.Numerics.targets) that stops the build of
such an application. .NET 12 removes Mono for the browser.

An application also gets short keys in place of .NET's own exception messages, unless it sets `UseSystemResourceKeys` to
`false`. The check sets it, so that a consumer can print a message.

A consumer for the browser needs some care:

- It has no files beside it. Embed an exchange file in the program, as the
  [widgets consumer](samples/widgets/test/PackageConsumers/Labels.Tests/Labels.Tests.csproj) does.
- It has one thread, and nothing else runs while that thread blocks. Use `await` instead, for example with
  `SemaphoreSlim.WaitAsync`. A `lock` that is free and a `Task` that has finished do not block, so they work. So does
  `Parallel.For`, which runs on the one thread.
  - `Thread.Start` throws `PlatformNotSupportedException`. So does a wait that has to block on a `Task`, `Monitor.Wait`,
    a `SemaphoreSlim` or a `Barrier`, even with a time limit.
  - A `WaitHandle`, such as a `ManualResetEvent`, does not throw. Without a time limit it waits forever, and the check
    stops the program after five minutes.
  - Do not rely on which waits throw. In an early build of .NET 12, a `WaitHandle` throws, a `Barrier` waits forever,
    and a wait with a time limit returns when the time is up.
  - In C#, some of these calls do not compile (CA1416) unless `OperatingSystem.IsBrowser()` guards them.
- It must report a failure with an exception, or with the value that `Main` returns. The browser runtime ignores
  `Environment.ExitCode`, so the check would pass.
- If its `Main` is async and throws, the check cannot show the inner exceptions. Write them to `Console.Error` first.
- Its output must end with a newline. The browser runtime drops a last line that has none.
- Its culture, its time zone and the last digits of `Math` functions can differ from those of the ordinary program. Print
  with `CultureInfo.InvariantCulture`, do not print local time, and round calculated numbers.
- If its project sets `RuntimeIdentifier`, it must do so only when the property is empty. The browser SDK sets its own.

The ordinary build finds some faults sooner. It fails if a C# library calls a .NET API that is marked as not working in
a browser (CA1416), such as `Thread.Start` or `SemaphoreSlim.Wait`. It misses calls that .NET does not mark, such as
`Task.Wait`, `Task.Result` and `ManualResetEvent.WaitOne`. It also misses calls in F# code and calls inside the packages
that a library uses. Only `check-browser` can find those, and only in code that a listed consumer runs.

The `check-browser` command has two limits. Node.js has no web page, so it cannot test code that uses one. And in
.NET 11, CoreCLR reports no vector hardware in the browser, so a package that chooses between vector and scalar code
runs only the scalar code.

## Maintain a contract

- After each release, set `baseline` to its tag in a follow-up change.
- An intended breaking change needs an entry in the project's `CompatibilitySuppressions.xml`. Rerun the failed
  `dotnet pack` with `-p:ApiCompatGenerateSuppressionFile=true` to write it, and check that it lists only the changes you
  meant. Then add a comment that says why. The SDK drops comments each time it writes the file. Delete these files when
  you advance the baseline, because the SDK rejects entries it no longer needs.

## Limits

The checks expect a library: an assembly in `lib/net11.0` with its documentation and symbols. They do not yet cover a
package that holds only a source generator or a .NET tool. A family that publishes one needs a change to the checks
before it can join.

## Test the checks

The checks are commands of [`Axiotypic.Engineering`](../src/Axiotypic.Engineering). Its
[tests](../test/Axiotypic.Engineering.Tests) cover the rules, the contract and the release. The ordinary solution tests
include them, except the ones in `PackageValidationTests`, `TrimmingTests` and `BrowserTests`. Those build small Git
repositories from the samples and run the checks on them, some with a deliberate fault. They need nuget.org, a C compiler
and Node.js, so they run only when `AXIOTYPIC_PACKAGE_TESTS` is `true`. The Packages workflow sets it. Run them after any
change here, in Bash:

```shell
AXIOTYPIC_PACKAGE_TESTS=true dotnet test --project eng/test/Axiotypic.Engineering.Tests
```

Or in PowerShell:

```powershell
$env:AXIOTYPIC_PACKAGE_TESTS = 'true'
dotnet test --project eng/test/Axiotypic.Engineering.Tests
```
