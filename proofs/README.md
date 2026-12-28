# Proofs

These are proofs in [Lean](https://lean-lang.org/), a language in which a small program checks every step of a proof. A
test covers the inputs that it tries. A proof covers every input that meets its stated conditions.

| Proof | What it shows | The C# that it models |
| --- | --- | --- |
| [Leapfrog](Axiotypic/Bayesian/Leapfrog.lean) | A step of size -h undoes a step of size h, for any gradient function. A step preserves volume for any measurable gradient function, right or wrong. | [`LeapfrogIntegrator.TryStep`](../bayesian/src/Axiotypic.Statistics.Bayesian/Sampling/LeapfrogIntegrator.cs) |
| [BoundedRandom](Axiotypic/Numerics/BoundedRandom.lean) | For each result below `maxExclusive`, the code keeps exactly ⌊2³² / `maxExclusive`⌋ of the 2³² possible words. If every word is equally likely, a word that it keeps is equally likely to give each result. | [`NextUInt32(maxExclusive)`](../numerics/src/Axiotypic.Numerics/RandomNumbers/RandomSourceExtensions.cs) |

Measurable is a weak condition. Every continuous function meets it, for example.

## What the proofs do not show

- **They do not read the C#.** Someone wrote each Lean model by hand from the code. If the model has a mistake, or the
  code changes and the model does not, the theorems can still pass. For example, both theorems about leapfrog also hold
  for a step that doubles its two changes to the momentum. So each file also checks its model against the inputs and
  answers of a C# test. That catches some differences between the model and the code, but not all.
- **Leapfrog uses exact real numbers.** The code uses `double`, which rounds, so a step back need not return exactly to
  the start. The model also leaves out the steps that the code rejects because a value is not finite.
- **BoundedRandom models one draw of 32 bits.** It uses the same wrapping 32-bit and 64-bit integers as the code. It does
  not model the loop that draws again after a rejected word, or the shortcut for a `maxExclusive` of 1.
- **BoundedRandom covers only part of `NextUInt64(maxExclusive)`.** Below 2³² it calls `NextUInt32(maxExclusive)`, so the
  proof covers that part. At exactly 2³² it returns one 32-bit word. Only above 2³² does it use the same method with
  64-bit words. The theorem `card_hits` covers the count for those, but nothing here models their arithmetic on machine
  integers.

## Check the proofs

Install [elan](https://github.com/leanprover/elan), which downloads the version of Lean that `lean-toolchain` names. You
need about 8 GB of disk space, most of it for the compiled files of
[Mathlib](https://github.com/leanprover-community/mathlib4), the library of mathematics that the proofs use.

```shell
cd proofs
lake exe cache get
lake build
```

The [proofs workflow](../.github/workflows/proofs.yml) does the same when a pull request changes a file here. The .NET
build and tests do not need Lean.

## Change or add a proof

- **Change the model with the code.** A comment in the C# points to its proof. When you change that code, change the
  definitions in the model first, then repair the proof. If the numbers in the C# test change, change the `example` in the
  proof too.
- **Put a new proof in `Axiotypic/<Family>/`.** The build finds every file there. Name the C# member that it models, and
  say what the model leaves out. Add an `example` that shares its inputs and answers with a C# test.
- **Leave no gap.** Lean accepts `sorry` in place of a proof with only a warning, so the build treats warnings as errors.
- **Fix the axioms.** End the file with `#guard_msgs in` and `#print axioms` for each main theorem, as the present files
  do. The build then fails if a proof starts to depend on anything beyond Lean's three standard axioms.
- **Move to a new version.** Set the same release in `lean-toolchain` and `lakefile.toml`, then run `lake update`.
