# Which variables belong in the model?

The two programs check five regressions of passing on student characteristics. The outcome check asks about
the total effect of tutoring. The mechanism check asks about all the direct causes of passing. The four example
rows supply the input types and encodings for the checks. Neither program fits a model.

From the repository root, run [Tutoring.cs](Tutoring.cs) or [Tutoring.fsx](Tutoring.fsx).

```shell
dotnet run --file causal/samples/Tutoring/Tutoring.cs -c Release --
dotnet fsi causal/samples/Tutoring/Tutoring.fsx
```

Both print the arrows of the graph, then the following decisions. They leave out coefficient advisories so the table
shows the input checks.

```text
Predictors                 Total effect                       Direct inputs
-------------------------  ---------------------------------  -------------------------------------------------
Tutoring                   OpenBackDoor                       OmittedParent (prior), OmittedParent (practice)
Tutoring, prior            Pass                               OmittedParent (practice)
Tutoring, prior, practice  BlockedCausalPath                  Pass
Tutoring, prior, reply     OutcomeDescendant, OpenedCollider  UnexpectedInput (reply), OmittedParent (practice)
Prior, practice            TreatmentAbsent                    OmittedParent (tutoring)
```

Adjusting for prior attainment blocks a path through a common cause. Practice lies on a path from tutoring to
passing. Conditioning on survey reply opens another path because tutoring and passing both affect the reply.
See [the library guide](../../src/Axiotypic.Causal.Modeling/README.md) for interaction terms and aliases.
