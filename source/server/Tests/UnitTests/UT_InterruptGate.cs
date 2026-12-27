using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using DOL.Database;
using DOL.Database.Handlers;
using DOL.GS;
using DOL.Threading;
using NUnit.Framework;

namespace DOL.UnitTests
{
    [TestFixture, NonParallelizable]
    public class UT_InterruptGate
    {
        [Test]
        public void OpenGate_LetsTheInterruptThrough()
        {
            using Subject subject = new(static wait => wait());
            Assert.That(subject.Gate.TryInterrupt(subject.Thread, static () => true), Is.True);
            Assert.That(subject.WaitForInterrupt(), Is.True);
        }

        [Test]
        public void Protect_KeepsTheInterruptOut_UntilItEnds()
        {
            using ManualResetEventSlim leaveSave = new(false);
            using Subject subject = new(wait =>
            {
                using (InterruptGate.Protect())
                {
                    using (InterruptGate.Protect()) { } // Ending an inner save must not open the outer one.
                    leaveSave.Wait();
                }

                wait();
            });

            Assert.That(subject.Gate.TryInterrupt(subject.Thread, static () => true), Is.False);
            leaveSave.Set();
            SpinWait.SpinUntil(() => !subject.Gate.IsClosed, 5000);
            Assert.That(subject.Gate.TryInterrupt(subject.Thread, static () => true), Is.True);
            Assert.That(subject.WaitForInterrupt(), Is.True);
        }

        [Test]
        public void TryInterrupt_DoesNothing_WhenNoLongerNeeded()
        {
            using Subject subject = new(static wait => wait());
            Assert.That(subject.Gate.TryInterrupt(subject.Thread, static () => false), Is.False);
            Assert.That(subject.Gate.TryInterrupt(subject.Thread, static () => true), Is.True, "The refused attempt left the gate shut.");
        }

        // The point of the gate: an interrupt sent just before a save begins must not land inside it.
        [Test]
        public void InterruptsNeverLandInAProtectedPart()
        {
            const int Rounds = 4000;
            InterruptGate gate = null;
            int landedInside = 0;
            int landedOutside = 0;
            int settled = 0;
            using ManualResetEventSlim ready = new(false);
            Thread worker = new(() =>
            {
                gate = InterruptGate.ForCurrentThread();
                ready.Set();

                for (int round = 0; round < Rounds; round++)
                {
                    gate.Open();

                    try
                    {
                        Thread.SpinWait(round % 64);

                        if (round % 4 == 0)
                            Thread.Sleep(1);
                    }
                    catch (ThreadInterruptedException)
                    {
                        landedOutside++;
                    }

                    try
                    {
                        using (InterruptGate.Protect())
                        {
                            if (round % 8 == 0)
                                Thread.Sleep(1);
                            else
                                Wait(0);
                        }
                    }
                    catch (ThreadInterruptedException)
                    {
                        landedInside++;
                    }

                    gate.Close();

                    if (gate.Settle())
                        settled++;

                    try
                    {
                        Wait(0);
                    }
                    catch (ThreadInterruptedException)
                    {
                        landedInside++;
                    }
                }
            }) { IsBackground = true };
            worker.Start();
            ready.Wait();
            int sent = 0;

            while (worker.IsAlive)
            {
                if (gate.TryInterrupt(worker, static () => true))
                    sent++;
            }

            TestContext.Out.WriteLine($"sent {sent}, thrown outside a save {landedOutside}, rounds with an interrupt {settled}");
            Assert.That(sent, Is.GreaterThan(100), "The test hardly interrupted anything.");
            Assert.That(landedOutside, Is.GreaterThan(0));
            Assert.That(landedInside, Is.Zero);

            static void Wait(int milliseconds)
            {
                using ManualResetEvent never = new(false);
                never.WaitOne(milliseconds);
            }
        }

