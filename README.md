# axiotypic-dotnet

General-purpose .NET libraries, published as `Axiotypic.*`.

**Status:** private and pre-release. No library has moved here yet. Each family moves here before its first
public release. The licence is not yet agreed, so the repository has no licence file.

## Families

| Directory | Family |
| --- | --- |
| `numerics/` | Typed, labelled series and data frames, with generic maths and statistics over spans and tensors |
| `values/` | Value-type primitives, the value-type generator, its abstractions and the concrete values |
| `outcomes/` | The outcome union contract and its generator |

Further families are proposed: value-equality collections, language and region codes, an IPA core, language
annotations and a localization generator.

### Layout of a family

```text
<family>/
  src/<project>/
  test/<project>.Tests/
  <family>.slnf
  Directory.Build.props
```

- **Build properties.** The family's `Directory.Build.props` imports the root one with `GetPathOfFileAbove`
  and sets the family's version.
- **Target frameworks.** Libraries target `$(LibraryTargetFrameworks)` unless the family sets its own.
- **Tests.** Projects named `*.Tests` are test projects. `Directory.Build.targets` sets them up with xUnit v3
  on Microsoft.Testing.Platform.
- **Release tags** take the form `<family>/v<version>`.
- **CI.** Each family's workflow calls `.github/workflows/build.yml` with its solution filter. It runs on
  changes to the family's own paths and to the shared build files.

## Build and test

You need the .NET SDK version that `global.json` names.

```shell
dotnet build Axiotypic.slnx
dotnet test --solution Axiotypic.slnx
```

## Rules

- **Public inputs only.** Packages come from nuget.org. Actions are public and pinned by commit. The SDK is a
  public release. Add no private feed, package, workflow, URL or internal identifier.
- **Warnings are errors.** All .NET analyzers are on, with the severities in `eng/analyzers.globalconfig`.
  Public APIs need XML documentation.
- **Package versions are central,** in `Directory.Packages.props`.

## Before going public

- Agree the licence. Add `LICENSE`, and set the package licence, authors and icon.
- Add a contribution guide, a security policy and a code of conduct.
- Protect `main`.
