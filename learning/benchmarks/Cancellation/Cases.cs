// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.MachineLearning.Trees;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.Benchmarks;

internal sealed class Cases(string directory, TextWriter output, bool reference, bool smoke)
{
    public int Verified { get; private set; }

    // Compare exact bits across builds, worker limits and retries. The original fits rotate, so any of them can come first.
    private void Check(string name, Action<BinaryWriter> save)
    {
        var path = Path.Combine(directory, name + ".bin");
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        save(writer);
        var data = stream.ToArray();
        if (reference && !File.Exists(path))
        {
            File.WriteAllBytes(path, data);
        }
        else if (!data.AsSpan().SequenceEqual(File.ReadAllBytes(path)))
        {
            throw new InvalidOperationException($"Different result for {name}");
        }

        Verified++;
    }

    public void Predictions()
    {
        var instrumented = !reference;
        var query = Tensor.Create<double>([0.05], [1, 1]);
        var plan = GaussianProcessRegressors.Exact(Kernels.SquaredExponential(variance: 1, lengthScale: 0.2),
            noiseVariance: smoke ? 1e-7 : 1e-6);
        var rows = smoke ? 64 : 300;
        var pair = smoke ? 100 : 20_000;
        foreach (var n in new[] { 32, 100 })
        {
            var warm = Fit(n);
            _ = warm.PredictLatent(query);
            _ = warm.PredictLatent(query);
        }

        for (var run = 0; run < (smoke ? 1 : 3); run++)
        {
            if (!instrumented)
            {
                Both(Fit(rows), "plain");
            }

            var model = Fit(rows);
            Both(model, "token");
            if (instrumented)
            {
                Measure(model, "reuse", "pair", pair);
                Measure(model, "reuse", "solve");
                Measure(Fit(rows), "fresh", "cross", rows / 2);
                Measure(Fit(rows), "fresh", "miss", pair);
                Measure(Fit(rows), "shared", "pair", pair);
            }
        }

        ExactGaussianProcessModel Fit(int count)
        {
            var x = Enumerable.Range(0, count).Select(i => (double)i / count).ToArray();
            var y = x.Select(v => Math.Sin(2 * Math.PI * v)).ToArray();
            return plan.Fit(Tensor.Create(x, [count, 1]), y, new FitOptions { Seed = 42 });
        }

        static Task<GaussianMarginals> Predict(ExactGaussianProcessModel model, Tensor<double> point) =>
            Task.Run(() => model.PredictLatent(point));

        void Both(ExactGaussianProcessModel model, string mode)
        {
            Measure(model, mode + "-fresh");
            Measure(model, mode + "-reuse");
        }

        void Compare(GaussianMarginals value) =>
            Check($"gp-{rows}", w =>
            {
                w.Write(value.Mean[0]);
                w.Write(value.Variance[0]);
                w.Write(value.ClampedVarianceCount);
            });

        void Measure(ExactGaussianProcessModel model, string name, string stop = "", int at = 1)
        {
            // Hold a second reader at its first pair while canceling the first reader alone.
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Task<GaussianMarginals>? peer = null;
            using var probe = new Probe(true, stop, at)
            {
                BeforeStop = name == "shared" ? StartPeer : null,
                PeerAtPair = () =>
                {
                    if (ready.TrySetResult())
                    {
                        resume.Task.GetAwaiter().GetResult();
                    }
                },
            };

            var plain = name.StartsWith("plain", StringComparison.Ordinal);
            GaussianMarginals? result;
            try
            {
                result = probe.Run(() => plain ? model.PredictLatent(query) : model.PredictLatent(query, probe.Token));
            }
            finally
            {
                resume.SetResult();
            }

            if (peer is not null)
            {
                Compare(peer.GetAwaiter().GetResult());
            }

            if (instrumented && stop.Length == 0 && probe.Misses != (name == "token-fresh" ? rows * (rows + 1) / 2 : 0))
            {
                throw new InvalidOperationException($"Unexpected covariance evaluations: {probe.Misses}");
            }

            if (stop is "pair" or "miss" && probe.Pairs != at)
            {
                throw new InvalidOperationException($"Expected to stop in pair {at}, saw {probe.Pairs}");
            }

            Compare(result ?? model.PredictLatent(query));
            probe.Write(output, name, rows, 42, peer is null ? 1 : 2);

            void StartPeer()
            {
                peer = Predict(model, query);
                if (Task.WaitAny(ready.Task, peer) == 1)
                {
                    throw new InvalidOperationException("Peer did not reach a training pair", peer.Exception);
                }
            }
        }
    }

