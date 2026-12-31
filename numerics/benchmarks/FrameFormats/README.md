# JSON, MessagePack or Arrow for a data frame

**Compress the JSON, and use Arrow for large tables of numbers. We do not need a MessagePack format.** With gzip, a
table of study visits was the same size in every format, within 4%. MessagePack helped most with numbers that use all
their digits, and there Arrow was smaller still.

[Run.cs](Run.cs) writes and reads each frame in four formats, and compresses each one with gzip, Brotli and Zstandard:

- **JSON** is the [format of data frames](../../../docs/data-frame-json.md).
- **MessagePack** is a binary form of JSON. This version has the same properties and values as the JSON.
- **Packed MessagePack** stores a column of numbers or dates as one block of bytes, and a category as its position in
  the list. A reader in another language would need our description to understand it.
- **Arrow** is the [Arrow stream](../../src/Axiotypic.DataFrames.Arrow/README.md) that the library already writes.

## Results for 100,000 rows

Sizes are in thousands of bytes. Times are in milliseconds, and are medians of 15 rounds. They include the compression.

**Visits** have a participant number, a date, a site, an age, a score with one decimal place and some gaps, and a flag:

| Format | Size | With gzip | Write with gzip | Read with gzip |
| --- | ---: | ---: | ---: | ---: |
| JSON | 4,342 | 583 | 109 | 45 |
| MessagePack | 3,521 | 589 | 84 | 26 |
| Packed MessagePack | 2,600 | 569 | 74 | 9 |
| Arrow | 2,827 | 588 | 91 | 17 |

**Draws** have four columns of random numbers that use all their digits, as the draws of a Bayesian model do:

| Format | Size | With gzip | Write with gzip | Read with gzip |
| --- | ---: | ---: | ---: | ---: |
| JSON | 7,853 | 3,611 | 241 | 103 |
| MessagePack | 3,600 | 3,274 | 92 | 18 |
| Packed MessagePack | 3,200 | 3,070 | 83 | 17 |
| Arrow | 3,201 | 3,071 | 89 | 20 |

[results.csv](results.csv) also has 20 and 1,000 rows, Brotli and Zstandard. With 20 visits, gzip brought the JSON from
1,279 bytes to 450 and the MessagePack from 994 to 475. Zstandard was the fastest to write in every format. It wrote the
JSON of the visits in 35 ms, and the result was 13% larger than with gzip.

## Why not MessagePack

- **It saves little.** With gzip, it was 1% larger than JSON for visits and 9% smaller for draws.
- **It reads faster, but so does Arrow.** For draws with gzip, MessagePack took 18 ms, Arrow 20 ms and JSON 103 ms. This
  matters for a large table, and little for one of 1,000 rows.
- **It does not remove the need for our rules.** MessagePack has no exact decimal and no date without a time. We would
  have to describe those, test them and support them in each language, beside the JSON.
- **Each library would need a MessagePack reader,** either as a dependency or written by us. JSON readers and gzip come
  with the browser and with most platforms.
- **Other tools do not know it as a table.** Python, R and databases read Arrow.

Arrow has a cost too. The TypeScript, Kotlin and Swift libraries cannot read it today, and it has
[type rules of its own](../../src/Axiotypic.DataFrames.Arrow/README.md#type-rules).

Reconsider this if an app has to load tables of numbers that are too slow as compressed JSON, and cannot use an Arrow
library. The measurement to beat is Arrow with the same compression.

## Limits of this comparison

- The data is made up. Real columns repeat more or less than these, and that changes how well they compress.
- The MessagePack code in [MessagePack.cs](MessagePack.cs) handles only the types in this study, and checks less than
  the JSON reader does. A complete reader would be slower. Its files were read back with the Python library `msgpack`
  1.x, which gave the values in the JSON and wrote files of the same size.
- The times are for .NET on one machine: 4 cores of an Intel Xeon at 2.60 GHz, Linux x64, .NET 11.0.1 and SDK 11.0.101.
  A second run gave the same sizes, and times within 18%. Phones and browsers can rank the formats in another way.

## Run it again

It takes about a minute:

```shell
dotnet run --file numerics/benchmarks/FrameFormats/Run.cs -c Release > results.csv
```

Add `-- DIRECTORY` to keep the files without compression. Each file is read back and compared with the original frame.
