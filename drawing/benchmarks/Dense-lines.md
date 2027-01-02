# Long, dense lines as PNG

The [line benchmark](DenseLines.cs) writes PNG images of 1280 by 960 pixels. Run it from the repository root.

```shell
dotnet run --file drawing/benchmarks/DenseLines.cs -c Release --
```

"Noise" has independent uniform values. "Walk" is the running total of independent normal steps. Each time is the median
of three runs after two warm-up runs, in one process with the default JIT settings. The machine is a shared Linux x64
virtual machine with four cores and .NET 11.0.1.

## Where the time went

We measured commit 9c7edfb with timers around each phase. For this measurement only, we raised the limit of two million
edges so that the longest line could finish. Times are in milliseconds.

| Line | Edges | Edges for each value | Build the outline | Sort the edges | Fill the pixels | Whole PNG |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Noise, 1,000 values | 23,479 | 23.5 | 1 | 1 | 79 | 151 |
| Noise, 10,000 values | 237,533 | 23.8 | 12 | 19 | 560 | 631 |
| Noise, 100,000 values | 2,365,853 | 23.7 | 138 | 237 | 5,029 | 5,399 |
| Walk, 10,000 values | 196,799 | 19.7 | 11 | 14 | 41 | 126 |
| Walk, 100,000 values | 1,984,911 | 19.8 | 94 | 201 | 134 | 477 |

The rest of the time goes mostly to compressing the PNG.

- **Filling takes most of the time for noise.** A segment is about 287 pixels tall, and each pixel has eight scanlines.
  10,000 segments with two long edges each cross scanlines about 46 million times. Most crossings change nothing,
  because other segments already cover those samples.
- **Round joins use most of the edges.** A segment needs six and a sharp round join about 18 more, but these are short.
  Fewer edges for each join would avoid the limit and save little time.

## The remedy

Keep each segment, join and cap of a long stroke as one small record, and paint the records one at a time into a mask
with one bit for each sample. Blend the mask with the page once, at the end.

- **The same samples.** All parts of a stroke wind the same way, so the stroke covers a sample when any part does.
  Setting a bit twice changes nothing, so a translucent line does not get darker where it crosses itself.
- **Less work.** When every sample in a block of 8 by 1 pixels is covered, later parts skip that block. This needs the
  right order. Our first version followed the line from left to right and skipped nothing, because one side of each
  segment faces a part of the page that no segment has reached yet. Painting every 64th segment first, and then the ones
  between them, fills the blocks early.
- **Fewer records.** A sharp round join is one record instead of about 18 edges. Its edges exist only while it is
  painted, and there is nothing to sort.
- **The limits stay.** A record counts as two edges, which is the fewest that it needed before, and takes no more
  memory. A join whose corners are level has no edges and covers nothing, so it gets no record. The limits on steps,
  vertices and work in the scanlines stay too.
- **Short paths do not change.** A path with fewer than 256 points keeps the list of edges, and so does one with extreme
  coordinates.

We did not choose to leave out vertices. That changes pixels unless a test proves that the vertex is hidden, and the
mask already makes that test.

## The tolerance

We set this before comparing any images. Against the images from commit 9c7edfb:

- a channel may differ by at most 4 of 255, which is one of the 64 samples in a pixel on an opaque page;
- at most one pixel in 10,000 may differ;
- a picture of a path with few points must be the same in every pixel.

The comparison uses the channels as the renderer writes them, where the color is not multiplied by the alpha. On a
transparent page this is stricter than one sample. A pixel that gains its first sample goes from a color of zero to the
full color of the pen, and would fail.

## The results

We compared 2,400 random pictures with the images from the old code, 81 million pixels in all, and **no pixel
differed**. They cover solid, dashed and translucent lines, every cap and join, sharp turns, repeated points, curves,
clips and turned, mirrored or sheared pictures. 240 of them have paths with few points. The comparison needs the old
code, so it is not part of the tests. [`LongStrokeTests`](../test/Axiotypic.Drawing.Tests/LongStrokeTests.cs) instead
compares the two ways of painting that the renderer now has.

Times for the whole PNG, in milliseconds, from the benchmark run twice before and twice after the change in turn. Each
entry is the mean of the two medians.

| Picture | Before | After |
| --- | ---: | ---: |
| Line, noise, 100 values | 93 | 95 |
| Line, noise, 1,000 values | 153 | 144 |
| Line, noise, 10,000 values | 644 | 178 |
| Line, noise, 100,000 values | Fails | 336 |
| Line, walk, 10,000 values | 130 | 105 |
| Line, walk, 100,000 values | 499 | 251 |
| Points, 100,000 values | 645 | 608 |

- **The order matters.** These are the times to paint only the line, without the page or the PNG. In the order of the
  path, 10,000 values took 403 ms and 100,000 took 3,959 ms. Painting every 32nd segment first took 116 ms and 303 ms.
  Every 64th, which we use, took 116 ms and 261 ms.
- **Few values gain little.** With 1,000 values, few blocks fill up, so there is little to skip. The differences for 100
  values and for the points are within the noise of the machine, because neither uses the new code.
- **Very fine, level lines on a huge page are slower.** 60,000 nearly level segments a third of a pixel wide, on a page
  of 37 million pixels, took 941 ms to paint instead of 741 ms. Such thin segments seldom fill a block. In the other
  cases that we timed, the new code was about as fast or faster.
- **Dashes can still reach the limit.** Each dash adds a segment and its caps. A noise line with 10,000 values, round
  caps and short dashes still needs too many edges.
