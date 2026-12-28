# Five figures from one Bayesian analysis

How well does a straight line describe 50 daily readings? The [C# program](Gallery.cs) uses
[GalleryFigures.cs](GalleryFigures.cs) to fit the line and draw the figures. The [F# script](Gallery.fsx)
fits the same models with the same seeds. Both write SVG files with titles and text descriptions, and print the path, title
and description of each.

Run these commands from the repository root with the .NET SDK that `global.json` names.

```sh
dotnet run --file bayesian/samples/Gallery/Gallery.cs -c Release -- artifacts/plots/csharp
dotnet fsi bayesian/samples/Gallery/Gallery.fsx artifacts/plots/fsharp
```

Omit the output directory to write all five SVGs to `artifacts/plots` under the current working directory.

The readings are synthetic. Time runs from −0.98 to 0.98. The center and slope have independent normal priors
with mean zero and standard deviation 2. The main fit assumes normal errors with standard deviation 0.8.
Each fit keeps 250 draws from each of four chains after 250 warm-up steps.

## Chain ranks

Each curve shows one chain's share of slope draws up to each pooled rank. All four curves stay inside the
simulated 95% band. Use the sampler diagnostics as well when assessing a fit.

![Four slope rank curves between the two limits of the reference band](images/rank.png)

## Means and credible intervals

Each row gives the fitted mean for one day, starting at day zero. The line spans the central 90% credible
interval for the trend. It is narrowest near the middle of the series. A future reading also includes noise.

![Fifty labeled rows with increasing means and wider intervals near the two ends](images/forest.png)

## Model ranking

Changing the noise standard deviation to 0.4 or 1.6 lowers the estimated predictive accuracy. The points show
differences in expected log predictive density (ELPD) from the best model. Each line extends one paired standard
error in each direction. The WAIC scores have three warnings, so treat the ranking with caution.

![Moderate noise ranks first, followed by high noise and low noise](images/compare.png)

## Observed and simulated densities

The thick dashed line estimates the density of the 50 readings. Each thin line uses a complete simulated series
of 50 readings. The observed curve runs through the middle of the 50 simulations near the peak.

![Thick orange observed density among fifty thin teal simulated densities](images/densities.png)

## Predictive PIT values

Each step shows the share of probability integral transform (PIT) values at or below the horizontal coordinate.
The diagonal shows the uniform reference. Points mark the three observations that contribute most to the
calibration test. These predictions reuse the observations that fitted the line.

![Empirical distribution near the diagonal with three marked observations in the lower tail](images/pit.png)
