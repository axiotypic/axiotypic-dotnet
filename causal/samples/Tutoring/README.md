# Check the tutoring regressions

Run either program from the root of a checkout with the SDK in `global.json`.

```shell
dotnet run --file causal/samples/Tutoring/Tutoring.cs -c Release --
dotnet fsi causal/samples/Tutoring/Tutoring.fsx
```

Both use four example students and print the same decisions without fitting a model. The middle column checks the
total effect of tutoring on passing. The last column checks whether the predictors are exactly the parents of passing.

```text
Inputs | Total effect | Mechanism
tutoring | OpenBackDoor | OmittedParent(prior), OmittedParent(practice)
tutoring, prior | Pass | OmittedParent(practice)
tutoring, prior, practice | BlockedCausalPath | Pass
tutoring, prior, reply | OutcomeDescendant, OpenedCollider | OmittedParent(practice), UnexpectedInput(reply)
prior, practice | TreatmentAbsent | OmittedParent(tutoring)
```

Practice carries part of the effect of tutoring, so the two checks disagree about including it. The survey reply
comes after both tutoring and the result. Conditioning on it opens a path between its causes.

The table omits coefficient advisories. The [regression guide](../../src/Axiotypic.Causal.Modeling/README.md)
shows how to interpret them and how to check an explicitly requested adjustment set.
