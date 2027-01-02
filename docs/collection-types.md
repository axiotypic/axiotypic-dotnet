# Names and conversions of the collection types

**Decision for [#1981](https://github.com/axiotypic/axiotypic-dotnet/issues/1981):** rename the two value lists and the
set wrapper, remove the 20 explicit conversion operators, and keep every other type. The maintainer chose this before
1.0, because a later rename would need a new major version.

The [README of the package](../collections/src/Axiotypic.Collections/README.md#choose-a-type) helps users to choose a
type, and shows
[old and new calls](../collections/src/Axiotypic.Collections/README.md#use-the-new-names-of-lists-and-sets) in C# and
F#. This page gives the reasons.

## Types

| Type | Decision | Reason |
| --- | --- | --- |
| `ValueCollection<T>`, `ReadOnlyValueCollection<T>` and its JSON converter | Rename to `ValueList<T>`, `ReadOnlyValueList<T>` and `JsonReadOnlyValueListConverter<T>` | They are [lists](#value-lists), and "value collection" is also our word for sets and dictionaries. |
| `Set<T>` | Rename to `WrappedSet<T>` | The old name [hid F#'s own `Set`](#set-wrappers). |
| `ReadOnlyWrappedSet<T>` | Keep | `ReadOnlySet<T>` in .NET [cannot replace it](#set-wrappers). |
| `ListCollection<T>`, `ReadOnlyListCollection<T>` | Keep | They give [spans in public signatures](#lists-compared-by-reference). |
| `ValueSet<T>`, `ReadOnlyValueSet<T>` | Keep | The names are clear, and the sets of .NET compare references. |
| `ValueDictionary<TKey, TValue>` and its two read-only forms | Keep | The same. |
| `DictionaryEqualityComparer<TKey, TValue>` | Keep | It says what it does, and .NET has no equivalent. |
| `ReadOnlyKeyedCollection<TKey, TItem>`, `ReadOnlyKeyedValueCollection<TKey, TValue>` | Keep | They follow `KeyedCollection<TKey, TItem>` in .NET. |

### Value lists

The case for the old names was the .NET guideline that
[a list of items takes the suffix `Collection`](https://learn.microsoft.com/dotnet/standard/design-guidelines/guidelines-for-collections#naming-custom-collections),
as in `ReadOnlyCollection<T>`. The case against was our own use of the words. The README, the analyzer and
`WithValueCollections()` say "value collection" for lists, sets and dictionaries alike. Axiotypic.Values also has a
`ValueCollection<TValue, T>`, which holds wrapped values and does not compare its contents. `ValueList<T>` states the
order and the index, and pairs with `ValueSet<T>` and `ValueDictionary<TKey, TValue>`.

The guideline also says to use the name of the data structure for a general one. The analyzer rule CA1710 cannot tell
the two cases apart, so `ReadOnlyValueList<T>` suppresses it.

### Set wrappers

After `open Axiotypic.Collections.Generic`, this F# code did not compile, because `Set<int>` meant our class:

```fsharp
let items: Set<int> = Set.ofList [ 1; 2 ]
```

`Set` is also a keyword in Visual Basic. The type itself has a use, because `CategorySet<T>` in Axiotypic.DataFrames
derives from it to add an order to any `ISet<T>`.

`ReadOnlySet<T>` in .NET has one constructor, which takes an `ISet<T>`. `ReadOnlyCategorySet<T>` derives from
`ReadOnlyWrappedSet<T>` and takes an `IReadOnlySet<T>`. Some of its sources, such as another `ReadOnlyCategorySet<T>`,
do not implement `ISet<T>`. The sets of .NET implement both, so for them `ReadOnlySet<T>` is enough.

### Wrapping and copying a set

**Decision for [#1881](https://github.com/axiotypic/axiotypic-dotnet/issues/1881):** `WrappedSet` and
`ReadOnlyWrappedSet` have a `Wrap` method that always shares the items and a `CreateRange` method that always copies
them. The constructors that did either are open only to derived classes, and the `Create` methods that took a set are
removed.

- **Why the overlapping calls are retired.** The declared type of the argument chose between sharing and copying, and so
  also chose the comparer. When `ValueSet<T>` gained `IReadOnlySet<T>`, `new ReadOnlyWrappedSet<T>(values)` would have
  changed from a copy to a live view with no message. Now it does not compile.
- **Why `Wrap` does not copy a `ReadOnlyValueSet<T>`.** An exception would depend on the run-time type of an argument
  declared as `ISet<T>`, which the caller may not know. The wrapper is read-only instead, as it already was for
  `ReadOnlySet<T>` in .NET.
- **Why `CreateRange` ignores the comparer of its source.** A source declared as `IEnumerable<T>` can hide one, so the
  result would depend on what the caller cannot see. The caller passes the comparer instead.
- **Why derived classes keep the constructors.** `CategorySet<T>` shares a set or copies a sequence through them. It
  relies on the copy of a `ReadOnlyValueSet<T>` to stay editable.
- **Why `ReadOnlyCategorySet<T>` lost two constructors.** They chose in the same way, so
  `new ReadOnlyCategorySet<T>(values)` would have changed from a copy of a `ValueSet<T>` to a live view. A series could
  then hold a value that its categories no longer list. `ReadOnlyCategorySet.Create(set)` shares, and the constructor
  that also takes `ordered` copies.
- **What still changes silently.** The declared type still chooses in a derived class. Because `WrappedSet<T>` and
  `ValueSet<T>` now implement `IReadOnlySet<T>`, a class that passes one of these sets to the base constructor of
  `ReadOnlyWrappedSet<T>` now shares it, where it used to copy it. The
  [README](../collections/src/Axiotypic.Collections/README.md#call-wrap-or-createrange-for-a-set) says how to copy it.

### Lists compared by reference

- **Spans.** `AsSpan()` reads the storage without a copy. `List<T>` needs `CollectionsMarshal` for that, and
  `ReadOnlyCollection<T>` cannot do it. Axiotypic.DataFrames and Axiotypic.Statistics use these spans.
- **Public signatures.** The constructors of the data frames take these types. .NET guidelines advise against `List<T>`
  in public signatures.
- **The nearest alternative.** `ImmutableArray<T>` has a span and could replace `ReadOnlyListCollection<T>` in new code.
  It is a struct whose default value throws when used, and a change would break 3 constructors and gain no feature.

## Conversions

All 20 explicit operators are removed: 6 each to the read-only value list and set, and 4 each to the two read-only
dictionaries. The constructors do the same work.

- **They were incomplete.** They took an array and a `HashSet<T>`, but not a `List<T>`. C# does not allow such an
  operator for an interface, so more operators could not close the gap.
- **The same cast had two meanings.** An array cast to a read-only value list was copied. The same array held in an
  `IReadOnlyList<T>` variable threw `InvalidCastException`, because that cast only checks the type.
- **They hid a loss.** A cast from a `HashSet<T>` or `Dictionary<TKey, TValue>` that ignores case gave a collection that
  does not. A constructor of a dictionary can take the comparer.
- **No library here used them.** A search of the compiled assemblies of this repository found calls only in the tests of
  Collections.

The compiler reports each removed cast whose source type it knows. It cannot check a cast from `dynamic`, or one that an
expression tree makes, so those still compile and then throw at run time. The
[README](../collections/src/Axiotypic.Collections/README.md#replace-casts-to-a-read-only-value-collection) says what to
write instead.

## What the changes break

| Package | Effect |
| --- | --- |
| Axiotypic.Language.Annotations | 10 public signatures name `ReadOnlyValueList<T>` in place of `ReadOnlyValueCollection<T>` |
| Axiotypic.DataFrames | The base class of `CategorySet<T>` has a new name |
| Axiotypic.Language.Annotations.EntityFrameworkCore, Axiotypic.Statistics | Internal use only |

Callers must rebuild. JSON does not contain the names, so saved data still reads.

## Left to other issues

Comparers belong to [#1869](https://github.com/axiotypic/axiotypic-dotnet/issues/1869), snapshots and views to
[#1878](https://github.com/axiotypic/axiotypic-dotnet/issues/1878), and conversions, slices and filters that keep value
equality to [#1884](https://github.com/axiotypic/axiotypic-dotnet/issues/1884).
