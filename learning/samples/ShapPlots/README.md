# Plot contributions to a prediction

Use the same nine training rows and two predictions as [FormulaShap](../FormulaShap/README.md).
The program fits the model once and uses the same explanation for both figures.

## Run the sample

Run [ShapPlots.cs](ShapPlots.cs) or [ShapPlots.fsx](ShapPlots.fsx) from the repository root
with the SDK in `global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file learning/samples/ShapPlots/ShapPlots.cs -c Release --
dotnet fsi learning/samples/ShapPlots/ShapPlots.fsx
```

Each program writes two SVG files to `artifacts/learning`. To choose another directory, pass its path
after `--` in the C# command or after the script name in the F# command.

## Read the figures

In `waterfall.svg`, follow the prediction for age 12 and group B from top to bottom. The mean chance of
success across the nine rows is 46.67%. Age adds 18.28 percentage points. Group adds 5.05 points.
The bars meet at 64.95% and end at the prediction of 70%.

![Age and group both raise the prediction from the reference mean of 46.67%.](images/waterfall.png)

In `distribution.svg`, each input has two dots. The dots to the right of zero are for age 12 and group B.
The dots to the left are for age 8 and group A. The number next to each input gives the mean size of its
contributions, ignoring their signs. For age this is (18.28 + 13.22) / 2 = 15.75 percentage points.

![Age has a mean absolute contribution of 15.75 points and group has 9.08 points.](images/distribution.png)

The [plotting guide](../../src/Axiotypic.MachineLearning.Explainability.Plot/README.md) shows how to read the values
behind each mark. [PosteriorShap](../PosteriorShap/README.md) estimates uncertainty for the first prediction.
