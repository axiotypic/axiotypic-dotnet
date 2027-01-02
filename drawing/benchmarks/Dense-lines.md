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
  10,000 segments with two long edges each cross scanlines about 46 million times. Most crossings change nothing, because
  other segments already cover those samples.
- **Round joins use most of the edges.** A segment needs six and a sharp round join about 18 more, but these are short.
  Fewer edges for each join would avoid the limit and save little time.

## The remedy

Keep each segment, join and cap of a long stroke as one small record, and paint the records one at a time into a mask with
one bit for each sample. Blend the mask with the page once, at the end.

- **The same samples.** All parts of a stroke wind the same way, so the stroke covers a sample when any part does. Setting
  a bit twice changes nothing, so a translucent line does not get darker where it crosses itself.
- **Less work.** When every sample in a block of 8 by 1 pixels is covered, later parts skip that block.
- **Fewer records.** A join is one record instead of up to 24 edges. Its edges exist only while it is painted. There is
  nothing to sort.
- **The limits stay.** A record counts as two edges, which is the fewest that it needed before, and takes no more memory.
  The limits on steps, vertices and work in the scanlines stay too.
- **Short paths do not change.** A path with few points keeps the list of edges.

We did not choose to leave out vertices. That changes pixels unless a test proves that the vertex is hidden, and the mask
already makes that test.

## The tolerance

We set this before comparing any images. Against the images from commit 9c7edfb:

- a channel may differ by at most 4 of 255, which is one of the 64 samples in a pixel;
- at most one pixel in 10,000 may differ;
- a picture of a path with few points must be the same in every pixel.
