# Axiotypic.Notifications.OpenApi

A `DiagnosticCode` is a string. The schema accepts the empty string for `DiagnosticCode.Empty`, but requires a nonempty
code in a `Notification`. For `NotificationLevel`, the schema lists the six strings the converter writes. This adapter
has no dependency on Values or Globalization.

In ASP.NET Core, register the schemas for each document. In C# use

```csharp
using Axiotypic.Notifications.OpenApi;

builder.Services.AddOpenApi(options => options.AddNotificationSchemas());
```

In F# use

```fsharp
open Axiotypic.Notifications.OpenApi
open Microsoft.Extensions.DependencyInjection

builder.Services.AddOpenApi(fun options -> options.AddNotificationSchemas() |> ignore) |> ignore
```

You can chain registrations for several families. To register all of them with one call, use
[Axiotypic.OpenApi](https://github.com/axiotypic/axiotypic-dotnet/blob/main/openapi/src/Axiotypic.OpenApi/README.md).
The same guide shows how to override the schemas with `MapType` and `MapConverter`.
