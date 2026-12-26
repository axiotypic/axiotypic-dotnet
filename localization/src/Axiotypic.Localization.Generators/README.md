# Axiotypic.Localization.Generators

Write a message once in a neutral `.restext` file. The C# generator turns the key into a method and
the placeholders into parameters. The method looks up the translation at run time, so a translator
can change the order of the arguments without changing the call.

## Add a provider

In a .NET 11 project named `Example`, add both packages and the resource files to the project.

```xml
<ItemGroup>
  <PackageReference Include="Axiotypic.Localization.Resources" Version="0.22.0" />
  <PackageReference Include="Axiotypic.Localization.Generators" Version="0.22.0" PrivateAssets="all" />
  <EmbeddedResource Include="Resources/*.restext" />
  <AdditionalFiles Include="Resources/Strings.restext" />
</ItemGroup>
```

Embed every language. Pass only the neutral file to the generator as an additional file.

In `Resources/Strings.cs`, use the project's root namespace followed by the folder name. Put a non-generic marker class
beside the neutral file and give them the same name. With the default build settings, use a top-level class so that its
full name matches the embedded resource name. The generator cannot check this match. If the names differ, a lookup can
throw `MissingManifestResourceException`.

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

Use a non-generic partial class that can create its own default instance with `new()`. Records, abstract classes and
static classes cannot serve as providers. If you nest the provider, mark each containing type `partial`. The generator
writes a separate file, so it cannot use file-local types. You can escape a keyword in C# with `@`. For example, the
marker `@string` reads `string.restext`.

Each key becomes a method. Use an unescaped C# identifier distinct from the provider's name. Keys that differ only by
case are duplicates. Start the key at the beginning of the line and put at most one space before the `=`. The build
skips indented lines and keeps extra spaces as part of the key. Only the first `=` separates the key from its value.

The generator reserves `Default`, `ResourceManager`, `s_stringsResourceManager` and `SetLookupCulture` for its own
members. Avoid those names for both providers and keys. Keys also cannot be `LookupCulture`, `PresentationCulture`,
`GetString`, `GetStream` or `GetFormattedString`. The generator keeps Unicode formatting characters in resource keys and
placeholder spellings. C# ignores them in identifiers, so two different keys can produce the same method name.

## Placeholders and cultures

- `{name}` takes a `ReadOnlySpan<char>`. To format a value, add its type, such as `{points:int}` or `{day:DateOnly}`.
  Spaces around the type are ignored. A numbered placeholder such as `{0}` becomes the parameter `arg0`.
- The generator removes a leading `@` and lowercases the first character if it is uppercase. For example, `{Name}`,
  `{name}` and `{@name}` share one argument. Use the same type for all occurrences in the neutral file.
- Use C# type keywords or the short names `Guid`, `Uri`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`,
  `TimeSpan` and `ReadOnlySpan<char>`. Give other types their full names, such as `{version:System.Version}`. The
  compiler checks that the type exists and can be formatted. The text after `:` names a type. Composite formats
  and alignment such as `{0:N2}` and `{0,10}` do not work here.
- A translation can repeat or move a placeholder. Match a spelling and case used in the neutral file. Omit the type or
  repeat it. The generator ignores case when comparing type annotations.
- The generator decodes escapes once, just as the build does. For example, `\u007bname\u007d` means
  `{name}`, while `\\u007b` prints the six characters `\u007b`. Write `{{` and `}}` for literal braces. Braces in
  argument values stay literal.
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
| AXRG0006 | Error | Duplicate key ignoring case or duplicate generated method name |
| AXRG0007 | Error | Invalid or indented key, reserved name or key matching the provider's name |
| AXRG0008 | Warning | No matching additional file |
| AXRG0009 | Error | Conflicting types for one parameter |
| AXRG0010 | Error | Unclosed opening brace |
| AXRG0011 | Error | Unescaped closing brace |
| AXRG0012 | Error | Invalid placeholder name or index |
| AXRG0013 | Warning | Invalid diagnostic prefix. The generator uses `AXRG` |
| AXRG0014 | Error | Unsupported provider declaration |
| AXRG0015 | Error | Invalid placeholder type syntax or unsupported parameter form, such as a pointer |
| AXRG0016 | Error | Generic or file-local resource marker or containing type |
| AXRG0017 | Error | Invalid base class name in `ResourceProviderBase` |

AXRG0002 is retired. It reported a line with more than one `=`, which is now accepted.

## Use existing provider types

The package exposes three MSBuild properties. Leave them unset for the types in `Axiotypic.Localization.Resources` and
the `AXRG` prefix. To use your own types, set their full metadata names. Use `+` for nested types.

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
