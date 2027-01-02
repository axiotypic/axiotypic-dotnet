// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning.Benchmarks;

// Only the benchmark loads LightGBM. Signatures and type numbers come from
// https://github.com/microsoft/LightGBM/blob/v4.7.0/include/LightGBM/c_api.h
internal static partial class LightGbm
{
    internal const string Library = "lib_lightgbm";
    private const int Float32 = 0;
    private const int Float64 = 1;

    internal static (TimeSpan Elapsed, int Leaves) Fit(double[] data, float[] labels, int columns, string parameters,
        double[] predictions)
    {
        // The C API takes raw pointers and cannot check the lengths of the buffers.
        if (columns <= 0 || data.Length != (long)labels.Length * columns || predictions.Length != labels.Length)
        {
            throw new ArgumentException("Expected a dense matrix, with one label and prediction per row.");
        }

        var start = Stopwatch.GetTimestamp();
        Check(NativeMethods.CreateDataset(data, Float64, labels.Length, columns, 1, parameters, 0, out var dataset));
        try
        {
            Check(NativeMethods.SetField(dataset, "label", labels, labels.Length, Float32));
            Check(NativeMethods.CreateBooster(dataset, parameters, out var booster));
            try
            {
                Check(NativeMethods.Update(booster, out var empty));
                var elapsed = Stopwatch.GetElapsedTime(start);
                var counts = new double[columns];
                Check(NativeMethods.CountSplits(booster, 1, 0, counts));
                Check(NativeMethods.GetPredictions(booster, 0, out var length, predictions));
                if (empty != 0 || length != labels.Length)
                {
                    throw new InvalidOperationException("LightGBM returned an empty tree or incomplete predictions.");
                }

                return (elapsed, 1 + (int)counts.Sum());
            }
            finally
            {
                Check(NativeMethods.FreeBooster(booster));
            }
        }
        finally
        {
            Check(NativeMethods.FreeDataset(dataset));
        }
    }

    internal static void Check(int status)
    {
        if (status != 0)
        {
            // The library owns the thread-local, null-terminated error message. Copy it before another call.
            unsafe
            {
                throw new InvalidOperationException(Marshal.PtrToStringUTF8(NativeMethods.GetLastError()));
            }
        }
    }

    private static partial class NativeMethods
    {
        [LibraryImport(Library, EntryPoint = "LGBM_DatasetCreateFromMat", StringMarshalling = StringMarshalling.Utf8)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        internal static safe partial int CreateDataset(ReadOnlySpan<double> data, int type, int rows, int columns, int rowMajor,
            string parameters, nint reference, out nint dataset);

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

        [LibraryImport(Library, EntryPoint = "LGBM_BoosterGetPredict")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        internal static safe partial int GetPredictions(nint booster, int dataset, out long length, Span<double> predictions);

        [LibraryImport(Library, EntryPoint = "LGBM_BoosterFree")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        internal static safe partial int FreeBooster(nint booster);

        [LibraryImport(Library, EntryPoint = "LGBM_DatasetFree")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        internal static safe partial int FreeDataset(nint dataset);

        [LibraryImport(Library, EntryPoint = "LGBM_GetLastError")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        internal static safe partial nint GetLastError();
    }
}