        [TestCase("save")]
        [TestCase("add")]
        [TestCase("delete")]
        [TestCase("atomic")]
        [TestCase("raw")]
        public void DatabaseWrite_IsProtected(string write)
        {
            string path = TemporarySqlite.NewDatabasePath("daoc-interrupt-gate");

            try
            {
                SqliteObjectDatabase database = new($"Data Source={path};Version=3;Pooling=False;");
                database.RegisterDataObject(typeof(DbSinglePermission));
                DbSinglePermission row = new() { PlayerID = "p", Command = "before" };
                Assert.That(database.AddObject(row), Is.True);
                row.Command = "after";

                object writeLock = typeof(SqlObjectDatabase)
                    .GetProperty("WriteSerializationLock", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(database);
                bool result = false;
                Subject subject;

                // The write has begun and waits for the writer in front of it.
                lock (writeLock)
                {
                    subject = new(_ => result = write switch
                    {
                        "save" => database.SaveObject(row),
                        "add" => database.AddObject(new DbSinglePermission() { PlayerID = "q", Command = "new" }),
                        "delete" => database.DeleteObject(row),
                        "atomic" => database.SaveObjectsAtomically([row]),
                        _ => database.ExecuteNonQuery("UPDATE `singlepermission` SET `Command` = 'raw'")
                    });
                    Assert.That(SpinWait.SpinUntil(() => subject.Gate.IsClosed, 5000), Is.True, "The write can be interrupted.");
                    Assert.That(subject.Gate.TryInterrupt(subject.Thread, static () => true), Is.False);
                }

                using (subject)
                {
                    Assert.That(subject.Thread.Join(10000), Is.True);
                    Assert.That(result, Is.True);
                }
            }
            finally
            {
                TemporarySqlite.DeleteDatabase(path);
            }
        }

        [Test]
        public void HolderOfTheDatabaseWriteLock_IsProtected_AndHoldersOfOtherLocksAreNot()
        {
            object gate = new();

            using (Subject saving = new(wait => { using (AiProfile.Lock(gate, AiSystem.LockDatabaseWrite)) wait(); }))
                Assert.That(saving.Gate.TryInterrupt(saving.Thread, static () => true), Is.False);

            using (Subject other = new(wait => { using (AiProfile.Lock(gate, AiSystem.LockCoordinator)) wait(); }))
                Assert.That(other.Gate.TryInterrupt(other.Thread, static () => true), Is.True);
        }

        // Several writes that belong together: the gate must be closed from the first look at the database on.
        [Test]
        public void PlayerAndBotSaves_AreProtectedAsAWhole()
        {
            GameServer previous = GameServer.Instance;
            GameServer.LoadTestDouble((Server) RuntimeHelpers.GetUninitializedObject(typeof(Server)));
            InterruptGate gate = InterruptGate.ForCurrentThread();

            try
            {
                GamePlayer player = (GamePlayer) RuntimeHelpers.GetUninitializedObject(typeof(GamePlayer));
                GameClient client = (GameClient) RuntimeHelpers.GetUninitializedObject(typeof(GameClient));
                typeof(GameClient).GetProperty(nameof(GameClient.Account)).SetValue(client, new DbAccount());
                typeof(GamePlayer).GetField("m_client", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(player, client);
                GameBot bot = (GameBot) RuntimeHelpers.GetUninitializedObject(typeof(GameBot));
                bot.DatabaseID = 5;
                gate.Open();
                Assert.That(ClosedAtFirstUse(player.SaveIntoDatabase), Is.True, "player");
                Assert.That(ClosedAtFirstUse(() => BotDatabase.DeleteBot(bot)), Is.True, "bot");
                player.InternalID = "owner";
                typeof(GameBot).GetProperty(nameof(GameBot.Owner)).SetValue(bot, player);
                Assert.That(ClosedAtFirstUse(() => BotDatabase.SaveBot(bot)), Is.True, "bot settings");
                GamePlayerInventory inventory = new(player);
                Assert.That(inventory.LoadInventory("owner", new List<DbInventoryItem>
                {
                    new() { OwnerID = "owner", SlotPosition = (int) eInventorySlot.FirstBackpack, Template = new DbItemTemplate(), Dirty = true, IsPersisted = true }
                }), Is.True);
                inventory.AllItems.Single().Dirty = true;
                Assert.That(ClosedAtFirstUse(() => inventory.SaveIntoDatabase("owner")), Is.True, "player's items");
                Assert.That(ClosedAtFirstUse(() => GameServer.Database.SelectAllObjects<DbAccount>()), Is.False, "a read on its own");
                Assert.That(gate.IsClosed, Is.False);
            }
            finally
            {
                gate.Close();
                GameServer.LoadTestDouble(previous);
            }
        }

        private static bool? ClosedAtFirstUse(Action work)
        {
            ProbeDatabase.ClosedAtFirstUse = null;
            work();
            return ProbeDatabase.ClosedAtFirstUse;
        }

        private sealed class Server : GameServer
        {
            private static readonly IObjectDatabase Probe = DispatchProxy.Create<IObjectDatabase, ProbeDatabase>();
            protected override IObjectDatabase DataBaseImpl => Probe;
        }

        public class ProbeDatabase : UT_UnobservedConcentration.EmptyReads
        {
            public static bool? ClosedAtFirstUse;

            protected override object Invoke(MethodInfo method, object[] arguments)
            {
                ClosedAtFirstUse ??= InterruptGate.ForCurrentThread().IsClosed;
                return base.Invoke(method, arguments);
            }
        }

        // A thread with an open gate that is waiting somewhere in the given work.
        private sealed class Subject : IDisposable
        {
            private readonly ManualResetEvent _release = new(false);
            private readonly ManualResetEventSlim _interrupted = new(false);

            public Thread Thread { get; }
            public InterruptGate Gate { get; private set; }

            public Subject(Action<Action> work)
            {
                using ManualResetEventSlim started = new(false);
                Thread = new(() =>
                {
                    Gate = InterruptGate.ForCurrentThread();
                    Gate.Open();
                    started.Set();

                    try
                    {
                        work(() => _release.WaitOne());
                    }
                    catch (ThreadInterruptedException)
                    {
                        _interrupted.Set();
                    }

                    Gate.Close();
                    Gate.Settle();
                }) { IsBackground = true };
                Thread.Start();
                started.Wait();
                Assert.That(SpinWait.SpinUntil(() => (Thread.ThreadState & ThreadState.WaitSleepJoin) != 0, 10000), Is.True, "It never waited.");
            }

            public bool WaitForInterrupt()
            {
                return _interrupted.Wait(5000);
            }

            public void Dispose()
            {
                _release.Set();
                Assert.That(Thread.Join(10000), Is.True);
            }
        }
    }
}