    public void Trees()
    {
        var instrumented = !reference;
        foreach (var workers in new[] { 1, 4 })
        {
            var (x, y) = Data(8192);
            var modes = instrumented ? new[] { "observe", "trial" } : ["plain", "unread", "poll"];
            for (var i = -3; i < (smoke ? 3 : 12); i++)
            {
                for (var j = 0; j < modes.Length; j++)
                {
                    var mode = modes[(i + j + 3) % modes.Length];
                    Train(x, y, 84801 + i, workers, mode, warm: i < 0);
                }
            }

            // The best round need not be the last round scored.
            foreach (var mode in modes)
            {
                Train(Tensor.Create(new double[] { 1, 2, 3, 4 }, [4, 1]), [2.5, 0, 10, 7.5], 42, workers, mode);
            }

            (x, y) = Data(65536);
            for (var seed = 84801; seed <= (smoke ? 84801 : 84812); seed++)
            {
                Train(x, y, seed, workers, instrumented ? "observe" : "plain");
                Train(x, y, seed, workers, "reader", "reader");
                if (instrumented)
                {
                    Train(x, y, seed, workers, "trial");
                    foreach (var stop in new[] { "prepare", "column", "encode", "sampleRows", "leaf", "split",
                        "update", "remaining", "heldOut", "score", "callback" })
                    {
                        Train(x, y, seed, workers, "observe", stop);
                        if (stop is "prepare" or "column" or "encode")
                        {
                            Train(x, y, seed, workers, "trial", stop);
                        }
                    }
                }
            }
        }
    }

    public void Preparation(string variant)
    {
        foreach (var rows in new[] { 1024, 8192, 65536 })
        {
            var (x, y) = Data(rows);
            foreach (var workers in new[] { 1, 4 })
            {
                if (variant is "before" or "after")
                {
                    for (var i = -3; i < (smoke ? 1 : 12); i++)
                    {
                        Train(x, y, 84801 + i, workers, i % 2 == 0 ? "plain" : "unread", warm: i < 0);
                        Train(x, y, 84801 + i, workers, i % 2 == 0 ? "unread" : "plain", warm: i < 0);
                    }

                    continue;
                }

                for (var seed = 84801; seed <= (smoke ? 84801 : 84812); seed++)
                {
                    foreach (var stop in new[] { "column", "encode" })
                    {
                        Train(x, y, seed, workers, variant, stop);
                        Train(x, y, seed, workers, "retry");
                    }
                }
            }
        }
    }

