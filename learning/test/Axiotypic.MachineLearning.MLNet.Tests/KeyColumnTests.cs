// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

public sealed class KeyColumnTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AValidatedColumnCannotBeChangedThroughItsInputsOrItsLists()
    {
        string[] labels = ["a", "b"];
        int?[] rows = [1, null, 0];
        var keys = new KeyColumn(labels, rows);
        labels[0] = "b";
        rows[0] = 9;

        Assert.Same(keys.Labels, keys.Labels);
        Assert.Same(keys.Rows, keys.Rows);
        Assert.Same(keys.Labels, ((ICollection)keys.Labels).SyncRoot);
        Assert.Same(keys.Rows, ((ICollection)keys.Rows).SyncRoot);
        Assert.Throws<NotSupportedException>(() => ((IList)keys.Labels)[0] = "b");
        Assert.Throws<NotSupportedException>(() => ((IList)keys.Rows)[0] = 9);
        Assert.Equal(["a", "b"], keys.Labels);
        Assert.Equal([1, null, 0], keys.Rows);
        Assert.Equal([2, 0, 1], Example.Column<uint>(keys.ToDataView("Key"), "Key"));
    }

    [Fact]
    public void AMissingKeyIsNullAndTheFirstLabelIsZero()
    {
        // ML.NET learns the labels from the first view. It gives key 0 to a text that it did not see there.
        var context = new MLContext(seed: 1);
        var training = context.Data.LoadFromEnumerable([new Named("b"), new Named("a"), new Named("b")]);
        var transform = context.Transforms.Conversion.MapValueToKey("Key", nameof(Named.Text)).Fit(training);
        var view = transform.Transform(context.Data.LoadFromEnumerable([new Named("a"), new Named("?"), new Named("b")]));
        Assert.Equal([2, 0, 1], Example.Column<uint>(view, "Key"));

        var keys = KeyColumn.Read(view, "Key", Token);

        Assert.Equal(["b", "a"], keys.Labels);
        Assert.Equal([1, null, 0], keys.Rows);
        Assert.Throws<OperationCanceledException>(() => KeyColumn.Read(view, "Key", new CancellationToken(canceled: true)));
    }

    [Fact]
    public void MLNetReadsTheKeysBack()
    {
        var context = new MLContext(seed: 1);
        var view = new KeyColumn(["b", "a"], [1, null, 0]).ToDataView("Key");

        Assert.Equal([2, 0, 1], Example.Column<uint>(view, "Key"));
        var text = context.Transforms.Conversion.MapKeyToValue("Text", "Key").Fit(view).Transform(view);
        Assert.Equal(["a", "", "b"], Example.Column<string>(text, "Text").Select(value => value ?? ""));
        var slots = context.Transforms.Conversion.MapKeyToVector("Slots", "Key").Fit(view).Transform(view);
        Assert.Equal([[0, 1], [0, 0], [1, 0]], Example.Vectors<float>(slots, "Slots"));

        var again = KeyColumn.Read(view, "Key", Token);
        Assert.Equal(["b", "a"], again.Labels);
        Assert.Equal([1, null, 0], again.Rows);
    }

    [Theory]
    [InlineData(DataKind.Byte)]
    [InlineData(DataKind.UInt16)]
    [InlineData(DataKind.UInt32)]
    [InlineData(DataKind.UInt64)]
    public void EveryKeyTypeIsRead(DataKind kind)
    {
        Func<int, ArrayColumn> create = kind switch
        {
            DataKind.Byte => count => Column(typeof(byte), count, (int row, ref byte value) => value = (byte)row),
            DataKind.UInt16 => count => Column(typeof(ushort), count, (int row, ref ushort value) => value = (ushort)row),
            DataKind.UInt32 => count => Column(typeof(uint), count, (int row, ref uint value) => value = (uint)row),
            _ => count => Column(typeof(ulong), count, (int row, ref ulong value) => value = (ulong)row),
        };

        Assert.Equal([null, 0, 1], KeyColumn.Read(new ArrayDataView(3, [create(2)]), "Key", Token).Rows);

        // A key above the number of labels has no meaning.
        Assert.Throws<InvalidDataException>(() => KeyColumn.Read(new ArrayDataView(4, [create(2)]), "Key", Token));

        static ArrayColumn Column<T>(Type type, int count, RowGetter<T> getter)
        {
            var annotations = new DataViewSchema.Annotations.Builder();
            DataViews.AddNames(annotations, "KeyValues", [.. Enumerable.Range(0, count).Select(label => $"label {label}")]);
            return ArrayColumn.Create("Key", new KeyDataViewType(type, count), getter, annotations.ToAnnotations());
        }
    }

    [Fact]
    public void ALabelCannotBecomeEmptyOnTheWayToMLNet()
    {
        Assert.Throws<ArgumentException>("labels", () => new KeyColumn([null!, ""], [0, 1]));
    }

    [Fact]
    public void AColumnWithoutKeysOrLabelsIsRefused()
    {
        var unlabeled = new ArrayDataView(1, [ArrayColumn.Create("Key", new KeyDataViewType(typeof(uint), 2),
            (int _, ref uint value) => value = 1)]);

        Assert.Throws<ArgumentException>("column", () => KeyColumn.Read(unlabeled, "Key", Token));
        Assert.Throws<ArgumentException>("column", () => KeyColumn.Read(unlabeled, "Absent", Token));
        Assert.Throws<ArgumentException>(() => KeyColumn.Read(DataViews.FromMatrix(Example.Matrix), "Features", Token));
        Assert.Throws<ArgumentException>(() => new KeyColumn([], []));
        Assert.Throws<ArgumentException>(() => new KeyColumn(["a", "a"], [0]));
        Assert.Throws<ArgumentException>(() => new KeyColumn(["a"], [1]));
        Assert.Empty(KeyColumn.Read(new KeyColumn(["a"], []).ToDataView("Key"), "Key", Token).Rows);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AnotherNumberOfLabelsThanKeysIsRefused(int count)
    {
        // ML.NET ignores labels that do not match the number of keys.
        var annotations = new DataViewSchema.Annotations.Builder();
        DataViews.AddNames(annotations, "KeyValues", ["a", "b"]);
        var view = new ArrayDataView(1, [ArrayColumn.Create("Key", new KeyDataViewType(typeof(uint), count),
            (int _, ref uint value) => value = 1, annotations.ToAnnotations())]);

        Assert.Throws<ArgumentException>(() => KeyColumn.Read(view, "Key", Token));
    }

    [Fact]
    public void RepeatedLabelsAreRejectedBeforeReadingRows()
    {
        var repeated = new VBuffer<ReadOnlyMemory<char>>(2, ["a".AsMemory(), "a".AsMemory()]);
        var omitted = new VBuffer<ReadOnlyMemory<char>>(3, 1, ["a".AsMemory()], [1]);
        foreach (var labels in new[] { repeated, omitted })
        {
            var view = WithLabels(labels, (int _, ref uint _) => throw new InvalidOperationException("Unexpected read."));
            Assert.Throws<ArgumentException>("column", () => KeyColumn.Read(view, "Key", Token));
        }
    }

    [Fact]
    public void OneOmittedLabelIsTheEmptyString()
    {
        var labels = new VBuffer<ReadOnlyMemory<char>>(2, 1, ["a".AsMemory()], [1]);
        var view = WithLabels(labels, (int _, ref uint value) => value = 1);
        var keys = KeyColumn.Read(view, "Key", Token);
        Assert.Equal(["", "a"], keys.Labels);
        Assert.Equal([0], keys.Rows);
    }

    private static ArrayDataView WithLabels(VBuffer<ReadOnlyMemory<char>> labels, RowGetter<uint> getter)
    {
        var annotations = new DataViewSchema.Annotations.Builder();
        annotations.Add("KeyValues", new VectorDataViewType(TextDataViewType.Instance, labels.Length),
            (ref VBuffer<ReadOnlyMemory<char>> value) => labels.CopyTo(ref value));
        return new ArrayDataView(1, [ArrayColumn.Create("Key", new KeyDataViewType(typeof(uint), labels.Length),
            getter, annotations.ToAnnotations())]);
    }

    [Fact]
    public void ACancelledReadStopsBeforeTheNextRow()
    {
        using var source = new CancellationTokenSource();
        var read = 0;
        var schema = SchemaDefinition.Create(typeof(Keyed));
        schema[nameof(Keyed.Key)].AddAnnotation("KeyValues", new VBuffer<ReadOnlyMemory<char>>(1, ["a".AsMemory()]),
            new VectorDataViewType(TextDataViewType.Instance, 1));
        var view = new MLContext(seed: 1).Data.LoadFromEnumerable(Rows(), schema);

        Assert.Throws<OperationCanceledException>(() => KeyColumn.Read(view, "Key", source.Token));
        Assert.Equal(2, read);

        // The token is now canceled from the start.
        read = 0;
        Assert.Throws<OperationCanceledException>(() => KeyColumn.Read(view, "Key", source.Token));
        Assert.Equal(0, read);
        Assert.Throws<OperationCanceledException>(
            () => KeyColumn.Read(new KeyColumn(["a"], []).ToDataView("Key"), "Key", source.Token));

        IEnumerable<Keyed> Rows()
        {
            while (true)
            {
                if (++read == 2)
                {
                    source.Cancel();
                }

                Assert.True(read < 100);
                yield return new Keyed { Key = 1 };
            }
        }
    }

    private sealed record Named(string Text);

    private sealed class Keyed
    {
        [KeyType(1)]
        public uint Key { get; set; }
    }
}
