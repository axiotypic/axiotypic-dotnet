# Axiotypic.Statistics.Modeling

Use this package to describe a model, prepare its inputs and predict outcomes from coefficients you supply.
To estimate coefficients from data, pass a specification to a fitting method such as one in
[Axiotypic.Statistics.Regression](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Regression/README.md).

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

## Guides

The documentation site has guides with examples in C# and F#. The examples are programs in
[numerics/samples](https://github.com/axiotypic/axiotypic-dotnet/tree/main/numerics/samples).

- [Build a design matrix][design] turns predictors into columns, and encodes new rows in the same way.
- [Write a model as a formula][formula] lists the operators for series and for the names of columns.
- [Choose a reference level][reference] decides what the coefficients of a category compare.
- [Vary intercepts and slopes by group][varying] describes the groups of a mixed-effects or Bayesian model.
- [Save and load a schema][schema] keeps the columns for another program. Regression can also
  [save a fit](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Regression/README.md#save-and-load-a-fit),
  which includes its schema and groups.
- [Predict from a saved regression][predictor] loads a small file, without the package that fitted the model.
- [State a question in an analysis plan][plan] asks one question of several studies, and checks each of them.
- [Record a run and repeat it][run] saves what each method answered.
- [Replicate a study][replicate] asks the question again with new data.
- [Share a report of a run][share] makes a file for other people from a private record.
- [Predict means and compare profiles][profiles] covers offsets, contrasts and reduced models.
- [Model successes and events][counts] covers binomial, multinomial and Poisson responses, weights for
  rows, and the scales of a prediction.
- [Work with tables of counts][tables] covers labeled tables, class counts with predictors, and log-linear models.

[design]: https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/build-a-design.html
[formula]: https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/write-a-formula.html
[reference]: https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/choose-a-reference-level.html
[varying]: https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/vary-by-group.html
[schema]: https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/save-a-schema.html
[predictor]: https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/predict-from-a-saved-regression.html
[plan]: https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/plan-an-analysis.html
[run]: https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/record-a-run.html
[replicate]: https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/replicate-a-study.html
[share]: https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/share-a-report.html
[profiles]: https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/compare-profiles.html
[counts]: https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/model-counts.html
[tables]: https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/tabulate-counts.html
