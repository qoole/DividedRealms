using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using DOL.GS;
using NUnit.Framework;

namespace DOL.UnitTests
{
    [TestFixture, NonParallelizable]
    public class UT_SharedSemaphoreTickExecutor
    {
        [TestCase(2)] // One thread never comes here: the game loop uses the serial executor then.
        [TestCase(12)]
        [TestCase(32)]
        public void EveryItemRunsExactlyOnce(int parallelism)
        {
            using TickExecutor executor = Start(parallelism);

            for (int round = 0; round < 3000; round++)
            {
                int[] runs = new int[round % 97];
                List<int> items = Enumerable.Range(0, runs.Length).ToList();
                executor.ExecuteForEach(items, items.Count, item =>
                {
                    if (item % 13 == 0)
                        Thread.SpinWait(200);

                    Interlocked.Increment(ref runs[item]);
                });
                Assert.That(runs, Is.All.EqualTo(1), $"round {round}");
            }
        }

        [Test]
        public void EveryShardedItemRunsExactlyOnce()
        {
            using TickExecutor executor = Start(8);
            int[] runs = new int[600];
            List<int>[] shards = [Enumerable.Range(0, 250).ToList(), [], Enumerable.Range(250, 349).ToList(), [599]];

            for (int round = 0; round < 1000; round++)
                executor.ExecuteForEachSharded(shards, [0, 250, 250, 599], 600, item => Interlocked.Increment(ref runs[item]));

            Assert.That(runs, Is.All.EqualTo(1000));
        }

        [Test]
        public void ItemError_IsThrownByTheCallerAfterEveryWorkerIsDone()
        {
            bool fatalCalled = false;
            TickExecutor executor = TickExecutorFactory.CreateParallel(4, "SemaphoreTest", new(_ => fatalCalled = true, static () => 0), true, 0);
            executor.Start();
            int running = 0;
            List<int> items = Enumerable.Range(0, 100).ToList();
            Assert.Throws<InvalidOperationException>(() => executor.ExecuteForEach(items, items.Count, item =>
            {
                Interlocked.Increment(ref running);

                try
                {
                    Thread.Sleep(1);

                    if (item == 50)
                        throw new InvalidOperationException();
                }
                finally
                {
                    Interlocked.Decrement(ref running);
                }
            }));
            Assert.That(running, Is.Zero);
            Assert.That(fatalCalled, Is.False, "A worker that stops the server waits for the game loop, which waits for it.");
            executor.Dispose();
        }

        private static TickExecutor Start(int parallelism)
        {
            TickExecutor executor = TickExecutorFactory.CreateParallel(parallelism, "SemaphoreTest", new(static _ => { }, static () => 0), true, 0);
            Assert.That(executor, Is.TypeOf<SharedSemaphoreTickExecutor>());
            executor.Start();
            return executor;
        }
    }
}
