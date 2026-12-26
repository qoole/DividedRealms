using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using NUnit.Framework;

namespace DOL.GS.Tests
{
    [TestFixture]
    public class UT_ParallelTickExecutor
    {
        [Test]
        public void InterruptedWorker_ShouldSurvive_AndKeepProcessingWork()
        {
            List<Exception> fatalErrors = [];
            ParallelTickExecutor executor = new(2, "TestGameLoop", new TickExecutorInitParams(fatalErrors.Add, static () => 0));
            bool started = false;

            try
            {
                Assert.That(executor.Start(), Is.True);
                started = true;

                FieldInfo workersField = typeof(ParallelTickExecutor).GetField("_workers", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(workersField, Is.Not.Null);

                Thread[] workers = (Thread[]) workersField.GetValue(executor);
                Assert.That(workers.Length, Is.EqualTo(1)); // Degree of parallelism includes the caller.

                Thread originalWorker = workers[0];
                Assert.That(originalWorker, Is.Not.Null);
                Assert.That(originalWorker.IsAlive, Is.True);

                Thread.Sleep(50); // Let the worker settle into its work semaphore wait.
                originalWorker.Interrupt(); // A late interrupt that lands in the idle wait.

                // Core lets it die and starts another. Ours survives, so the next batch isn't stranded.
                Assert.That(originalWorker.Join(500), Is.False, "Interrupted worker exited.");
                Assert.That(workers[0], Is.SameAs(originalWorker));

                List<int> items = Enumerable.Range(0, 100).ToList();
                int processed = 0;
                executor.ExecuteForEach(items, items.Count, _ => Interlocked.Increment(ref processed));
                Assert.That(processed, Is.EqualTo(items.Count));
                Assert.That(fatalErrors, Is.Empty);
            }
            finally
            {
                if (started)
                    executor.Dispose();
            }
        }
    }
}
