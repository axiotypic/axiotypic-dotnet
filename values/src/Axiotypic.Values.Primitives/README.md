# Axiotypic.Values.Primitives

Use `AsciiString` to validate ASCII input and work with its bytes. Parsing rejects characters
outside ASCII. A slice shares the original storage.

```csharp
using Axiotypic.Values.Primitives;

if (AsciiString.TryParse("ABC-123", out var code))
{
    var prefix = code.Slice(0, 3);
    Console.WriteLine(Convert.ToHexString(prefix.AsBytes())); // 414243
}
```

The package also provides binary values, span serialization interfaces and repeatable hashes.
Base62 preserves leading zero bytes. Use it for short values: encoding time grows with the square of
the length, and decoding accepts up to `Base62Converter.MaxDecodeLength` characters. Check the encoded
length before relying on a round trip for large inputs.

The default `RepeatableHash64Provider` in `Axiotypic.Values.Primitives.Hashing` uses XxHash3.
Use it for repeatable, non-cryptographic hashing. Keep the same provider when comparing stored hashes.
The results of `Combine` and `CombineHashCodes` depend on the order and the number of the hash codes.
