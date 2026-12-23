# Axiotypic.Notifications

Use a `Notification` to tell a caller what happened during an operation. It has a level, a message and a
diagnostic code, and can name the input field it is about.

```csharp
using Axiotypic.Notifications;

List<Notification> notifications = [];
notifications.AddWarning("SHOP100001", "The voucher has expired.");
notifications.Add(Notification.Error("SHOP100002", "Enter a quantity.") with { Field = "quantity" });

if (notifications.AnyErrors())
{
    Console.WriteLine(notifications.ToDiagnosticString());
}
```

A `DiagnosticCode` is three or four uppercase ASCII letters followed by six to eight ASCII digits.
Use `DiagnosticCode.TryParse` for input you do not control. Equality checks with strings accept invalid
text, but conversions and ordering comparisons require a valid code. Call `ToString` to get its text.

`System.Text.Json` writes a code as a string and a level by its name in lowercase:

```json
{"code":"SHOP100002","level":"error","message":"Enter a quantity.","field":"quantity"}
```

Reading a notification requires a valid `code`, a `level` and a non-empty `message`. A level can be a
case-insensitive name or the corresponding integer from 0 to 5. Missing or invalid values cause a
`JsonException`.

Codes and levels use their own converters, so generated JSON schemas and OpenAPI documents leave their types
open. In ASP.NET Core, add
[Axiotypic.OpenApi](https://github.com/axiotypic/axiotypic-dotnet/blob/main/openapi/src/Axiotypic.OpenApi/README.md)
to describe them.

`AddDebug` and `AddTrace` are compiled only into callers that define `DEBUG`.
