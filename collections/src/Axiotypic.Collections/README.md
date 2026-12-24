# Axiotypic.Collections

Lists, sets and dictionaries that can compare their contents, read-only wrappers, and a pooled array builder.

| Holds               | Can change                      | Read-only                                               | Two are equal when              |
| ------------------- | ------------------------------- | ------------------------------------------------------- | ------------------------------- |
| A list              | `ListCollection<T>`             | `ReadOnlyListCollection<T>`                             | they are the same object        |
| A list              | `ValueCollection<T>`            | `ReadOnlyValueCollection<T>`                            | their items match in order      |
| A set               | `Set<T>`                        | `ReadOnlyWrappedSet<T>`                                 | they are the same object        |
| A set               | `ValueSet<T>`                   | `ReadOnlyValueSet<T>`                                   | their items and comparers match |
| A dictionary        | `ValueDictionary<TKey, TValue>` | `ReadOnlyValueDictionary<TKey, TValue>`                 | their entries match             |
| A sorted dictionary |                                 | `ReadOnlySortedValueDictionary<TKey, TValue>`           | their entries match             |
| A list with keys    |                                 | `ReadOnlyKeyedCollection<TKey, TItem>`                  | they are the same object        |
| A list with keys    |                                 | `ReadOnlyKeyedValueCollection<TKey, TValue>` (abstract) | their items match in order      |

```csharp
using Axiotypic.Collections.Generic;

ValueSet<int> left = [1, 2, 2];
ValueSet<int> right = [2, 1];
Console.WriteLine(left == right); // True

var items = new Set<int>();
var view = items.AsReadOnly();
items.Add(42);
Console.WriteLine(view.Contains(42)); // True
```

## Equality

`Equals` and `==` give the same answer. Each type equals only its own type, so a `ValueSet<T>` never equals
a `ReadOnlyValueSet<T>`. Use `DictionaryEqualityComparer<TKey, TValue>.Default` to compare dictionaries of
different types:

```csharp
var counts = new Dictionary<string, int> { ["a"] = 1 };
var saved = new ReadOnlyValueDictionary<string, int>(counts);
bool same = DictionaryEqualityComparer<string, int>.Default.Equals(counts, saved); // true
```

In F#, cast the first argument. Without the cast, F# chooses between the two dictionary interfaces only if the project
sets `LangVersion` to `preview`.

```fsharp
let counts = Dictionary<string, int>(dict [ "a", 1 ])
let saved = ReadOnlyValueDictionary<string, int>(counts)

let same =
    DictionaryEqualityComparer<string, int>.Default.Equals(counts :> IReadOnlyDictionary<_, _>, saved) // true
```

Dictionaries compare keys and values by default equality, whatever comparer they use for lookup or sorting.
Do not change a collection while it is a key in a dictionary, because its hash code changes with its contents.

If collections are nested too deeply for the stack, or one contains itself, comparing, hashing or writing them can
throw `InsufficientExecutionStackException`.

## Views and copies

`Set<T>.AsReadOnly()` and `new ReadOnlyKeyedCollection<TKey, TItem>(source)` give live views.
`ListCollection<T>.AsReadOnly()` and `ValueDictionary<TKey, TValue>.AsReadOnly()` copy their contents.

The compiler decides whether a set constructor wraps or copies, from the declared type of the argument.
`new Set<T>(source)` wraps an `ISet<T>`, and `new ReadOnlyWrappedSet<T>(source)` wraps an `IReadOnlySet<T>`.
Both copy any other sequence, and the copy uses the default comparer. `Set<T>` also copies a
`ReadOnlyValueSet<T>`, so that it cannot change it.

## Read-only types and `Empty`

A deserializer fills a read-only value collection through `ICollection<T>`, `ISet<T>` or
`IDictionary<TKey, TValue>`. Your code can add items or clear the collection in the same way, and the `TryAdd`
extension method adds to a dictionary without a cast. `Remove` throws.

If JSON repeats a key, a dictionary keeps the last value, but a `ReadOnlyKeyedValueCollection<TKey, TValue>` throws
`ArgumentException`. Constructors that copy entries also throw it for a repeated key.

System.Text.Json cannot deserialize `ReadOnlyListCollection<T>`, `ReadOnlyWrappedSet<T>` or
`ReadOnlyKeyedCollection<TKey, TItem>`.

Each `Empty` field holds a shared instance that rejects every change, even on a type that can change. For a read-only
list or set, `[]` returns that same instance, so use `new()` if you need an empty one to fill through an interface. For
a dictionary, and for any type that can change, `[]` and `new()` both give a new one.

## Sorted dictionaries

`ReadOnlySortedValueDictionary<TKey, TValue>` sorts string keys by the current culture unless you pass a comparer.
If the culture changes later, a lookup can miss a key that is there. Pass `StringComparer.Ordinal` for the same
order and the same lookups everywhere.

## Array builder

The experimental `Axiotypic.Collections.Memory.ArrayBuilder<T>` can grow from a caller's span into pooled storage.
Suppress `AXIOTYPIC001` to use it. Pass the builder by reference and dispose it once. Its `Buffer` contains only
written elements and stays valid until the next resize or disposal.
