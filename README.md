# axiotypic-dotnet

General-purpose .NET libraries, published as `Axiotypic.*`.

**Status:** private and pre-release. The first package set contains Numerics, Ranges, Collections and Values.Primitives under MIT.

## Families

| Directory | Family |
| --- | --- |
| `collections/` | Value-equality collections and pooled array builders |
| `numerics/` | Typed, labelled series and data frames, with generic maths and statistics over spans and tensors |
| `values/` | Value-type primitives, the value-type generator, its abstractions and the concrete values |
| `outcomes/` | The outcome union contract and its generator |

Further families are proposed: language and region codes, an IPA core, language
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
- **Release tags** take the form `<family>/v<version>`. See [releases](#releases).
- **CI.** Each family's workflow calls `.github/workflows/build.yml` with its solution filter. It runs on
  changes to the family's own paths and to the shared build files.

## Build and test

You need the .NET SDK version that `global.json` names.

```shell
dotnet build Axiotypic.slnx
dotnet test --solution Axiotypic.slnx
```

## Releases

1. Set the family's `Version` in its `Directory.Build.props`, and merge that change to `main`.
2. Tag the merge commit `<family>/v<version>` and push the tag.

`publish.yml` checks that the tag is on `main` and matches the family's version, builds and tests the
family, and pushes the family's own packages to the repository owner's GitHub Packages feed. A package
that depends on another family needs that family's version on the feed first: release Collections and
Values before Numerics. A rerun skips versions already on the feed.

## Rules

- **Public inputs only.** Packages come from nuget.org. Actions are public and pinned by commit. The SDK is a
  public release. Add no private feed, package, workflow, URL or internal identifier.
- **Warnings are errors.** All .NET analyzers are on, with the severities in `eng/analyzers.globalconfig`.
  Public APIs need XML documentation.
- **Package versions are central,** in `Directory.Packages.props`.

## Before going public

- Add a repository-level `LICENSE`, and set the package licence, authors and icon.
- Add a contribution guide, a security policy and a code of conduct.
- Protect `main`.
