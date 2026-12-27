using System;
using System.Linq;
using System.Runtime.CompilerServices;
using DOL.Database;
using DOL.Database.Handlers;
using DOL.GS;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>
    /// The wait of the Personal Bind Recall Stone goes through a save and a login. The world's other items with a
    /// CanUseEvery never start this wait and must stay ready.
    /// </summary>
    [TestFixture, NonParallelizable]
    public class UT_RecallStoneWait
    {
        private const string OwnerId = "recall-stone-owner";
        private const int StoneWait = 1800;

        private sealed class DatabaseServer : GameServer
        {
            public IObjectDatabase TestDatabase;
            protected override IObjectDatabase DataBaseImpl => TestDatabase;
        }

        private sealed class LivingPlayer : GamePlayer
        {
            private LivingPlayer() : base(null, null) { }
            public override bool IsAlive => true;
        }

        // After a move the real method switches the player's weapons, which needs a player in the world.
        private sealed class PlayerInventory(GamePlayer player) : GamePlayerInventory(player)
        {
            public override void OnItemMove(DbInventoryItem fromItem, DbInventoryItem toItem, eInventorySlot fromSlot, eInventorySlot toSlot) { }
        }

        private GameServer _previousServer;
        private string _path;
        private SqliteObjectDatabase _database;

        // GameObject and GamePlayer read the database once, on first use: give them an empty one.
        [OneTimeSetUp]
        public void LoadPlayerTypes()
        {
            using EpicTestServerScope empty = new();
            RuntimeHelpers.RunClassConstructor(typeof(GameObject).TypeHandle);
            RuntimeHelpers.RunClassConstructor(typeof(GamePlayer).TypeHandle);
        }

        [SetUp]
        public void SetUp()
        {
            _path = TemporarySqlite.NewDatabasePath("daoc-recall-stone");
            _database = new SqliteObjectDatabase($"Data Source={_path};Version=3;Pooling=False;");
            _database.RegisterDataObject(typeof(DbItemTemplate));
            _database.RegisterDataObject(typeof(DbItemUnique));
            _database.RegisterDataObject(typeof(DbInventoryItem));

            _previousServer = GameServer.Instance;
            DatabaseServer server = (DatabaseServer) RuntimeHelpers.GetUninitializedObject(typeof(DatabaseServer));
            server.TestDatabase = _database;
            GameServer.LoadTestDouble(server);
        }

        [TearDown]
        public void TearDown()
        {
            GameServer.LoadTestDouble(_previousServer);
            TemporarySqlite.DeleteDatabase(_path);
        }

        [TestCase(eInventorySlot.FirstBackpack)]
        [TestCase(eInventorySlot.FirstVault)]
        public void AUsedStoneKeepsItsWaitThroughARelog(eInventorySlot slot)
        {
            GamePlayerInventory inventory = WithItem("Personal_Bind_Recall_Stone", StoneWait, slot);
            Assert.That(inventory.GetItem(slot).CanUseAgainIn, Is.Zero, "a stone that was never used is ready");

            inventory.GetItem(slot).CanUseAgainIn = StoneWait;
            Assert.That(Relog(inventory).GetItem(slot).CanUseAgainIn, Is.EqualTo(StoneWait).Within(5));
        }

        [Test]
        public void TimeSpentOfflineDoesNotCount()
        {
            GamePlayerInventory inventory = WithItem("Personal_Bind_Recall_Stone", StoneWait, eInventorySlot.FirstBackpack);
            inventory.GetItem(eInventorySlot.FirstBackpack).CanUseAgainIn = 300;
            inventory.SaveIntoDatabase(OwnerId);
            _database.ExecuteNonQuery("UPDATE `Inventory` SET `LastTimeRowUpdated` = '2001-02-03 04:05:06'");

            Assert.That(Load().GetItem(eInventorySlot.FirstBackpack).CanUseAgainIn, Is.EqualTo(300).Within(5));
        }

        [Test]
        public void LaterSavesMovesAndRelogsNeitherLoseNorRestartTheWait()
        {
            GamePlayerInventory inventory = WithItem("Personal_Bind_Recall_Stone", StoneWait, eInventorySlot.FirstBackpack);
            inventory.GetItem(eInventorySlot.FirstBackpack).CanUseAgainIn = 300;
            inventory = Relog(inventory);

            // An open change set sends nothing to the client.
            inventory.BeginChanges();
            Assert.That(inventory.MoveItem(eInventorySlot.FirstBackpack, eInventorySlot.LastBackpack, 0), Is.True);
            inventory.SaveIntoDatabase(OwnerId); // autosave, level up
            Assert.That(inventory.GetItem(eInventorySlot.LastBackpack).CanUseAgainIn, Is.EqualTo(300).Within(5));

            Assert.That(Relog(inventory).GetItem(eInventorySlot.LastBackpack).CanUseAgainIn, Is.EqualTo(300).Within(5));
        }

        [Test]
        public void AFinishedWaitIsNotBroughtBack()
        {
            GamePlayerInventory inventory = WithItem("Personal_Bind_Recall_Stone", StoneWait, eInventorySlot.FirstBackpack);
            inventory.GetItem(eInventorySlot.FirstBackpack).CanUseAgainIn = 300;
            inventory = Relog(inventory);
            inventory.GetItem(eInventorySlot.FirstBackpack).CanUseAgainIn = 0; // the wait runs out while playing

            Assert.That(Relog(inventory).GetItem(eInventorySlot.FirstBackpack).CanUseAgainIn, Is.Zero);
        }

        [TestCase(0)]
        [TestCase(90)]
        [TestCase(172800)]
        public void AnItemWhoseWaitNeverStartedStaysReady(int canUseEvery)
        {
            GamePlayerInventory inventory = WithItem("other_item", canUseEvery, eInventorySlot.FirstBackpack);

            inventory = Relog(Relog(inventory));
            Assert.That(inventory.GetItem(eInventorySlot.FirstBackpack).CanUseAgainIn, Is.Zero);
            Assert.That(_database.SelectAllObjects<DbInventoryItem>().Single().Id_nb, Is.EqualTo("other_item"));
        }

        [Test]
        public void AnAccountCompanionsSaveKeepsThePlayersWait()
        {
            GamePlayerInventory inventory = WithItem("Personal_Bind_Recall_Stone", StoneWait, eInventorySlot.FirstBackpack);
            inventory.GetItem(eInventorySlot.FirstBackpack).CanUseAgainIn = 1500;
            Assert.That(inventory.SaveIntoDatabase(OwnerId), Is.True);

            // The character is summoned as a companion of the same account, saved, and played again later.
            BotInventory companion = new();
            Assert.That(companion.LoadInventory(OwnerId, _database.SelectAllObjects<DbInventoryItem>().ToList()), Is.True);
            Assert.That(companion.GetItem(eInventorySlot.FirstBackpack).CanUseAgainIn, Is.EqualTo(1500).Within(5));
            companion.GetItem(eInventorySlot.FirstBackpack).Dirty = true;
            Assert.That(companion.SaveIntoDatabase(OwnerId), Is.True);

            Assert.That(Load().GetItem(eInventorySlot.FirstBackpack).CanUseAgainIn, Is.EqualTo(1500).Within(5));
        }

        [TestCase(1500)]
        [TestCase(0)]
        public void TheAccountVaultKeepsTheWait(int secondsLeft)
        {
            GamePlayerInventory inventory = WithItem("Personal_Bind_Recall_Stone", StoneWait, eInventorySlot.FirstBackpack);
            inventory.GetItem(eInventorySlot.FirstBackpack).CanUseAgainIn = secondsLeft;
            Assert.That(inventory.SaveIntoDatabase(OwnerId), Is.True);
            _database.ExecuteNonQuery($"UPDATE `Inventory` SET `SlotPosition` = {(int) eInventorySlot.AccountVault_First}");

            GameVault vault = (GameVault) RuntimeHelpers.GetUninitializedObject(typeof(Vault));
            DbInventoryItem stone = new VaultItemCache(default).GetItems(vault).Values.Single();
            Assert.That(stone.CanUseAgainIn, Is.EqualTo(secondsLeft).Within(5));
        }

        private sealed class Vault : GameVault
        {
            public override int FirstDbSlot => (int) eInventorySlot.AccountVault_First;
            public override int LastDbSlot => (int) eInventorySlot.AccountVault_Last;
            public override string GetOwner() => OwnerId;
        }

        private GamePlayerInventory WithItem(string templateId, int canUseEvery, eInventorySlot slot)
        {
            DbItemTemplate template = new() { Id_nb = templateId, Name = templateId, CanUseEvery = canUseEvery, AllowAdd = true };
            Assert.That(_database.AddObject(template), Is.True);
            GameInventoryItem item = GameInventoryItem.Create(template);
            item.OwnerID = OwnerId;
            item.SlotPosition = (int) slot;
            Assert.That(_database.AddObject(item), Is.True);
            return Load();
        }

        private GamePlayerInventory Relog(GamePlayerInventory inventory)
        {
            Assert.That(inventory.SaveIntoDatabase(OwnerId), Is.True);
            return Load();
        }

        private GamePlayerInventory Load()
        {
            GamePlayer player = (GamePlayer) RuntimeHelpers.GetUninitializedObject(typeof(LivingPlayer));
            player.InternalID = OwnerId;
            GamePlayerInventory inventory = new PlayerInventory(player);
            Assert.That(inventory.LoadInventory(OwnerId, _database.SelectAllObjects<DbInventoryItem>().ToList()), Is.True);
            Assert.That(inventory.AllItems, Has.Count.EqualTo(1));
            return inventory;
        }
    }
}
