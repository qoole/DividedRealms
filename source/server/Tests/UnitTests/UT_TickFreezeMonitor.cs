using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using DOL.Database;
using DOL.GS;
using DOL.GS.ServerProperties;
using DOL.Threading;
using NUnit.Framework;

namespace DOL.UnitTests
{
    // The tests hand the monitor its time, so 30 s and more pass at once. Its own thread adds the real time on top.
    [TestFixture, NonParallelizable]
    public class UT_TickFreezeMonitor
    {
        [TestCase(false)]
        [TestCase(true)]
        public void SlowItem_IsReportedAfter30Seconds_ThenEveryMinute_ThenOnceWhenItEnds(bool sharedSemaphore)
        {
            using Frozen frozen = new(sharedSemaphore, 0);
            using ManualResetEventSlim release = new(false);
            frozen.StartBatch(100, index => { if (index is 3 or 60) release.Wait(); });
            frozen.WaitUntilWaiting(2);

            frozen.Pass(25);
            Assert.That(frozen.Reports, Is.Empty);
            frozen.Pass(5);
            Assert.That(frozen.Reports, Has.Count.EqualTo(1));
            Assert.That(frozen.Reports[0], Does.StartWith("SERVER_FROZEN stage=").And.Contains("threads=2").And.Contains(nameof(Item)).And.Contains("waiting"));
            frozen.Pass(50);
            Assert.That(frozen.Reports, Has.Count.EqualTo(1));
            frozen.Pass(10);
            Assert.That(frozen.Reports, Has.Count.EqualTo(2));
            frozen.Pass(600);
            Assert.That(frozen.Reports, Has.Count.EqualTo(12));

            release.Set();
            frozen.FinishBatch();
            frozen.Pass(5);
            Assert.That(frozen.Reports, Has.Count.EqualTo(12), "not said too early");
            frozen.Pass(100);
            Assert.That(frozen.Reports, Has.Count.EqualTo(13));
            Assert.That(frozen.Reports[^1], Does.StartWith("SERVER_FROZEN ended").And.Match("seconds=69\\d:"));
            Assert.That(frozen.Done, Is.EqualTo(100));
            Assert.That(frozen.Interrupted, Is.Zero);
        }

        [Test]
        public void ItemsThatKeepComing_AreNotAFreeze()
        {
            using Frozen frozen = new(false, 30, degreeOfParallelism: 1);
            using SemaphoreSlim next = new(0);
            frozen.StartBatch(10, _ => next.Wait());

            // Every item takes 25 s, the batch more than four minutes.
            for (int i = 0; i < 10; i++)
            {
                frozen.WaitUntilWaiting(1);
                frozen.Pass(25);
                next.Release();
                Assert.That(SpinWait.SpinUntil(() => frozen.Done == i + 1, 5000), Is.True);
            }

            frozen.FinishBatch();
            Assert.That(frozen.Reports, Is.Empty);
        }

        [Test]
        public void IdleExecutor_IsNeverReported()
        {
            using Frozen frozen = new(false, 30);
            frozen.StartBatch(100, static _ => { });
            frozen.FinishBatch();
            frozen.Pass(1000);
            Assert.That(frozen.Reports, Is.Empty);
        }

        [Test]
        public void Deadlock_IsEndedByOneInterrupt_AndOnlyOneItemIsLost()
        {
            using Frozen frozen = new(false, 120);
            object first = new();
            object second = new();
            using Barrier bothHoldOne = new(2);
            int holding = 0;
            frozen.StartBatch(200, index =>
            {
                if (index is not (3 or 150))
                    return;

                lock (index == 3 ? first : second)
                {
                    bothHoldOne.SignalAndWait();
                    Interlocked.Increment(ref holding);
                    lock (index == 3 ? second : first) { }
                }
            });
            Assert.That(SpinWait.SpinUntil(() => Volatile.Read(ref holding) == 2, 5000), Is.True);
            frozen.WaitUntilWaiting(2);

            frozen.Pass(110);
            Assert.That(frozen.Reports.Count(static x => x.Contains("interrupt:")), Is.Zero);
            Assert.That(frozen.BatchEnded, Is.False);
            frozen.Pass(10);
            frozen.FinishBatch();

            Assert.That(frozen.Reports.Count(static x => x.Contains("interrupt:")), Is.EqualTo(1));
            Assert.That(frozen.Done, Is.EqualTo(199));
            Assert.That(frozen.Interrupted, Is.EqualTo(1));

            // The world goes on with every worker.
            for (int i = 0; i < 50; i++)
            {
                frozen.StartBatch(200, static _ => { });
                frozen.FinishBatch();
                Assert.That(frozen.Done, Is.EqualTo(200));
            }
        }

