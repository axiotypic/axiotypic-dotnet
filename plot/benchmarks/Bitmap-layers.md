# Dense points as vectors or as an image

`WriteSvg` in [Axiotypic.Plot.Raster](../src/Axiotypic.Plot.Raster/README.md) can draw chosen layers as embedded images.
This comparison shows what that does to the file size, the time to write the file and the time to open it.

Run the [measurement](Axiotypic.Plot.Benchmarks/BitmapLayerMeasurements.cs) from the repository root. To keep the files,
add the path of an existing directory at the end.

```shell
dotnet run --project plot/benchmarks/Axiotypic.Plot.Benchmarks -c Release -- --bitmap-layers
```

The figure is a scatter plot on a 640 by 480 page, with an opacity of 0.3. For zero-based row `i` of `n`, x is
`10 * i / (n - 1)` and y is `2 * x + sin(i)`. One image holds all the points. The resolutions are 150, 300 and 600 pixels
per inch at the size of the page, where an inch is 96 units.

We measured on January 1, 2027, on 4 virtual CPUs of an Intel Xeon at 2.10 GHz, with Ubuntu 24.04 and .NET 11.0.1. It was
a Release JIT build with the default runtime settings. Other computers, data and styles give other results.

## File size

Sizes are in bytes. The SVG holds the PNG as base64 text, which takes four characters for every three bytes. The size of
the SVG includes that text. The gzip column uses `GZipStream` at `CompressionLevel.Optimal`.

| Points | Points drawn as | SVG | SVG, gzip | PNG | PNG as base64 |
| ---: | --- | ---: | ---: | ---: | ---: |
| 100 | vectors | 18,889 | 4,598 | — | — |
| 100 | 150 per inch | 35,899 | 21,057 | 17,231 | 22,976 |
| 100 | 300 per inch | 64,999 | 39,678 | 39,057 | 52,076 |
| 100 | 600 per inch | 139,163 | 77,918 | 94,689 | 126,252 |
| 1,000 | vectors | 70,741 | 12,347 | — | — |
| 1,000 | 150 per inch | 110,819 | 76,742 | 73,422 | 97,896 |
| 1,000 | 300 per inch | 273,995 | 194,401 | 195,804 | 261,072 |
| 1,000 | 600 per inch | 638,175 | 448,512 | 468,947 | 625,264 |
| 10,000 | vectors | 589,277 | 82,853 | — | — |
| 10,000 | 150 per inch | 78,235 | 52,288 | 48,983 | 65,312 |
| 10,000 | 300 per inch | 229,251 | 159,519 | 162,245 | 216,328 |
| 10,000 | 600 per inch | 690,743 | 485,736 | 508,374 | 677,832 |
| 100,000 | vectors | 5,774,699 | 678,870 | — | — |
| 100,000 | 150 per inch | 32,252 | 18,049 | 14,495 | 19,328 |
| 100,000 | 300 per inch | 61,596 | 36,142 | 36,503 | 48,672 |
| 100,000 | 600 per inch | 147,192 | 82,194 | 100,710 | 134,280 |

- At 100 and 1,000 points, every image makes the file larger.
- At 10,000 points, the result depends on the resolution and on compression. Images at 150 and 300 per inch make the
  file smaller, and an image at 600 makes it larger. After gzip, only the image at 150 per inch is smaller.
- At 100,000 points, every image makes the file smaller, with or without gzip.

More points do not always make a larger image. At 100,000 points the cloud is almost one flat color, which compresses
well. At 1,000 points there are many separate edges.

## Time to write and to open

The time to write is the median of five runs in one process after two warm-up runs. It starts with a finished layout
and writes to `Stream.Null`, so it leaves out the disk.

The time to open is a separate check, because it needs a browser. Chromium 159 loaded each file from disk in a new page
of 640 by 480 and took a screenshot. Each time is the median of seven rounds after one that we discarded. An almost
empty page took 40 ms with one screen pixel per unit and 56 ms with two.

| Points | Points drawn as | Write (ms) | Open, one pixel per unit (ms) | Open, two pixels per unit (ms) |
| ---: | --- | ---: | ---: | ---: |
| 100 | vectors | 0.3 | 56 | 59 |
| 100 | 150 per inch | 21.7 | 54 | 58 |
| 100 | 300 per inch | 81.3 | 51 | 73 |
| 100 | 600 per inch | 320.0 | 91 | 107 |
| 1,000 | vectors | 0.5 | 56 | 77 |
| 1,000 | 150 per inch | 33.0 | 53 | 73 |
| 1,000 | 300 per inch | 112.6 | 58 | 76 |
| 1,000 | 600 per inch | 414.9 | 109 | 144 |
| 10,000 | vectors | 3.2 | 189 | 228 |
| 10,000 | 150 per inch | 67.4 | 49 | 60 |
| 10,000 | 300 per inch | 196.3 | 59 | 92 |
| 10,000 | 600 per inch | 612.9 | 121 | 144 |
| 100,000 | vectors | 30.8 | 2,301 | 2,627 |
| 100,000 | 150 per inch | 406.8 | 54 | 58 |
| 100,000 | 300 per inch | 915.4 | 53 | 72 |
| 100,000 | 600 per inch | 2,076.0 | 80 | 106 |

Every image took longer to write than the vectors, because we have to draw it and compress it. At 100 and 1,000 points
the images opened at most a few milliseconds faster, and the largest image opened more slowly. At 10,000 points they
opened up to four times faster. At 100,000 points they opened more than 20 times faster.

## Points with an outline take longer

These points have no title. A layer with a title appears in the legend, and its points then have an outline in a second
color. In a trial with 10,000 points at 300 pixels per inch, the image took 115 ms without the outline and 2,763 ms with
it. PNG output uses the same renderer, so it has this cost too.

## Does the image look the same?

Our [tests](../test/Axiotypic.Plot.Tests/BitmapLayerTests.cs) draw the file with the images and the original figure
with our own renderer and compare every pixel. We set the limits first. Each layer may add a difference of one level of
255, and at most 0.1% of the pixels may differ by up to four more levels.

In Chromium we compared screenshots of the vector file and the files with images, for 1,000 and 10,000 points at 1, 1.5,
2 and 3.125 screen pixels per unit. We set no limit for this check. The mean difference was at most 0.54 levels of 255.
The largest difference in one pixel was 72 levels. It came from an image at 150 per inch on a screen with twice that
resolution, where the browser has to enlarge the image. When the image and the screen both had 300 pixels per inch, the
mean was at most 0.20 and the largest difference was 24.
