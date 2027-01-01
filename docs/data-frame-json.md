# JSON format of data frames

This page describes the JSON of a data frame, so that a program in any language can read and write it. It also says
[how the format can change](#how-the-format-changes) and what an older reader then does. The
[.NET library](../numerics/src/Axiotypic.DataFrames/README.md#json) has its own guide to the types and methods that use
it.

The format is standard JSON ([RFC 8259](https://www.rfc-editor.org/rfc/rfc8259)) in UTF-8, without comments or trailing
commas. This frame has two columns and three rows. The second column has labels, and its last value is missing:

```json
{
  "name": "visits",
  "col": [
    { "name": "date", "vec": { "d": "date", "l": 3, "v": ["2024-02-29", "2024-03-01", "2024-03-04"] } },
    {
      "name": "reads",
      "lbl": { "d": "na_int32", "l": 2, "v": { "No": 0, "Yes": 1 } },
      "vec": { "d": "na_int32", "l": 3, "v": [1, 0, null] }
    }
  ]
}
```

## Rules for every object

- **Names are exact.** `Vec` is not `vec`.
- **A reader refuses a property that this page does not list,** and a property that occurs twice. It never ignores one.
  [Changes to the format](#how-the-format-changes) depend on this.
- **Order matters in one place.** `d`, the type, comes before `v`, the values. In labels, `l` comes before `v` too. A
  reader accepts any other order. A writer uses the order of the tables below.
- **`l` is the number of entries in `v`.** It is a whole number without a fraction or an exponent: `1`, not `1.0` or
  `1e0`. A reader refuses any other form, and a number that does not match the entries.
- **Text is valid Unicode.** A reader refuses half of a surrogate pair, such as `"\ud800"`, in a name, a label or a
  value.

"Refuses" means that the reader reports an error and returns no data.

## Frame

| Property | Required | Value |
| --- | --- | --- |
| `name` | No | Text or `null`. A writer leaves it out if the frame has no name. |
| `col` | No | An array of [columns](#column). Without it, the frame has no columns. It cannot be `null`. |

Every column has the same number of values. Two columns can have the same name.

## Column

| Property | Required | Value |
| --- | --- | --- |
| `name` | No | Text or `null`. A writer leaves it out if the column has no name. An empty name is still a name. |
| `cat` | No | The [categories](#categories), or `null` for none |
| `lbl` | No | The [labels](#labels), or `null` for none |
| `vec` | Yes | The [values](#values) |

## Values

| Property | Required | Value |
| --- | --- | --- |
| `d` | Yes | The [type](#types) of the values, as text. A reader accepts capital letters too. A writer uses small ones. |
| `l` | No | The number of values. A writer always gives it. |
| `v` | Yes | An array of the values. No value is an array or an object. |

## Types

The first two columns of this table hold every type in the format. Use the second name if a value can be missing. A
missing value is `null`, and only a type that starts with `na_` can have one.

| Type | With missing values | Values | Written as |
| --- | --- | --- | --- |
| `float64` | `na_float64` | 64-bit floating-point numbers | A number, or text for [the three that JSON lacks](#floating-point-numbers) |
| `float32` | `na_float32` | 32-bit floating-point numbers | The same |
| `float16` | `na_float16` | 16-bit floating-point numbers | The same |
| `int64` | `na_int64` | -9223372036854775808 to 9223372036854775807 | A number |
| `int32` | `na_int32` | -2147483648 to 2147483647 | A number |
| `int16` | `na_int16` | -32768 to 32767 | A number |
| `int8` | `na_int8` | -128 to 127 | A number |
| `uint64` | `na_uint64` | 0 to 18446744073709551615 | A number |
| `uint32` | `na_uint32` | 0 to 4294967295 | A number |
| `uint16` | `na_uint16` | 0 to 65535 | A number |
| `uint8` | `na_uint8` | 0 to 255 | A number |
| `decimal` | `na_decimal` | [Exact decimals](#exact-decimals) | A number |
| `date` | `na_date` | Days from 0001-01-01 to 9999-12-31 | Text, `"2024-02-29"` |
| `datetime` | `na_datetime` | [A date and time](#dates-and-times), with or without an offset | Text, `"2024-02-29T09:30:00"` |
| `datetimeoffset` | `na_datetimeoffset` | A date and time with an offset from UTC | Text, `"2024-02-29T09:30:00+01:00"` |
| `datetime64` | `na_datetime64` | -62135596800000 to 253402300799999 milliseconds since the start of 1970 in UTC | A number |
| `bool` | `na_bool` | True and false | `true` or `false` |
| `char` | `na_char` | One UTF-16 code unit that is not half of a pair, so most emoji do not fit | Text |
| `string` | `na_string` | Any text, including empty text | Text |

The type names `int128`, `uint128`, `na_int128` and `na_uint128` are reserved. JSON does not carry these types, and a
reader refuses them.

### Whole numbers

**Read the digits, not a `double`.** A `double` cannot hold every whole number above 9007199254740992 (2^53), so a
parser that turns every number into one changes large values without an error.

A reader also accepts a number with a fraction or an exponent if its value is whole, such as `1.0` or `1e3`. It refuses
`1.5`, a number out of range, and a number in quotes. These rules apply to `datetime64` too.

**The largest value is not available when values can be missing.** `na_int8` ends at 126, and `na_uint8` at 254. The
same holds for every whole-number type and for `na_datetime64`. A reader refuses the largest value there. If you need
it, use a wider type.

### Floating-point numbers

JSON has no number for these three values, so they are text: `"NaN"` (not a number), `"Infinity"` and `"-Infinity"`.
A writer uses these capital letters. A reader accepts any, such as `"nan"` or `"INFINITY"`.

- A reader rounds a number to the nearest one that the type holds. If two are equally near, it takes the one whose last
  binary digit is 0, as IEEE 754 does by default.
- **It rounds once, from the digits in the JSON.** Do not read a `float32` or `float16` as a `double` first. As a
  `float32`, `1.000000059604644775390626` is the next number after 1, but a `double` in between turns it into 1.
- It refuses a finite number that would round to an infinity, such as `1e39` in a `float32`. A number too close to zero
  becomes 0.
- In `na_float64`, `na_float32` and `na_float16`, NaN is a missing value. A writer writes `null`.
- The sign of zero is kept: `-0` is not written as `0`.

### Exact decimals

A decimal is a whole number of at most 79228162514264337593543950335 (2^96 - 1), with a sign, divided by a power of ten
from 10^0 to 10^28. So it has up to 28 digits after the decimal point.

- Zeros at the end are part of the value: `12.50` stays `12.50`. A reader applies an exponent first, so `1250e-2` is
  also `12.50`.
- A reader drops zeros at the end only if the number does not fit with them.
- A reader refuses a number that it would have to round. It also refuses a number in quotes.
- A zero has no sign: `-0.0` becomes `0.0`.
- A writer uses no exponent.

### Dates and times

**`date`** is a year, month and day, each with all its digits. A reader refuses a time, or a day that does not exist,
such as `"2023-02-29"`.

**`datetime`** is a date and time in the form `yyyy-MM-ddTHH:mm:ss`. A fraction of a second can follow, then `Z` for UTC
or an offset. The `T` and `Z` are capital letters.

- A reader also accepts a time without seconds, and a date alone, which means the start of the day. `T24:00:00` is the
  start of the next day.
- A fraction has 1 to 16 digits. The format keeps 7 of them, and a reader drops the rest. A writer drops zeros at the
  end.
- An offset is a sign, two digits for the hours, a colon and two digits for the minutes, such as `+01:00`. A reader
  refuses `+0100`. Some readers accept the hours alone, as in `+01`, but others refuse them, so do not write that.
- An offset is at most 14 hours. The time must be in the years 1 to 9999, both as written and in UTC.
- **Do not write a numeric offset in a `datetime`.** Some readers convert the time to the zone of the computer that they
  run on. Use `Z`, or use `datetimeoffset`.

**`datetimeoffset`** follows the same rules, but the offset is required. A writer uses `+00:00` for UTC, and a reader
accepts `Z` too. **Never leave the offset out.** Some readers then take the offset of the computer that they run on
instead of refusing the text.

### Other spellings of a missing value

A writer always writes `null`. For numbers and `datetime64`, a reader also accepts these texts, with capital or small
letters:

| Types | Text | Meaning |
| --- | --- | --- |
| `float64`, `float32`, `float16` | `"NA"` | NaN |
| `na_` floating-point and whole-number types, and `na_datetime64` | `"NaN"`, `"NA"`, `"NULL"` | Missing |

`na_decimal`, `na_date` and all the other types accept only `null`. In `string` and `na_string`, `"NA"` is ordinary
text.

## Categories

`cat` lists the values that a column can have.

| Property | Required | Value |
| --- | --- | --- |
| `d` | Yes | The type, which must be that of the column's values |
| `l` | No | The number of categories. A writer always gives it. |
| `ord` | No | `true` if the categories have an order, from the lowest to the highest. A writer leaves it out if they do not. |
| `v` | Yes | An array of the categories |

- Every value in the column must be in the list, unless it is missing or NaN.
- The list can have categories that no value uses. It can also have a missing value or NaN, but not if `ord` is `true`.
- No category occurs twice. [Equal values](#equal-values) count as the same.
- An empty list means that the column has no categories, and every value must then be missing or NaN. A writer
  leaves out an empty `cat`, so `ord` is lost with it.

## Labels

`lbl` gives a name to some of the values, for example "Yes" to 1.

| Property | Required | Value |
| --- | --- | --- |
| `d` | Yes | The type, which must be that of the column's values |
| `l` | Yes | The number of labels |
| `v` | If `l` is not 0 | An object. Each property name is a label, and each value is the value that it names. |

No label occurs twice, and no value has two labels. A value in the column does not need a label, and a label can name a
value that the column does not have. A writer leaves out an empty `lbl`.

## Equal values

These rules decide whether two categories or two labeled values are the same, and whether a value is in the categories:

- **Numbers** are equal if they have the same value once the type has rounded them. So `1.0` equals `1.00` as a decimal,
  `0` equals `-0`, and 16777216 equals 16777217 as a `float32`. NaN equals NaN, and missing equals missing.
- **`datetimeoffset`** values are equal if they are the same moment, whatever their offsets.
- **`datetime`** values are equal if they show the same date and time, with `Z` or without.
- **Text** is equal if it has the same code points. A letter with an accent has two spellings in Unicode, and they are
  two different categories.

## Several frames

A collection of frames is an object of its own. A library does not have to support it.

| Property | Required | Value |
| --- | --- | --- |
| `name` | No | Text or `null` |
| `frames` | No | An array of [frames](#frame). Without it, the collection has no frames. It cannot be `null`. |

Two frames can have the same name.

## Limits

The values of a column, its categories and its labels can each have up to 1,048,576 entries. A writer and a reader
refuse more. The format sets no limit on the number of columns or the length of a text, so a program that reads JSON
from someone else should also limit the size of the whole document.

## How the format changes

**The format has no version number.** Each part of a frame says what it is, and a reader refuses what it does not know.
An older reader therefore reports an error for a new part and never misreads it.

| Change | How to make it | What an older reader does |
| --- | --- | --- |
| A new type of value | Give it a new name in `d` | Refuses each frame that has the type. Reads all others. |
| A new property | Write it only in a frame that needs it | Refuses each frame that has the property. Reads all others. |
| A new meaning for an existing name | Never. Use a new name. | Would misread the data, with no error |

`date` and `ord` came later than the rest, and followed the first two rows.

- **A newer reader reads everything that a stable release wrote.** No rule becomes stricter for data that a writer made.
- **The release notes name each new type and property,** and say that older readers refuse it.
- **Update the readers before the writers.** If a server has to serve apps that people update rarely, let it send a new
  type only to the apps that know it. For the others, convert the column to an older type, such as a date to `string`.

Add each change to this page and to the [shared cases](#test-a-library) in the same pull request.

### Why there is no version number

Today's readers refuse a property that they do not know. If writers began to add a version, every reader in use would
refuse every frame, even one with nothing new in it. New names affect only the frames that use them.

The cost is a less helpful error. An older reader says that it does not know a type or a property, and cannot say that a
newer library wrote the frame. [Saved files](saved-files.md#versions) have had a version from the start, so they can use
one.

### A column of an unknown type

**A reader refuses the whole frame.** Otherwise a column could disappear from an analysis without anyone noticing.

A library can also offer to leave out such columns. An app can then still show the rest of a frame after a server adds a
type. If a library offers this:

- The caller asks for it by name, for example with an option or a second method. It is never the default.
- The result lists the name and type of each column that was left out.
- The library refuses to write that result as a frame, because the columns would be lost.
- Everything else that a reader refuses is still an error, including an unknown property.

## Make it smaller

**Compress the JSON.** A web server can do this with gzip, Brotli or Zstandard, and a browser undoes it without extra
code. Other HTTP clients can need a setting. Limit the size after decompression too, because a small document can expand
to a very large one.

**There is no binary form of this format.** We
[compared JSON with MessagePack and Arrow](../numerics/benchmarks/FrameFormats/README.md) for 100,000 rows. With gzip,
MessagePack was 1% larger than JSON for a table of visits, and 9% smaller for numbers that use all their digits. It
would also need a library in each language, and rules of its own for dates and exact decimals. For large tables of
numbers, consider [Arrow](../numerics/src/Axiotypic.DataFrames.Arrow/README.md). It read the second table about five
times as fast as JSON, and other tools already know it.

## Test a library

[json-cases.json](../numerics/test/Axiotypic.DataFrames.Tests/Serialization/Fixtures/json-cases.json) has cases for the
rules on this page. The .NET tests check every case, and the libraries in other languages use the same file. Its
`description` explains the fields. If your library differs from a case, list the difference in its guide.