        [Test]
        public void Interrupt_IsOffByDefault()
        {
            using Frozen frozen = new(false, 0);
            using ManualResetEventSlim release = new(false);
            frozen.StartBatch(10, index => { if (index == 5) release.Wait(); });
            frozen.WaitUntilWaiting(1);
            frozen.Pass(3600);
            Assert.That(frozen.BatchEnded, Is.False);
            release.Set();
            frozen.FinishBatch();
            Assert.That(frozen.Interrupted, Is.Zero);
            Assert.That(frozen.Done, Is.EqualTo(10));
        }

        [Test]
        public void ThreadInsideASave_IsLeftAlone_AndAnotherIsChosen()
        {
            using Frozen frozen = new(false, 120);
            using ManualResetEventSlim saveMayEnd = new(false);
            using ManualResetEventSlim never = new(false);
            frozen.StartBatch(50, index =>
            {
                if (index == 7)
                {
                    using (InterruptGate.Protect())
                        saveMayEnd.Wait();
                }
                else if (index == 40)
                    never.Wait();
            });
            frozen.WaitUntilWaiting(2);
            frozen.Pass(130);
            Assert.That(SpinWait.SpinUntil(() => frozen.Interrupted == 1, 5000), Is.True);
            Assert.That(frozen.InterruptedItems, Is.EqualTo(new[] { 40 }));
            frozen.Pass(600);
            Assert.That(frozen.BatchEnded, Is.False);
            Assert.That(frozen.Reports[^1], Does.Contain("inside a save"));
            saveMayEnd.Set();
            frozen.FinishBatch();
            Assert.That(frozen.Done, Is.EqualTo(49));
        }

        [Test]
        public void OnlyThreadIsSaving_ItIsInterruptedOnlyAfterTheSave()
        {
            using Frozen frozen = new(false, 120);
            using ManualResetEventSlim saveMayEnd = new(false);
            using ManualResetEventSlim never = new(false);
            bool saved = false;
            frozen.StartBatch(50, index =>
            {
                if (index != 7)
                    return;

                using (InterruptGate.Protect())
                {
                    saveMayEnd.Wait();
                    saved = true;
                }

                never.Wait();
            });
            frozen.WaitUntilWaiting(1);
            frozen.Pass(600);
            Assert.That(frozen.Interrupted, Is.Zero);
            saveMayEnd.Set();
            Assert.That(SpinWait.SpinUntil(() => { frozen.Pass(1); return frozen.Interrupted == 1; }, 5000), Is.True);
            frozen.FinishBatch();
            Assert.That(saved, Is.True);
            Assert.That(frozen.InterruptedItems, Is.EqualTo(new[] { 7 }));
        }

        [Test]
        public void EndlessLoop_IsSaidToBeHopeless_AndNobodyElseIsInterruptedForIt()
        {
            using Frozen frozen = new(false, 120);
            using ManualResetEventSlim release = new(false);
            bool loop = true;
            frozen.StartBatch(50, index =>
            {
                if (index == 7)
                {
                    while (Volatile.Read(ref loop)) { }
                }
                else if (index == 40)
                    release.Wait();
            });
            frozen.WaitUntilWaiting(1, busy: 1);
            frozen.Pass(600);
            Assert.That(frozen.Reports[^1], Does.Contain("busy").And.Contains("endless loop").And.Contains("restart the server"));
            Assert.That(frozen.Reports, Has.None.Contains("interrupt:"));
            Volatile.Write(ref loop, false);
            release.Set();
            frozen.FinishBatch();
            Assert.That(frozen.Interrupted, Is.Zero);
            Assert.That(frozen.Done, Is.EqualTo(50));
        }

