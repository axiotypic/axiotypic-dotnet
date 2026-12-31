# Default color scales

A color scale turns a number into a color. [ColorStops.cs](ColorStops.cs) makes the 17 stops of each default scale, and
[ColorLevels.cs](../src/Axiotypic.Plot/ColorLevels.cs) holds a copy. There is one scale from low to high and one with a
middle value, each for a light and a dark page. To list the stops with their measurements, run this from the repository
root.

```shell
dotnet run --file plot/eng/ColorStops.cs --
```

## How the stops are made

The [recipes](ColorScales.cs) choose even steps of CIELAB lightness. The hue and the strength of a color are set in
OKLab. A color that sRGB cannot show is weakened until it can. No published color table was copied.

Values stand out more from the page as they rise, or as they move away from the middle. High values are therefore dark
on a light page and light on a dark page. To make them dark on both, reverse the stops of the dark scale from low to
high, here and in the library.

## The limits

[The tests](../test/Axiotypic.Plot.Tests/ColorLevelsTests.cs) check these limits on nine stops of each scale, which are
every second one. Contrast is checked on all 17. The limits were set before the scales were measured.

| Measure | Limit | Low to high, light | Low to high, dark | Middle, light | Middle, dark |
| --- | ---: | ---: | ---: | ---: | ---: |
| Furthest step of lightness from the average step | at most 25% | 3.3% | 2.7% | 3.0% | 1.3% |
| Smallest difference between neighbors, full color vision | at least 3.0 | 4.49 | 6.21 | 7.42 | 7.71 |
| The same, simulated protan vision | at least 3.0 | 4.24 | 6.09 | 6.95 | 7.43 |
| The same, simulated deutan vision | at least 3.0 | 3.89 | 6.33 | 7.12 | 7.73 |
| The same, simulated tritan vision | at least 3.0 | 3.67 | 4.10 | 7.09 | 5.77 |
| Smallest contrast with the page | at least 3 | 3.13 | 3.32 | 3.15 | 3.29 |
| Difference in lightness between the two sides | at most 2 | | | 0.14 | 0.14 |
| Smallest difference between the two sides | at least 10 | | | 28.8 | 24.5 |

**Only the contrast limit has a source.** It is the 3 to 1 of
[WCAG success criterion 1.4.11](https://github.com/w3c/wcag/blob/main/guidelines/sc/21/non-text-contrast.html). The
limits of 25%, 3.0, 2 and 10 are judgments. No standard or study sets them.

The scale from low to high was chosen from six pairs of hues by the same limits. The recipes hold only the chosen pair.

## What the measurements rest on

- **Differences** are CIEDE2000. The code agrees with the 34 published pairs in the
  [test data of scikit-image](https://github.com/scikit-image/scikit-image/blob/v0.26.0/tests/skimage/color/ciede2000_test_data.txt).
- **Color blindness** uses the matrices for severity 1.0 in
  [machado2010.py](https://github.com/colour-science/colour/blob/v0.4.7/colour/blindness/datasets/machado2010.py), a
  file of a Python color library that attributes them to Machado. They apply to linear light here. The library warns that
  the matrix for tritan vision is an approximation.
- **OKLab** uses the numbers in
  [the code of its author](https://github.com/bottosson/bottosson.github.io/blob/7561fbab5/misc/ok_color.h).

The [notice](THIRD-PARTY-NOTICES.txt) has the licenses of the color blindness matrices and of OKLab.

These numbers predict which colors look different. They are not a test with readers. Small markers are harder to compare
than large areas. The data table gives the exact values.
