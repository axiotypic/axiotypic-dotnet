# Coding standards

This page covers what the build and the linters cannot check. Most of it comes from faults that reviews of this
repository have found more than once. If a tool can check a rule, add the rule to the tool's settings and not to this
page.

The standards apply to new code and to code that you change. Do not open a pull request only to bring old code in
line, unless an issue asks for it.

## What the tools check

| Subject | Settings |
| --- | --- |
| C# formatting, file headers and code style | [`.editorconfig`](../.editorconfig) |
| At most one public top-level C# type per file | [AX0001](../eng/src/Axiotypic.Analyzers/OnePublicTypePerFileAnalyzer.cs) |
| The namespace of a library type is its project and folder | IDE0130, in [`.editorconfig`](../.editorconfig) |
| C# analyzer rules, including argument checks, `ConfigureAwait` and string comparison | [`eng/analyzers.globalconfig`](../eng/analyzers.globalconfig) |
| Changes to the public API | [API baselines](../CONTRIBUTING.md#public-api-baselines) |
| F# formatting, spelling, Markdown and scripts | [Lint](../CONTRIBUTING.md#check-spelling-and-lint) |

A setting marked `warning` or `error` is a rule, and it fails the build. A setting marked `suggestion` is advice.
Follow it in new code where it makes the code clearer. Do not rewrite code that works only to follow it.

AX0001 counts public types declared outside any other type. A file can also hold internal helpers and nested types.
A partial type can span files. A generic type and its non-generic namesake count as two types, as in
[`CategorySet.cs`](../numerics/src/Axiotypic.DataFrames/CategorySet.cs) and
[`CategorySet.T.cs`](../numerics/src/Axiotypic.DataFrames/CategorySet.T.cs). The analyzer skips generated files.

Check this rule by hand in standalone scripts and in the two projects that build without AX0001.
`Axiotypic.Analyzers` cannot load itself. The publishing tool, `Axiotypic.Engineering`, must restore no packages.

### Turn off a rule

Fix the code first. If the rule is wrong for this code, turn it off for as few lines as you can and give the reason.
The title of the rule is not a reason.

```csharp
#pragma warning disable CA1031 // The item processor can throw anything.
catch (Exception exception)
#pragma warning restore CA1031
```

`SuppressMessage` takes the reason in `Justification`. If the same reason applies in many places, propose a change to
the severity in `eng/analyzers.globalconfig`.

## Code

### Input from outside

This applies to text, JSON, files and messages that a caller may have received from someone else.

- **Check a size before you allocate for it.** Multiply sizes without overflow. The [limits for saved
  files](saved-files.md#limits) are an example.
- **Keep the cost in proportion to the input.** Look for a scan inside a loop, and for a hash table whose keys the
  sender can choose. It is easy to choose numbers that share a hash code.
- **Limit recursion.** A stack overflow ends the process, and no caller can catch it.
- **Refuse malformed text.** If text can have two meanings, refuse it, or document which one you read.
- **Keep data as data.** Quote names in SQL. Escape control characters before you write a value to a terminal or a log.
- **Keep secrets out of messages.** If an error or a log can still repeat one, say so in the documentation.

### Numbers

- Consider NaN, infinities, both zeros, the smallest subnormal numbers and the largest finite ones.
- A step in the middle can overflow, round to zero or cancel even when the result fits. Rearrange the calculation, or
  test that the error stays within what the documentation says.

### Errors

- Check every argument before you change anything, so that a call that fails leaves the object as it was.
- Throw the exceptions that the documentation names. Name the caller's parameter, not one from an internal method.
- If cleaning up also fails, report the first error.
- A function that the caller supplies can throw. Decide what happens then, and document it.

### Public API

- **Documentation is a promise.** Say what a member returns, when it throws and what its limits are. If the code and
  the documentation disagree, decide which is wrong and correct it in the same pull request.
- **Say who owns the data.** Document whether a type copies a collection or keeps a reference to it. Never let a
  caller change an instance that others share, even through a cast.
- **Start the name of a method with `Create` if it makes a new object and the rest of the name only says what the object
  is.** `Notification.Error(...)` could report an error, but `Notification.CreateError(...)` only makes a notification.
  Keep a name that chooses a kind of thing and reads as a description, such as `Mark.Points` or `Axis.Linear`, one that
  declares part of a model, such as `Model.Parameter`, and one that starts with `From` or `For`. Do not use `Create` for
  a method that calculates or searches.
- **Call a new API from F# too.** An overload that is clear in C# can be ambiguous in F#. Show both languages in the
  documentation.
- **Keep F# libraries thin.** They call the C# library and return its types. Their signature files hold the public API
  and its documentation.

The [versioning policy](versioning.md#version-numbers) says which changes are breaking. Until 1.0.0 they are acceptable,
but [document each one](versioning.md#breaking-changes-before-100).

### Namespaces

The build checks that a library type's namespace is the project's name followed by its folder. If a package's name
should not be its namespace, set `RootNamespace` in the project, as
[Axiotypic.Core](../core/src/Axiotypic.Core/Axiotypic.Core.csproj) does.

- **Group types by use.** Add a namespace for types that callers can use without the rest of the parent. If most callers
  need both, the split only adds an import, however many types the parent has.
- **Do not reuse a type's name.** A namespace must not have the name of a type that its callers or our own code use.
  Inside `Axiotypic.Numerics`, a namespace called `Random` would hide `System.Random`, so it is called `RandomNumbers`.
- **Decide before the first release.** .NET cannot forward a type to a new namespace, so a later move breaks every
  caller.

### Performance

- Get the right result first. Then measure before and after on the same machine, and give both figures in the pull
  request. Include the cases that became slower.
- Test each fast path with input that takes it, and compare it with the slow path.
- To assert that code allocates nothing, start with `AllocationCounter.Start()` from
  [`eng/test`](../eng/test/AllocationCounter.cs). If the code rents arrays from the shared pool, use
  `AllocationCounter.Allocated`. Use it too if another test in the project unloads an assembly and the code uses a
  runtime cache that the unload clears. The comments in that file name these caches. For other code keep the single
  count, because a median hides an allocation that only the first call makes.

### Comments

- Say why the code does something, or what must stay true. Do not repeat what the code says.
- Name the source of an algorithm or a constant, with a link that will last, such as a DOI.
- Leave out history and progress. The commit and the issue hold those.

## Tests

- **A test must be able to fail.** For a fix, run the new test without the fix and watch it fail.
- **Take expected values from somewhere else.** Use a published value, another program or a calculation by hand, and
  not the code under test. Follow the [rules for references](numerical-validation.md#rules-for-every-reference).
- **Set a tolerance before you see the result.** Check that a wrong result, such as zero, falls outside it.
- **Make each run the same.** Set the seed, and report it on failure. Do not depend on the culture, the operating
  system or the word size of the machine. If a test needs a platform feature, skip it elsewhere with
  `Assert.SkipUnless` and a reason.
- **Wait for a condition, not for a length of time.** Give the wait a limit, so that a failure ends.
- **Mark slow tests.** The contributor guide lists the [marks](../CONTRIBUTING.md#run-the-fast-tests-while-you-work).

### Name a test

The name says what should happen. In an existing file, match the names around it. In a new test project, write a
phrase in PascalCase without underscores, such as `AFailedDeclarationLeavesTheModelUnchanged`.

## Package READMEs

A package holds its own README and no other file from the repository's documentation. Link to anything else with a
full `https://github.com/axiotypic/axiotypic-dotnet/blob/main/` address, because a relative link does not work there.