        [Test]
        public void OneInterruptPerFreeze()
        {
            using Frozen frozen = new(false, 120);
            using ManualResetEventSlim release = new(false);
            int caught = 0;

            // Like the game services, the item catches everything itself. Then it gets stuck again.
            void Stubborn(int index)
            {
                if (index != 5)
                    return;

                try
                {
                    release.Wait();
                }
                catch (ThreadInterruptedException)
                {
                    Interlocked.Increment(ref caught);
                    release.Wait();
                }
            }

            for (int freeze = 1; freeze <= 2; freeze++)
            {
                release.Reset();
                frozen.StartBatch(10, Stubborn);
                frozen.WaitUntilWaiting(1);
                frozen.Pass(130);
                Assert.That(SpinWait.SpinUntil(() => Volatile.Read(ref caught) == freeze, 5000), Is.True);
                frozen.WaitUntilWaiting(1);
                frozen.Pass(600);
                Assert.That(caught, Is.EqualTo(freeze));
                Assert.That(frozen.Reports[^1], Does.Contain("did not end it"));
                release.Set();
                frozen.FinishBatch();
                Assert.That(frozen.Done, Is.EqualTo(10));
                frozen.Pass(11);
            }
        }

        // The lock that caused it is never released: every freed thread runs into it again.
        [Test]
        public void TheNextItemBehindTheSameLock_IsTheSameFreeze()
        {
            using Frozen frozen = new(false, 120, degreeOfParallelism: 1); // A second stuck thread would keep the freeze open.
            using ManualResetEventSlim release = new(false);
            frozen.StartBatch(1000, index => { if (index >= 990) release.Wait(); });
            AssertOneInterrupt(frozen);
            release.Set();
            frozen.FinishBatch();
            Assert.That(frozen.Done, Is.EqualTo(999));
        }

        [Test]
        public void TheNextStageBehindTheSameLock_IsTheSameFreeze()
        {
            using Frozen frozen = new(false, 120);
            using ManualResetEventSlim release = new(false);
            frozen.StartBatch(10, index => { if (index == 5) release.Wait(); });
            frozen.WaitUntilWaiting(1);
            frozen.Pass(120);
            frozen.FinishBatch();
            frozen.Pass(2);
            frozen.StartBatch(10, index => { if (index == 5) release.Wait(); });
            AssertOneInterrupt(frozen);
            release.Set();
            frozen.FinishBatch();
            Assert.That(frozen.Interrupted, Is.EqualTo(1));
        }

        private static void AssertOneInterrupt(Frozen frozen)
        {
            for (int i = 0; i < 5; i++)
            {
                frozen.WaitUntilStuck();
                frozen.Pass(200);
            }

            Assert.That(frozen.Interrupted, Is.EqualTo(1));
            Assert.That(frozen.Reports.Count(static x => x.Contains("interrupt:")), Is.EqualTo(1));
            Assert.That(frozen.Reports, Has.None.Contains("ended"));
            Assert.That(frozen.Reports[^1], Does.Contain("did not end it"));
        }

        [Test]
        public void WhileOneThreadMoves_NobodyIsInterrupted()
        {
            using Frozen frozen = new(false, 120, degreeOfParallelism: 2);
            using ManualResetEventSlim release = new(false);
            using SemaphoreSlim next = new(0);
            frozen.StartBatch(40, index => { if (index == 0) release.Wait(); else next.Wait(); });

            for (int i = 1; i <= 20; i++)
            {
                frozen.WaitUntilWaiting(2);
                frozen.Pass(25);
                next.Release();
                Assert.That(SpinWait.SpinUntil(() => frozen.Done == i, 5000), Is.True);
            }

            Assert.That(frozen.Reports, Is.Not.Empty.And.None.Contains("interrupt:").And.None.Contains("ended"));
            next.Release(100);
            release.Set();
            frozen.FinishBatch();
            Assert.That(frozen.Interrupted, Is.Zero);
        }

        // The item catches the interrupt itself, as the game services do. The next one in the same batch fails for real.
        [Test]
        public void ErrorInTheSameBatch_AfterAnInterruptTheItemCaught_StillReachesTheGameLoop()
        {
            using Frozen frozen = new(false, 120, degreeOfParallelism: 1);
            using ManualResetEventSlim never = new(false);
            frozen.StartBatch(2, index =>
            {
                if (index == 1)
                    throw new InvalidOperationException("real");

                try { never.Wait(); }
                catch (ThreadInterruptedException) { }
            });
            frozen.WaitUntilWaiting(1);
            frozen.Pass(120);
            Assert.Throws<InvalidOperationException>(frozen.FinishBatch);
        }

