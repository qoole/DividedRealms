using System;
using System.Collections.Generic;
using System.Threading;
using NUnit.Framework;

namespace DOL.GS.Tests
{
    [TestFixture]
    public class UT_TickWorkerWatchdog
    {
        [Test]
        public void Watchdog_ShouldRestartWorker_ThatExitedUnexpectedly()
        {
            Thread[] workers = new Thread[2];
            long[] workerCycles = [TickWorkerWatchdog.IDLE_CYCLE, TickWorkerWatchdog.IDLE_CYCLE];
            List<int> restartedWorkers = [];
            using ManualResetEventSlim restartSignal = new(false);
            using ManualResetEventSlim keepIdleWorkerAlive = new(false);

            workers[0] = new Thread(keepIdleWorkerAlive.Wait)
            {
                Name = "IdleWorker",
                IsBackground = true,
            };
            workers[1] = new Thread(() => { })
            {
                Name = "ExitedWorker",
                IsBackground = true,
            };

            TickWorkerWatchdog watchdog = new(workers, workerCycles, ids =>
            {
                lock (restartedWorkers)
                    restartedWorkers.AddRange(ids);

                // Mirror ParallelTickExecutor.RestartWorkers so the exited worker isn't reported over and over.
                foreach (int id in ids)
                    workers[id] = null;

                restartSignal.Set();
            });

            workers[0].Start();
            workers[1].Start();
            watchdog.Start();

            try
            {
                Assert.That(restartSignal.Wait(TimeSpan.FromSeconds(5)), Is.True, "Watchdog didn't report the exited worker.");
            }
            finally
            {
                watchdog.Stop();
                keepIdleWorkerAlive.Set();
                workers[0].Join(TimeSpan.FromSeconds(2));
            }

            Assert.That(restartedWorkers, Does.Contain(1));
            Assert.That(restartedWorkers, Does.Not.Contain(0));
        }

        [Test]
        public void Watchdog_ShouldLeaveAloneAWorkerThatIsSlow()
        {
            Thread[] workers = new Thread[1];
            long[] workerCycles = new long[1];
            List<int> restartedWorkers = [];
            using ManualResetEventSlim interruptedSignal = new(false);
            using ManualResetEventSlim restartSignal = new(false);

            Thread worker = new(() =>
            {
                try
                {
                    Thread.Sleep(Timeout.Infinite); // Blocked in work, but in an interruptible wait.
                }
                catch (ThreadInterruptedException)
                {
                    interruptedSignal.Set();
                }
            })
            {
                Name = "StuckWorker",
                IsBackground = true,
            };

            workers[0] = worker;
            Volatile.Write(ref workerCycles[0], 1); // Work cycle started, but isn't progressing.

            TickWorkerWatchdog watchdog = new(workers, workerCycles, ids =>
            {
                lock (restartedWorkers)
                    restartedWorkers.AddRange(ids);

                foreach (int id in ids)
                    workers[id] = null;

                restartSignal.Set();
            });

            worker.Start();
            watchdog.Start();

            try
            {
                // The watchdog's worker timeout is 7.5 seconds, so this test deliberately takes that long.
                // Core interrupts it here. Ours reports it and waits: an interrupt can cut a save or a native call in half.
                Assert.That(restartSignal.Wait(TimeSpan.FromSeconds(9)), Is.False, "Watchdog restarted a worker that was still working.");
                Assert.That(interruptedSignal.IsSet, Is.False, "Watchdog interrupted a worker that was still working.");
                Assert.That(worker.IsAlive, Is.True);
            }
            finally
            {
                watchdog.Stop();
                worker.Interrupt();
                worker.Join(TimeSpan.FromSeconds(2));
            }

            Assert.That(restartedWorkers, Is.Empty);
        }

        [Test]
        public void Watchdog_ShouldNotRestart_IdleWorkers()
        {
            Thread[] workers = new Thread[1];
            long[] workerCycles = [TickWorkerWatchdog.IDLE_CYCLE];
            int restartCount = 0;
            using ManualResetEventSlim keepWorkerAlive = new(false);

            workers[0] = new Thread(keepWorkerAlive.Wait)
            {
                Name = "IdleWorker",
                IsBackground = true,
            };

            TickWorkerWatchdog watchdog = new(workers, workerCycles, ids => Interlocked.Increment(ref restartCount));

            workers[0].Start();
            watchdog.Start();

            try
            {
                Thread.Sleep(500); // Give the watchdog several of its 100 ms polls.
                Assert.That(Volatile.Read(ref restartCount), Is.Zero, "Watchdog restarted an idle worker.");
            }
            finally
            {
                watchdog.Stop();
                keepWorkerAlive.Set();
                workers[0].Join(TimeSpan.FromSeconds(2));
            }
        }
    }
}
