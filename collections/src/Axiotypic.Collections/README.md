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

For the value collections in the table, `Equals` compares contents. In C#, `==` does the same when both operands have
the declared collection type. If both operands are declared as `object`, `==` compares references.

A `ValueSet<T>` never equals a `ReadOnlyValueSet<T>`. Two subclasses that inherit the same equality method can
compare equal. For example, `ReadOnlyKeyedValueCollection<TKey, TValue>` compares values in order and ignores the keys.

Use `DictionaryEqualityComparer<TKey, TValue>.Default` to compare dictionaries of different types.

```csharp
var counts = new Dictionary<string, int> { ["a"] = 1 };
var saved = new ReadOnlyValueDictionary<string, int>(counts);
bool same = DictionaryEqualityComparer<string, int>.Default.Equals(counts, saved); // true
```

In F#, cast the first argument to select the overload that takes read-only dictionaries.

```fsharp
open System.Collections.Generic
open Axiotypic.Collections.Generic

let counts = Dictionary<string, int>(dict [ ("a", 1) ])
let saved = ReadOnlyValueDictionary<string, int>(counts)

let same =
    DictionaryEqualityComparer<string, int>.Default.Equals(counts :> IReadOnlyDictionary<_, _>, saved) // true
```

Dictionary equality uses the default equality of keys and values. For example, `"a"` and `"A"` are distinct even if
lookups ignore case. Keep the contents of a value collection fixed while you use it as a dictionary key or a set item.
Changing its contents can change its hash code.

If collections are nested too deeply for the stack, or one contains itself, comparing, hashing or writing them can
throw `InsufficientExecutionStackException`.

## Views and copies

`Set<T>.AsReadOnly()` and `new ReadOnlyKeyedCollection<TKey, TItem>(source)` give live views.
Use the keyed view's `SyncRoot` only for locking. It can be the underlying list, and editing it bypasses the key index.

`ListCollection<T>.AsReadOnly()` and `ValueDictionary<TKey, TValue>.AsReadOnly()` make shallow copies. Changes to the
source collection leave the copy intact. Both collections still refer to the same objects if the items are references.

`ListCollection<T>.InsertRange` and `AddRange` can read from the list they change. They use pooled storage to
finish queries such as `list.Where(x => x > 0)` before changing the list. Inserting a view can also rent a buffer.
An array or a plain `List<T>` needs no temporary copy.

The argument's declared type selects the constructor. `Set<T>` wraps an `ISet<T>` and `ReadOnlyWrappedSet<T>` wraps
an `IReadOnlySet<T>`. The `IEnumerable<T>` overloads copy items with the default comparer. The `ISet<T>` overload
copies a `ReadOnlyValueSet<T>` and keeps its comparer.

## Read-only types and `Empty`

Read-only value collections support deserialization through `ICollection<T>`, `ISet<T>` or `IDictionary<TKey, TValue>`.
Callers can use those interfaces to add items or clear the collection. The dictionary indexer can replace a value,
and the `TryAdd` extension method can add an entry without a cast. `Remove` throws `NotSupportedException`.

With the default System.Text.Json options, a dictionary keeps the last value for a repeated key. A
`ReadOnlyKeyedValueCollection<TKey, TValue>` throws `ArgumentException`. Constructors that copy entries also throw it
for a repeated key.

System.Text.Json cannot deserialize `ReadOnlyListCollection<T>`, `ReadOnlyWrappedSet<T>` or
`ReadOnlyKeyedCollection<TKey, TItem>`.

Each `Empty` field holds a shared instance that rejects every change. For a read-only list or set with an `Empty`
field, `[]` returns that instance. Use `new()` to create a read-only value collection that a deserializer can fill.
For dictionaries and mutable types, `[]` and `new()` both create a new instance.

## Sorted dictionaries

The default string order follows the current culture. If the culture changes, lookups can miss existing keys.
Copying a `ReadOnlySortedValueDictionary<TKey, TValue>` keeps its comparer. For the default string comparer, the
copy skips checking the keys when the source recorded the same sort order. A plain `SortedDictionary<string, TValue>`
does not record which culture it used, so the copy checks the order before reusing the tree.
Pass `StringComparer.Ordinal` for the same order and lookups across cultures.

## Display

`CollectionWriter.WriteToString` uses the current culture and leaves quotes and control characters unescaped.
`MaximumCount` limits the number of items. Each item can still be any length. Use a serializer to exchange data.
Escape untrusted text before you display it in a terminal or log.

## Array builder

The experimental `Axiotypic.Collections.Memory.ArrayBuilder<T>` can grow from a caller's span into pooled storage.
Suppress `AXIOTYPIC001` to use it. Pass the builder by reference and dispose it once. Its `Buffer` contains only
written elements and stays valid until the next resize or disposal. `ToArray()` copies those elements. `ToMemory()`
and `ToReadOnlyMemory()` share an owned array and copy a rented array or a caller's span. The builder clears pooled
arrays that contain references. It does not erase bytes or other values without references.