        // The monitor alone: its own thread looks, and a thread that moves on at the last moment is left alone.
        [TestCase(false)]
        [TestCase(true)]
        public void ItsOwnThreadLooks_AndSparesAThreadThatJustMovedOn(bool movesOn)
        {
            using ManualResetEventSlim never = new(false);
            using ManualResetEventSlim interrupted = new(false);
            using ManualResetEventSlim interruptSent = new(false);
            using ManualResetEventSlim asked = new(false);
            TickThreadProgress progress = new();
            Thread thread = new(() =>
            {
                progress.Begin();
                progress.Item = 0;

                try { never.Wait(); }
                catch (ThreadInterruptedException) { interrupted.Set(); }
            }) { IsBackground = true, Name = "Alone" };
            thread.Start();
            Assert.That(SpinWait.SpinUntil(() => progress.Item == 0 && (thread.ThreadState & ThreadState.WaitSleepJoin) != 0, 5000), Is.True);

            TickFreezeMonitor monitor = new([progress], index =>
            {
                // Reading the item's name is the last thing before the interrupt.
                if (movesOn)
                    Volatile.Write(ref progress.Item, index + 1);

                asked.Set();
                return "thing";
            }, 1, text => { if (text.Contains("interrupt:")) interruptSent.Set(); }, pollMs: 1, reportAfterMs: 5);
            typeof(TickFreezeMonitor).GetField("_interruptAfterMs", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(monitor, 10L);
            monitor.Start();

            try
            {
                Assert.That(asked.Wait(5000), Is.True, "nobody looked");
                Assert.That(interrupted.Wait(movesOn ? 300 : 5000), Is.EqualTo(!movesOn));
                Assert.That(interruptSent.Wait(movesOn ? 0 : 5000), Is.EqualTo(!movesOn));
            }
            finally
            {
                monitor.Stop();
                never.Set();
                thread.Join();
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TheReportNamesTheItemThatIsStuck(bool sharedSemaphore)
        {
            using Frozen frozen = new(sharedSemaphore, 0);
            using ManualResetEventSlim release = new(false);
            frozen.StartBatch(100, index => { if (index == 37) release.Wait(); }, special: 37);
            frozen.WaitUntilWaiting(1);
            frozen.Pass(30);
            Assert.That(frozen.Reports[0], Does.Contain(nameof(SpecialItem)));
            release.Set();
            frozen.FinishBatch();
        }

        [TestCase(false, 0, 0)]
        [TestCase(false, 120, 120_000)]
        [TestCase(true, 0, 0)]
        [TestCase(true, 120, 0)]
        public void TheServerSettingsChooseTheExecutor(bool sharedSemaphore, int interruptSeconds, long interruptAfterMs)
        {
            bool oldShared = Properties.GAME_LOOP_SHARED_WORKER_SEMAPHORE;
            int oldInterrupt = Properties.GAME_LOOP_FREEZE_INTERRUPT_SECONDS;

            try
            {
                Properties.GAME_LOOP_SHARED_WORKER_SEMAPHORE = sharedSemaphore;
                Properties.GAME_LOOP_FREEZE_INTERRUPT_SECONDS = interruptSeconds;
                TickExecutorInitParams parameters = new(static _ => { }, static () => 0);
                Assert.That(TickExecutorFactory.Create(1, "SettingsTest", parameters), Is.TypeOf<SerialTickExecutor>());

                TickExecutor executor = TickExecutorFactory.Create(2, "SettingsTest", parameters);
                Assert.That(executor, Is.TypeOf(sharedSemaphore ? typeof(SharedSemaphoreTickExecutor) : typeof(ParallelTickExecutor)));
                object monitor = executor.GetType().GetField("_freezeMonitor", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(executor);
                Assert.That(typeof(TickFreezeMonitor).GetField("_interruptAfterMs", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(monitor),
                    Is.EqualTo(interruptAfterMs));
            }
            finally
            {
                Properties.GAME_LOOP_SHARED_WORKER_SEMAPHORE = oldShared;
                Properties.GAME_LOOP_FREEZE_INTERRUPT_SECONDS = oldInterrupt;
            }
        }

        [Test]
        public void ErrorAfterAnInterruptedItem_StillReachesTheGameLoop()
        {
            using Frozen frozen = new(false, 120, degreeOfParallelism: 2);
            using ManualResetEventSlim never = new(false);
            frozen.StartBatch(2, index =>
            {
                try { never.Wait(); }
                catch (ThreadInterruptedException) { }
            });
            frozen.WaitUntilWaiting(2);
            frozen.Pass(130);
            Assert.That(SpinWait.SpinUntil(() => frozen.Done == 1, 5000), Is.True);
            never.Set();
            frozen.FinishBatch();

            frozen.StartBatch(2, static _ => throw new InvalidOperationException("real"));
            Assert.Throws<InvalidOperationException>(frozen.FinishBatch);
        }

        [Test]
        public void SingleItemOnTheMainThread_IsReportedAndCanBeGivenUp()
        {
            using Frozen frozen = new(false, 120);
            using ManualResetEventSlim never = new(false);
            frozen.StartBatch(1, _ => never.Wait());
            frozen.WaitUntilWaiting(1);
            frozen.Pass(130);
            frozen.FinishBatch();
            Assert.That(frozen.Reports[0], Does.Contain(nameof(Item)));
            Assert.That(frozen.Interrupted, Is.EqualTo(1));
        }

        [Test]
        public void SharedSemaphore_IsNeverInterrupted_EvenWhenTheSettingIsOn()
        {
            using Frozen frozen = new(true, 120);
            using ManualResetEventSlim release = new(false);
            frozen.StartBatch(10, index => { if (index == 5) release.Wait(); });
            frozen.WaitUntilWaiting(1);
            frozen.Pass(3600);
            Assert.That(frozen.Reports, Is.Not.Empty);
            Assert.That(frozen.BatchEnded, Is.False);
            release.Set();
            frozen.FinishBatch();
            Assert.That(frozen.Interrupted, Is.Zero);
            Assert.That(frozen.Done, Is.EqualTo(10));
        }

        [Test]
        public void Item_IsNamedInTheReport()
        {
            GameServer previous = GameServer.Instance;
            GameServer.LoadTestDouble((Server) RuntimeHelpers.GetUninitializedObject(typeof(Server)));

            try
            {
                NameItems();
            }
            finally
            {
                GameServer.LoadTestDouble(previous);
            }
        }

        private sealed class Server : GameServer
        {
            private static readonly IObjectDatabase Empty = DispatchProxy.Create<IObjectDatabase, UT_UnobservedConcentration.EmptyReads>();
            protected override IObjectDatabase DataBaseImpl => Empty;
        }

        private static void NameItems()
        {
            GameNPC npc = (GameNPC) RuntimeHelpers.GetUninitializedObject(typeof(GameNPC));
            typeof(GameObject).GetField("m_name", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(npc, "Legion");
            typeof(GameObject).GetField("m_ObjectID", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(npc, (ushort) 77);
            Assert.That(TickItemDescription.Of(npc), Is.EqualTo("GameNPC \"Legion\" (id 77, region 0)"));
            Assert.That(TickItemDescription.Of(new ECSGameTimer(npc, static _ => 0)), Does.StartWith("timer ").And.EndsWith("of GameNPC \"Legion\" (id 77, region 0)"));
            Assert.That(TickItemDescription.Of(null), Is.EqualTo("nothing"));
            Assert.That(TickItemDescription.Of(new Item(1)), Is.EqualTo(nameof(Item)));
        }

        private record Item(int Index);
        private sealed record SpecialItem(int Index) : Item(Index);

        // An executor with a batch running on its own caller thread, and a monitor whose time the test decides.
        private sealed class Frozen : IDisposable
        {
            private readonly TickExecutor _executor;
            private readonly TickFreezeMonitor _monitor;
            private readonly TickThreadProgress[] _progress;
            private readonly List<string> _reports = [];
            private readonly List<int> _interruptedItems = [];
            private readonly Thread _caller;
            private readonly AutoResetEvent _begin = new(false);
            private readonly ManualResetEventSlim _ended = new(true);
            private Action _batch;
            private Exception _error;
            private int _done;

            public int Done => Volatile.Read(ref _done);
            public bool BatchEnded => _ended.IsSet;
            public List<string> Reports { get { lock (_reports) return [.. _reports]; } }
            public int[] InterruptedItems { get { lock (_interruptedItems) return [.. _interruptedItems]; } }
            public int Interrupted => InterruptedItems.Length;

            public Frozen(bool sharedSemaphore, int interruptSeconds, int degreeOfParallelism = 4)
            {
                _executor = TickExecutorFactory.CreateParallel(degreeOfParallelism, "FreezeTest", new(static _ => { }, static () => 0), sharedSemaphore, interruptSeconds);
                Assert.That(_executor, Is.TypeOf(sharedSemaphore ? typeof(SharedSemaphoreTickExecutor) : typeof(ParallelTickExecutor)));
                _monitor = (TickFreezeMonitor) Field(_executor, "_freezeMonitor").GetValue(_executor);
                _progress = (TickThreadProgress[]) Field(_executor, "_progress").GetValue(_executor);
                Action<string> report = text => { lock (_reports) _reports.Add(text); };
                Field(_monitor, "_report").SetValue(_monitor, report);
                using ManualResetEventSlim started = new(false);
                _caller = new(() =>
                {
                    _executor.Start();
                    started.Set();

                    while (true)
                    {
                        _begin.WaitOne();

                        if (_batch == null)
                            return;

                        try { _batch(); }
                        catch (Exception e) { _error = e; }
                        finally { _ended.Set(); }
                    }
                }) { IsBackground = true, Name = "FreezeTest" };
                _caller.Start();
                started.Wait();
            }

            public void StartBatch(int count, Action<int> action, int special = -1)
            {
                List<Item> items = Enumerable.Range(0, count).Select(x => x == special ? new SpecialItem(x) : new Item(x)).ToList();
                _done = 0;
                _error = null;
                _ended.Reset();
                _batch = () => _executor.ExecuteForEach(items, items.Count, item =>
                {
                    try
                    {
                        action(item.Index);
                    }
                    catch (ThreadInterruptedException)
                    {
                        lock (_interruptedItems)
                            _interruptedItems.Add(item.Index);

                        throw;
                    }

                    Interlocked.Increment(ref _done);
                });
                _begin.Set();
            }

            // Until this many threads wait inside an item and every other one, busy ones aside, is done with the batch.
            public void WaitUntilWaiting(int threads, int busy = 0)
            {
                Assert.That(SpinWait.SpinUntil(() =>
                {
                    TickThreadProgress[] active = _progress.Where(static x => Volatile.Read(ref x.Batch) != TickThreadProgress.IDLE).ToArray();
                    return active.Length == threads + busy && active.Count(static x => (x.Thread.ThreadState & ThreadState.WaitSleepJoin) != 0) == threads;
                }, 10000), Is.True, "They never got stuck.");
            }

            // Until every thread still in the batch, one at least, waits.
            public void WaitUntilStuck()
            {
                Assert.That(SpinWait.SpinUntil(() =>
                {
                    TickThreadProgress[] active = _progress.Where(static x => Volatile.Read(ref x.Batch) != TickThreadProgress.IDLE).ToArray();
                    return active.Length > 0 && active.All(static x => (x.Thread.ThreadState & ThreadState.WaitSleepJoin) != 0);
                }, 10000), Is.True, "They never got stuck.");
            }

            public void Pass(int seconds)
            {
                _monitor.Check(0); // Sees where everybody is now.

                for (int i = 0; i < seconds; i++)
                    _monitor.Check(1000);
            }

            public void FinishBatch()
            {
                Assert.That(_ended.Wait(10000), Is.True, "The batch never ended.");

                if (_error != null)
                    throw _error;
            }

            public void Dispose()
            {
                if (!_ended.IsSet)
                    return; // The test failed with threads still stuck. They are background threads.

                _batch = null;
                _begin.Set();
                _caller.Join();
                _executor.Dispose();
            }

            private static FieldInfo Field(object target, string name)
            {
                return target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            }
        }
    }
}
