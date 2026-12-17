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

A `DiagnosticCode` is three or four uppercase ASCII letters followed by six to eight digits. Converting an
invalid string throws an exception, so use `DiagnosticCode.TryParse` for input you do not control. Comparing a
code with a string never throws. Call `ToString` to get the text of a code.

`System.Text.Json` writes a code as a string and a level by its name in lowercase:

```json
{"code":"SHOP100002","level":"error","message":"Enter a quantity.","field":"quantity"}
```

Reading requires `code`, `level` and `message`. It throws a `JsonException` if one is missing or invalid.

Codes and levels use their own converters, so generated JSON schemas and OpenAPI documents leave their types
open. Describe them with a schema transformer if your clients need the details.

`AddDebug` and `AddTrace` are compiled only into callers that define `DEBUG`.
