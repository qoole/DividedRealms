using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using DOL.GS;
using NUnit.Framework;

namespace DOL.UnitTests
{
    // Synthetic: spinning items on an otherwise idle test process, not a game world. Run it by name; the results are in
    // tick-executor-benchmark.txt in the test output folder.
    [TestFixture, NonParallelizable]
    [Explicit("Compares the two ways of waking tick workers. Synthetic, a few minutes, wants an idle PC.")]
    public class UT_TickExecutorBenchmark
    {
        [Test]
        public void CompareWaysOfWakingWorkers()
        {
            Write($"SYNTHETIC benchmark, {Environment.ProcessorCount} logical cores, .NET {Environment.Version}");

            foreach (int parallelism in new[] { Environment.ProcessorCount, Math.Max(2, Environment.ProcessorCount / 4) })
            {
                foreach (int pauseMs in new[] { 0, 10 })
                {
                    foreach (bool sharedSemaphore in new[] { false, true, false, true })
                    {
                        using TickExecutor executor = TickExecutorFactory.CreateParallel(parallelism, "Benchmark", new(static _ => { }, static () => 0), sharedSemaphore, 0);
                        executor.Start();
                        string name = $"{(sharedSemaphore ? "shared semaphore" : "own signals     ")} threads={parallelism} pause={pauseMs}ms";
                        Measure(executor, name + " 5000 tiny ", 5000, static _ => Thread.SpinWait(1), pauseMs);
                        Measure(executor, name + " 24 uneven ", 24, static item => Thread.SpinWait(item == 23 ? 20000 : 500), pauseMs);
                    }
                }
            }
        }

        public static void Measure(TickExecutor executor, string name, int count, Action<int> action, int pauseMs)
        {
            int rounds = pauseMs == 0 ? 5000 : 300;
            int warmup = rounds / 6;
            List<int> items = Enumerable.Range(0, count).ToList();
            double[] microseconds = new double[rounds];
            TimeSpan processorTime = default;
            long started = 0;

            for (int round = -warmup; round < rounds; round++)
            {
                if (round == 0)
                {
                    processorTime = Process.GetCurrentProcess().TotalProcessorTime;
                    started = Stopwatch.GetTimestamp();
                }

                if (pauseMs > 0)
                    Thread.Sleep(pauseMs); // Lets the workers fall asleep, as between two ticks.

                long begin = Stopwatch.GetTimestamp();
                executor.ExecuteForEach(items, count, action);

                if (round >= 0)
                    microseconds[round] = Stopwatch.GetElapsedTime(begin).TotalMicroseconds;
            }

            double wall = Stopwatch.GetElapsedTime(started).TotalMicroseconds;
            double processor = (Process.GetCurrentProcess().TotalProcessorTime - processorTime).TotalMicroseconds;
            Array.Sort(microseconds);
            Write(FormattableString.Invariant(
                $"{name} median={microseconds[rounds / 2]:F0}us p99={microseconds[rounds * 99 / 100]:F0}us cores busy={processor / wall:F1}"));
        }

        private static void Write(string line)
        {
            TestContext.Out.WriteLine(line);
            File.AppendAllText(Path.Combine(TestContext.CurrentContext.WorkDirectory, "tick-executor-benchmark.txt"), line + Environment.NewLine);
        }
    }
}
