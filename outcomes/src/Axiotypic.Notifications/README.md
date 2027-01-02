# Axiotypic.Notifications

Use a `Notification` to tell a caller what happened during an operation. It has a level, a message and a
diagnostic code, and can name the input field it is about.

```csharp
using Axiotypic.Notifications;

// Codes that you write yourself. FromString throws if you mistype one.
var voucherExpired = DiagnosticCode.FromString("SHOP100001");
var quantityMissing = DiagnosticCode.FromString("SHOP100002");

List<Notification> notifications = [];
notifications.AddWarning(voucherExpired, "The voucher has expired.");
notifications.Add(Notification.CreateError(quantityMissing, "Enter a quantity.") with { Field = "quantity" });

if (notifications.AnyErrors())
{
    Console.WriteLine(notifications.ToDiagnosticString());
}
```

If the text of a code comes from outside your program, use `TryParse` and handle a refusal before you create the
notification:

```csharp
var invalidReply = DiagnosticCode.FromString("SHOP100003");
string? text = Console.ReadLine();

if (DiagnosticCode.TryParse(text, out var code))
{
    notifications.AddError(code, "The payment service refused the order.");
}
else
{
    notifications.AddError(invalidReply, "The payment service sent an invalid code.");
}
```

`ToString` and `ToDiagnosticString` do not escape messages. If a message can hold text from outside your program,
escape its control characters before you write it to a terminal or a log. Otherwise, one message can look like several.

## Codes and text

A `DiagnosticCode` is three or four uppercase ASCII letters followed by six to eight ASCII digits. Call `ToString` to
get its text. To get a code from text, choose a method by where the text comes from:

| Call | Use it for | Null text | Invalid text |
| --- | --- | --- | --- |
| `DiagnosticCode.TryParse(text, out var code)` | Input that you do not control | Returns false | Returns false |
| `DiagnosticCode.FromString(text)` | A constant that you wrote | `ArgumentNullException` | `ArgumentOutOfRangeException` |
| `DiagnosticCode.ParseInvariant(text)` | Input where you want a format error | `ArgumentNullException` | `FormatException` |

`Parse(text)` does the same as `ParseInvariant(text)`, but the .NET analyzer rule CA1305 reports it.

C# and F# also convert a string to a code where a method takes a code, as in `notifications.AddWarning(text, message)`.
The conversion does the same as `FromString`, so it can throw although the call shows no sign of it. The methods and the
constructor of `Notification` that take a string for the code throw in the same way.

An operation on a code and a string treats invalid text in one of two ways:

| Operation in C# | Null or invalid text | Reason |
| --- | --- | --- |
| `code == text`, `code.Equals(text)` | The result is false | Equality compares the characters and creates no code |
| `code < text`, `code.CompareTo(text)` | Throws, as `FromString` does | Only two codes have an order, so C# converts the text |
| `DiagnosticCode code = text` | Throws, as `FromString` does | A code always holds valid text, unless it is empty |

The exception is `DiagnosticCode.Empty`, the default value. It equals both null and empty text. For a nullable
`DiagnosticCode?`, only a missing code equals null text. A notification rejects an empty code.

In F#, `code = text` converts the text first, so invalid text throws. The compiler gives warning FS3391 there. Use
`code.Equals text` to compare, and `TryParse` to read a code:

```fsharp
match DiagnosticCode.TryParse text with
| true, code -> notifications.AddError(code, "The payment service refused the order.")
| false, _ -> notifications.AddError(invalidReply, "The payment service sent an invalid code.")
```

## JSON

`System.Text.Json` writes a code as a string and a level by its name in lowercase:

```json
{"code":"SHOP100002","level":"error","message":"Enter a quantity.","field":"quantity"}
```

Reading a notification requires a valid `code`, a `level` and a non-empty `message`. A level can be a case-insensitive
name or the corresponding integer from 0 to 5. Missing or invalid values cause a `JsonException`.

In a dictionary, use level names as keys. The converter rejects numeric keys such as `"2"`. The JSON form of
`DiagnosticCode.Empty` is `""`, both on its own and as a key.

If your `JsonSerializerOptions` hold a converter for all enums, such as `JsonStringEnumConverter`, it replaces the one
for levels. A level is then written as that converter writes it, for example as `Error`.

Codes and levels use their own converters, so generated JSON schemas and OpenAPI documents leave their types
open. In ASP.NET Core, add
[Axiotypic.Notifications.OpenApi](https://github.com/axiotypic/axiotypic-dotnet/blob/main/outcomes/src/Axiotypic.Notifications.OpenApi/README.md)
to describe them.

## Debug and trace notifications

Unless the calling code defines `DEBUG`, the compiler omits calls to `AddDebug` and `AddTrace` and skips their arguments.
The factories `Notification.CreateDebug` and `Notification.CreateTrace` always run when called.

## Update calls from version 0.28.0

After version 0.28.0, the six methods that make a notification start with `Create`. They only make an object, and nothing
is reported until you add it to a result. The old names, such as `Notification.Error`, could read as if they reported an
error. The arguments, results and exceptions are the same.

| Up to 0.28.0, in C# and F# | Now |
| --- | --- |
| `Notification.Trace(code, message)` | `Notification.CreateTrace(code, message)` |
| `Notification.Debug(code, message)` | `Notification.CreateDebug(code, message)` |
| `Notification.Information(code, message)` | `Notification.CreateInformation(code, message)` |
| `Notification.Warning(code, message)` | `Notification.CreateWarning(code, message)` |
| `Notification.Error(code, message)` | `Notification.CreateError(code, message)` |
| `Notification.Critical(code, message)` | `Notification.CreateCritical(code, message)` |

Update every Axiotypic package that you use to the same version, rename each call and rebuild your code. Code compiled
with an old name fails with the new package. The methods that add to a collection, such as `AddError`, keep their names.
