# Axiotypic.Notifications.OpenApi

This adapter describes the non-empty `DiagnosticCode` a notification requires. It lists the six lowercase names
that the JSON converter writes for `NotificationLevel`. The schema excludes the empty string that a standalone
`DiagnosticCode.Empty` writes. If your API allows it, override the code schema for that document.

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