    private void Train(Tensor<double> x, double[] y, int seed, int workers, string mode, string stop = "", bool warm = false)
    {
        var progress = mode == "plain" ? null : new BoostingProgress();
        using var probe = new Probe(false, stop, stop == "score" ? 2 : 1) { Progress = progress };
        var calls = 0;
        var plan = y.Length == 4
            ? TreeRegressors.BoostedTrees(8, 0.5, tree: TreeRegressors.RegressionTree(maxLeaves: 2))
                .StopEarly(Splits.FromAssignments([0, -1, -1, 0]), patience: 2, scores: [ValidationScore.RootMeanSquaredError])
            : TreeRegressors.BoostedTrees(8, 0.2, tree: TreeRegressors.RegressionTree(maxLeaves: y.Length == 8192 ? 8 : 16),
                rowShare: 0.8, columnShare: 0.8).StopEarly(Splits.Holdout(0.2), patience: 3,
                    scores: [stop == "callback" ? new ValidationScore("delayed", Delayed, BestScore.Smallest)
                        : ValidationScore.MeanAbsoluteError]);
        var options = new FitOptions { Seed = (ulong)seed, MaxDegreeOfParallelism = workers };
        var model = probe.Run(() => progress is null ? plan.Fit(x, y, options, probe.Token)
            : plan.FitWithProgress(x, y, progress, options: options, cancellationToken: probe.Token),
            trial: mode == "trial", poll: mode == "poll");
        if (warm)
        {
            return;
        }

        if (model is not null)
        {
            var report = model.EarlyStopping!;
            var scores = report.Scores.Single();
            if ((progress?.Read() is { } last && (last.CompletedTrees != scores.Count - 1 ||
                last.BestTreeCount != model.TreeCount || last.Score != scores[^1] || last.BestScore != scores[model.TreeCount]))
                || (y.Length == 4 && (scores.Count != 4 || model.TreeCount != 1)))
            {
                throw new InvalidOperationException("Incorrect round or score");
            }

            Check($"trees-{y.Length}-{seed}", w =>
            {
                w.Write(model.TreeCount);
                w.Write(scores.Count);
                foreach (var score in scores)
                {
                    w.Write(score);
                }

                w.Write(report.HeldOutRows.Count);
                foreach (var row in report.HeldOutRows)
                {
                    w.Write(row);
                }

                foreach (var value in model.Predict(x))
                {
                    w.Write(value);
                }
            });
        }
        else if (stop != "reader" && progress!.Read().CompletedTrees != 0)
        {
            throw new InvalidOperationException("Published a partial round");
        }

        if (mode is "before-stop" or "after-stop")
        {
            if (progress!.Read().Phase != BoostingPhase.Preparing)
            {
                throw new InvalidOperationException("Published an initial prediction during preparation");
            }

            // With 1,024 rows both loops run serially even when four workers are available.
            if (workers == 1 || y.Length == 1024)
            {
                var chunks = y.Length switch { 1024 => 1, 8192 => 3, 65536 => 20, _ => throw new InvalidOperationException() };
                var expected = mode == "after-stop" ? 1 : stop == "column" ? 12 : chunks;
                var started = probe.AfterRequest(stop);
                var finished = probe.AfterRequest(stop + "Done");
                if (started != expected - 1 || finished != expected)
                {
                    throw new InvalidOperationException($"{stop} after cancellation: starts {started} (expected {expected - 1}), " +
                        $"finishes {finished} (expected {expected}).");
                }
            }
        }

        probe.Write(output, mode, y.Length, seed, workers);

        double Delayed(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
        {
            if (++calls == 2)
            {
                probe.Request();
                Thread.Sleep(5);
            }

            return Metrics.MeanAbsoluteError(targets, predictions);
        }
    }

    // BoostedTreesTests.MakeData with 12 continuous columns.
    private static (Tensor<double>, double[]) Data(int rows)
    {
        const int Columns = 12;
        var random = new Philox(450);
        var x = new double[rows * Columns];
        var y = new double[rows];
        for (var i = 0; i < rows; i++)
        {
            var offset = i * Columns;
            for (var j = 0; j < Columns; j++)
            {
                x[offset + j] = random.NextDouble();
            }

            y[i] = (3 * x[offset]) + (x[offset + 1] > 0.4 ? 2 : 0) + (0.3 * random.NextDouble());
            for (var j = 0; j < Columns; j++)
            {
                if (random.NextDouble() < 0.1)
                {
                    x[offset + j] = double.NaN;
                }
            }
        }

        return (Tensor.Create(x, [rows, Columns]), y);
    }
}
