# Axiotypic.Localization.Generators

Write a message once in a neutral `.restext` file. The C# generator turns the key into a method and
the placeholders into parameters. The method looks up the translation at run time, so a translator
can change the order of the arguments without changing the call.

## Add a provider

In a .NET 11 project named `Example`, add both packages and the resource files to the project.

```xml
<ItemGroup>
  <PackageReference Include="Axiotypic.Localization.Resources" Version="0.20.0" />
  <PackageReference Include="Axiotypic.Localization.Generators" Version="0.20.0" PrivateAssets="all" />
  <EmbeddedResource Include="Resources/*.restext" />
  <AdditionalFiles Include="Resources/Strings.restext" />
</ItemGroup>
```

Embed every language. Pass only the neutral file to the generator as an additional file.

In `Resources/Strings.cs`, use the project's root namespace followed by the folder name.
The marker class must be top-level, have the same name as the neutral file and live beside it. The build
does not check that its full name matches the embedded file. A mismatch makes each generated method throw
`MissingManifestResourceException`.

```csharp
using Axiotypic.Localization.Resources;

namespace Example.Resources;

internal sealed class Strings;

[ResourceProvider(typeof(Strings))]
internal sealed partial class Messages;
```

In `Resources/Strings.restext`, give each message a C# identifier and a value.

```text
Welcome = Hello, {name}!
Score = {name} scored {points:int} points.
```

In `Resources/Strings.fr.restext`, translate the messages. The second translation puts the score first.

```text
Welcome = Bonjour, {name} !
Score = {points} points pour {name}.
```

Call a generated method with the arguments in the order they first appear in the neutral file.

```csharp
using System.Globalization;
using Example.Resources;

var french = CultureInfo.GetCultureInfo("fr-FR");
var score = Messages.Default.Score("Ada", 12, french);
// 12 points pour Ada.
```

## Provider and key names

Use a non-generic partial class that can be instantiated with `new()`. Records, abstract classes,
static classes, file-local classes and classes inside a file-local type cannot serve as providers.
You can escape a keyword in C# with `@`. For example, the resource type `@string` reads
`string.restext`.

Each key becomes a method. Choose a valid C# identifier distinct from the provider's name. Keys that
differ only by case are duplicates. Start the key at the beginning of the line and put at most one
space before the `=`: the build skips an indented line and keeps extra spaces as part of the key.
The first `=` ends the key, and any other `=` is part of the value.
The provider reserves `Default`, `ResourceManager`, `s_stringsResourceManager`, `LookupCulture`,
`PresentationCulture`, `SetLookupCulture`, `GetString`, `GetStream` and `GetFormattedString`.

## Placeholders and cultures

- `{name}` takes a `ReadOnlySpan<char>`. To format a value, add its type, such as `{points:int}` or
  `{day:DateOnly}`. Spaces around the type are ignored. A numbered placeholder such as `{0}` becomes
  the parameter `arg0`.
- Type names that work alone are the C# keywords, `Guid`, `Uri`, `DateTime`, `DateTimeOffset`,
  `DateOnly`, `TimeOnly` and `TimeSpan`. Give any other type its full name, such as
  `{version:System.Version}`. The text after `:` is always a type, so .NET format strings and
  alignment, such as `{0:N2}` and `{0,10}`, do not work.
- A translation can repeat or move a placeholder. Keep its original name and case. Omit the type or
  keep the original type. Write `{{` and `}}` for literal braces. The build decodes `\u007b` to a single
  brace, which would start a placeholder. Braces inside an argument stay literal.
- Without an explicit culture, the provider looks up the message in the current UI culture and formats
  values in the current culture. The optional last argument overrides both.
- The generator checks the neutral file at compile time. A translation that drops a required parameter,
  adds an unknown placeholder or changes a type throws `FormatException` when the method runs.
  The exception names the key and omits the argument values.

## Diagnostics

| ID | Severity | Cause |
| --- | --- | --- |
| AXRG0001 | Warning | The generator could not read the file |
| AXRG0003 | Error | Empty placeholder |
| AXRG0004 | Error | Missing placeholder name |
| AXRG0005 | Error | Missing type after `:` |
| AXRG0006 | Error | Duplicate key, ignoring case |
| AXRG0007 | Error | Invalid or indented key, reserved name or key matching the provider's name |
| AXRG0008 | Warning | No matching additional file |
| AXRG0009 | Error | Conflicting types for one parameter |
| AXRG0010 | Error | Unclosed opening brace |
| AXRG0011 | Error | Unescaped closing brace |
| AXRG0012 | Error | Invalid placeholder name or index |
| AXRG0013 | Warning | Invalid diagnostic prefix. The generator uses `AXRG` |
| AXRG0014 | Error | Unsupported provider declaration |
| AXRG0015 | Error | Placeholder type that is not a C# type name |

AXRG0002 is retired. It reported a line with more than one `=`, which is now accepted.

## Use existing provider types

The package exposes three MSBuild properties. Leave them unset for the types in
`Axiotypic.Localization.Resources` and the `AXRG` prefix. To use your own types, set their full
metadata names. Use `+` for nested types.

```xml
<PropertyGroup>
  <ResourceProviderAttribute>Example.Text.TextsAttribute</ResourceProviderAttribute>
  <ResourceProviderBase>Example.Text.TextProvider</ResourceProviderBase>
  <ResourceProviderDiagnosticPrefix>EXAMPLE</ResourceProviderDiagnosticPrefix>
</PropertyGroup>
```

The marker attribute takes a `Type` as its first constructor argument. The base class must let the
provider override a protected `ResourceManager` property, set `LookupCulture`, read
`PresentationCulture` and call `GetString(string, CultureInfo?)`. The prefix starts with an ASCII
letter and accepts ASCII letters, digits and underscores after it. The four-digit numbers stay the same.
