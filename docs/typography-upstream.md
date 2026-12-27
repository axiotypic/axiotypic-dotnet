# Owning the forked SharpAstro source

**Policy for the [production library](typography-production-plan.md).** Fork a small, reviewable set of C# source files
into this repository once and compile them directly into `Axiotypic.Typography`. From that commit the files are ours.
Keep the provenance of the fork, the upstream notice and the tests that justify each later change. A normal build uses
checked-in sources. Nobody needs an upstream archive after the fork.

A refreshable copy would need an importer tool, an inventory of hashes and a three-way merge at each upstream release.
That machinery costs more than it returns. Upstream is eight months old with one contributor, we take 20 of its files,
and the plan already replaces its Unicode data, face binding, planner and diagnostics. The copy will diverge on the
first functional change. A fork states that plainly and leaves git as the record of our changes.

## Baseline and ownership

The [replay manifest](typography-hybrid/upstream.json) records the public
[Fonts.Lib revision](https://github.com/SharpAstro/Fonts.Lib/tree/65775137a7d716babd806a7e3e2272225644741b)
corresponding to SharpAstro.Fonts.Shaping 3.2.1951. Its SHA-256 digests cover the original
bytes under `src` before line-ending or namespace changes. The [replay script](typography-hybrid/Replay.ps1)
verifies individual files and the license before compiling an isolated evaluation client.

| Input | Production decision | Review owner |
| --- | --- | --- |
| `IO/Tag.cs`, `IO/BigEndianReader.cs` | Retain these two helpers for layout tables. Validate tags at the public boundary. | Font reader |
| `ShapeBuffer.cs`, `Shaper.cs` and three `Shapers/` files | Retain buffer operations, script dispatch, default and Arabic policies. Route Unicode decisions to the shared provider. | Shaping |
| Thirteen `Otl/` files | Retain GSUB, GPOS, GDEF, anchors, coverage, classes, lookup scheduling and filtering. Expose language-system records through a narrow internal visitor. | Shaping |
| Seven `Ucd/` files | Keep their pins only for reproducing the historical control. Replace the generated data and helpers with Unicode 18 property lookups. | Unicode |
| Upstream `ShapingFont`, `ShapePlan`, script and bidi itemizers | Exclude. Own the face binding, feature planning, source map and itemization here. | Planning and layout |
| Remaining Fonts.Lib projects, renderers and all SharpAstro binary packages | Exclude. A small adapter supplies table slices, nominal mapping and advances. | Packaging |

**Twenty files** form the fork. The extra seven are separate in the manifest. Retain the original 27-file comparison as
a frozen research reference even after the production implementation advances. Never compile an upstream tree through a
wildcard or fetch executable build targets.

### Replace the experimental shortcuts

| Prototype | Production change | Regression check |
| --- | --- | --- |
| Make a temporary `LayoutTable` partial by replacing source text | Add a reviewed visitor to the internalized table reader. It yields required and optional features from one selected system. | Spanish in DejaVu selects different GSUB and GPOS systems. Test an absent default too. |
| Recreate concrete names in upstream namespaces | Move the selected code into `Axiotypic.Typography.Internal`, internalize its types and pass explicit face and plan contracts. | Inspect exported types. Compile a consumer that also references upstream SharpAstro without type conflicts. |
| Metric compatibility object and per-plan runners | Share an immutable face and parsed tables. Pass the plan and operation-local buffer to execution. | Verify the face ID and post-substitution advance. Stress plan reuse across callers and locales. |
| Local Unicode 17 helpers and runtime mark categories | Use one provider for joining, combining class, mirror glyphs and mark classification. | Run the four property checks and the shaping suites across both configurations. |
| A failed nested lookup or malformed optional subtable may look like no match | Distinguish no match, unsupported operation, invalid data and exhausted work. Preserve table and lookup context. | Deliberate unsupported and over-budget fixtures must produce the documented diagnostic. |

Keep public API design, feature selection, language mapping, line fitting, fallback and caching
outside the forked files.

## The fork

Make the fork two commits that a reviewer can check by hand, then treat the directory as ordinary source.

1. **Record where it came from.** Add a short provenance file beside the code, under `Internal/SharpAstro/`. It names
   the repository, the full commit, the license hash and the raw relative path and SHA-256 of each of the 20 files,
   taken from the `core` entries of the replay manifest. It is written once and never regenerated.
2. **First commit, unchanged files.** Copy the 20 files as they are, with the upstream notice.
   Exclude the directory from compilation in this commit. A reviewer compares the hashes
   with the provenance file and with the upstream revision. Nothing else is in the commit.
3. **Second commit, mechanical edits.** Change namespaces, accessibility and file layout,
   satisfy the repository's analyzers and bring the files into the build. No behavior changes.
   The targeted cases and the raw 56-case baseline give the same results as the prototype.
4. **Then it is our code.** Every later change is an ordinary reviewed commit with a named
   test. `git log` and `git diff` from the second commit are the register of what we changed
   and why. Keep no parallel change register, staging tree or importer.
5. **Keep the offline checks small.** A test confirms that every file in the directory appears in the notices and that
   nothing else is listed. New code that is not a change to the forked logic belongs outside the directory.

## Taking an upstream change

Read upstream before each release and when a relevant fix is reported. This is reading, with no obligation to follow.

| Situation | Action |
| --- | --- |
| Upstream fixes a defect we share | Port the fix by hand as an ordinary change with its own failing test first. Cite the upstream commit in the message. |
| Upstream adds a capability we want | Treat it as a feature of ours. Estimate it, write the acceptance cases and take what helps. |
| We fix something generic | Offer it upstream when that is cheap. Our release never waits for the answer. |
| Upstream goes quiet or changes direction | Nothing changes here. Stop the reading when it stops paying. |
| Someone proposes replacing our copy with a newer upstream tree | That is a new evaluation, with the full comparison and the [native checkpoint](drawing-typography-plan.md#when-to-reconsider-native-libraries) on the table. It is never a routine refresh. |

Change the forked source, the font reader, Meziantou, the test fonts and the reference generator in separate changes
whenever possible. A necessary coupled change needs an old and new comparison isolating each changed dimension. Never
change a reference value merely to match a new implementation. A change in glyph advance can move every tick on a plot.
Explain such changes to users even if the public signatures are unchanged. Roll back a regression by reverting the
commit and releasing the next shared version.

## Maintenance guide and test

One person maintains the fork for now. Before the first release, write down what that person knows in
`typography/Maintenance.md`, and test that the guide is enough.

The guide covers:

- which file decides each step from text to placed glyphs
- how to find what we changed since the fork, why, and which tests protect it. `git log` holds this, so do not copy it
- how to build, run the tests and read a case that fails
- how to [check and update the reference values](../typography/test/Axiotypic.Typography.Tests/ReferenceValues/README.md#check-or-update-the-values)
- how to [take an upstream change](#taking-an-upstream-change), move to a new Unicode version and carry on if an upstream
  project ends

The owner then tests it in a fresh clone, with only the guide and no copy of the upstream source:

1. Build the family, run its tests and check the reference values.
2. Pick one reference case and explain which file decides each step of its result.
3. Make a small change that the guide does not describe. Say which cases will change before running the tests, and
   compare.
4. Add to the guide whatever was missing, and repeat the step that needed it.

Record the date, the commit, the change from step 3 and what the guide lacked in the pull request that publishes the
packages.

This shows that the guide is complete enough to work from. It does not show that another person could take over. If a
second maintainer joins, ask that person to run the same test.

## Notices and distribution

Review [SharpAstro's license at the pinned revision](https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/LICENSE)
and retain the copyright and [MIT notice](https://opensource.org/license/mit). Follow the
[Collections precedent](../collections/src/Axiotypic.Collections/THIRD-PARTY-NOTICES.txt)
for a file-to-origin list in `THIRD-PARTY-NOTICES.txt` and
[pack the notices](../collections/src/Axiotypic.Collections/Axiotypic.Collections.csproj)
at the NuGet package root. Check the actual archive, including symbols and source references.
The notice stays with the files however far they change.

Review the [Unicode data terms](https://www.unicode.org/license.txt) for the material distributed. Pack the
[DejaVu license](https://dejavu-fonts.github.io/License.html) with the default face package and ship the font file
unmodified. Keep test fonts and UCD fixtures outside the runtime package. Track origin, version, hash and license
per fixture, including modified or subsetted fonts. Treat redistribution, embedding and export as separate decisions.
If a test face cannot be redistributed, replace it with a permitted fixture covering the same semantics and retain
the original as an optional comparison.
