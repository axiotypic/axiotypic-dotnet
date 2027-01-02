// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning.Benchmarks;

// Gives LightGBM its rows in blocks, so that it needs no matrix of all of them. Signatures and type numbers come from
// https://github.com/microsoft/LightGBM/blob/v4.7.0/include/LightGBM/c_api.h
internal sealed partial class LightGbmFit : IDisposable
{
    private const int Float32 = 0;

    private readonly string _parameters;
    private readonly int _columns;
    private readonly nint _dataset;
    private nint _booster;

    // The bins come from a sample of each column. LightGBM counts the zeros from what the sample leaves out.
    internal LightGbmFit(double[][] sample, int rows, string parameters)
    {
        _parameters = parameters;
        _columns = sample.Length;
        var handles = new List<GCHandle>();
        try
        {
            var values = new nint[_columns];
            var positions = new nint[_columns];
            var counts = new int[_columns];
            for (var column = 0; column < _columns; column++)
            {
                int[] kept = [.. Enumerable.Range(0, sample[column].Length).Where(i => sample[column][i] != 0)];
                values[column] = Pin(Array.ConvertAll(kept, i => sample[column][i]));
                positions[column] = Pin(kept);
                counts[column] = kept.Length;
            }

            // The call only reads the pinned arrays, and the counts give their lengths.
            var start = Stopwatch.GetTimestamp();
            unsafe
            {
                Check(NativeMethods.CreateFromSample(values, positions, _columns, counts, sample[0].Length, rows, rows, parameters,
                    out _dataset));
            }

            Elapsed += Stopwatch.GetElapsedTime(start);
        }
        finally
        {
            unsafe
            {
                // Nothing uses the addresses after the call.
                handles.ForEach(handle => handle.Free());
            }
        }

        nint Pin(Array array)
        {
            handles.Add(GCHandle.Alloc(array, GCHandleType.Pinned));
            return handles[^1].AddrOfPinnedObject();
        }
    }

    // The time inside LightGBM since the last read.
    internal TimeSpan Elapsed
    {
        get
        {
            var elapsed = field;
            field = TimeSpan.Zero;
            return elapsed;
        }

        private set;
    }

    internal void AddRows(float[] rows, int start) => Time(() =>
        Check(NativeMethods.PushRows(_dataset, rows, Float32, rows.Length / _columns, _columns, start)));

    internal void SetLabels(float[] labels) => Time(() =>
        Check(NativeMethods.SetField(_dataset, "label", labels, labels.Length, Float32)));

    internal void Train(int trees) => Time(() =>
    {
        Check(NativeMethods.CreateBooster(_dataset, _parameters, out _booster));
        for (var i = 0; i < trees; i++)
        {
            Check(NativeMethods.Update(_booster, out _));
        }
    });

    internal int CountSplits()
    {
        var counts = new double[_columns];
        Check(NativeMethods.CountSplits(_booster, 0, 0, counts));
        return (int)counts.Sum();
    }

    internal double[] Predict(float[] rows)
    {
        var predictions = new double[rows.Length / _columns];
        Check(NativeMethods.Predict(_booster, rows, Float32, predictions.Length, _columns, 1, 0, 0, -1, _parameters, out _,
            predictions));
        return predictions;
    }

    public void Dispose()
    {
        if (_booster != 0)
        {
            Check(NativeMethods.FreeBooster(_booster));
        }

        Check(NativeMethods.FreeDataset(_dataset));
    }

    private void Time(Action call)
    {
        var start = Stopwatch.GetTimestamp();
        call();
        Elapsed += Stopwatch.GetElapsedTime(start);
    }

    private static void Check(int status) => LightGbm.Check(status);

    private static partial class NativeMethods
    {
        private const string Library = LightGbm.Library;

        [LibraryImport(Library, EntryPoint = "LGBM_DatasetCreateFromSampledColumn", StringMarshalling = StringMarshalling.Utf8)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        internal static unsafe partial int CreateFromSample(ReadOnlySpan<nint> values, ReadOnlySpan<nint> positions, int columns,
            ReadOnlySpan<int> counts, int sampleRows, int rows, long allRows, string parameters, out nint dataset);

        [LibraryImport(Library, EntryPoint = "LGBM_DatasetPushRows")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        internal static safe partial int PushRows(nint dataset, ReadOnlySpan<float> data, int type, int rows, int columns, int start);

        [LibraryImport(Library, EntryPoint = "LGBM_DatasetSetField", StringMarshalling = StringMarshalling.Utf8)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        internal static safe partial int SetField(nint dataset, string name, ReadOnlySpan<float> data, int length, int type);

        [LibraryImport(Library, EntryPoint = "LGBM_BoosterCreate", StringMarshalling = StringMarshalling.Utf8)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        internal static safe partial int CreateBooster(nint dataset, string parameters, out nint booster);

        [LibraryImport(Library, EntryPoint = "LGBM_BoosterUpdateOneIter")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        internal static safe partial int Update(nint booster, out int empty);

        [LibraryImport(Library, EntryPoint = "LGBM_BoosterFeatureImportance")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        internal static safe partial int CountSplits(nint booster, int iterations, int type, Span<double> counts);

        [LibraryImport(Library, EntryPoint = "LGBM_BoosterPredictForMat", StringMarshalling = StringMarshalling.Utf8)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        internal static safe partial int Predict(nint booster, ReadOnlySpan<float> data, int type, int rows, int columns, int rowMajor,
            int predictType, int startIteration, int iterations, string parameters, out long length, Span<double> predictions);

        [LibraryImport(Library, EntryPoint = "LGBM_BoosterFree")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        internal static safe partial int FreeBooster(nint booster);

        [LibraryImport(Library, EntryPoint = "LGBM_DatasetFree")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        internal static safe partial int FreeDataset(nint dataset);
    }
}
