using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using DOL.Database;
using DOL.Events;
using DOL.GameServerConsole;
using DOL.GS;
using DOL.GS.Commands;
using DOL.GS.PacketHandler;
using DOL.UnitTests.QuestHarness;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>
    /// Commands typed at the server console run with a stand-in character: a command that needs only some character works,
    /// one that needs a place in the world or a saved character is refused, and the stand-in is seen nowhere.
    /// </summary>
    [TestFixture, NonParallelizable]
    public class UT_ServerConsole
    {
        private const BindingFlags HiddenStatic = BindingFlags.Static | BindingFlags.NonPublic;
        private QuestHarness.QuestHarness _harness;
        private TextWriter _realOutput;
        private StringWriter _output;
        private GameClient _console;

        [SetUp]
        public void OpenTheConsole()
        {
            _harness = new QuestHarness.QuestHarness(new QuestWorld());
            typeof(GameServer).GetField("m_gmLog", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(GameServer.Instance, Logging.LoggerManager.Create("gm"));
            _realOutput = Console.Out;
            _output = new StringWriter();
            Console.SetOut(_output);
            _console = ConsoleCommandClient.Create(new ConsolePacketLib());
        }

        [TearDown]
        public void CloseTheConsole()
        {
            Console.SetOut(_realOutput);
            _harness.Dispose();
        }

        private string Type(ICommandHandler handler, params string[] args)
        {
            if (!ScriptMgr.RunCommandHandler(handler, _console, args, out string refusal))
                _console.Out.SendMessage(refusal, eChatType.CT_System, eChatLoc.CL_SystemWindow);
            return _output.ToString();
        }

        private sealed class Handler(Action<GameClient> run) : ICommandHandler
        {
            public void OnCommand(GameClient client, string[] args) => run(client);
        }

        // What works

        [Test]
        public void WhoListsThePlayersOnlineAndNotTheConsole()
        {
            GamePlayer player = _harness.NewPlayer(1, 50, name: "Aldric");
            using OnlinePlayers _ = OnlinePlayers.Only(player);

            string shown = Type(new WhoCommandHandler(), "&who");
            Assert.That(shown, Does.Contain("1 player currently online."));

            shown = Type(new WhoCommandHandler(), "&who", "all");
            Assert.That(shown, Does.Contain("Aldric the Level 50"));
            Assert.That(shown, Does.Not.Contain(ConsoleCommandClient.PlayerName));
            Assert.That(shown, Does.Not.Contain("needs a character"));
        }

        [Test]
        public void ShutdownStopTellsThePlayersAndReopensAClosedServer()
        {
            GamePlayer player = _harness.NewPlayer(1, 50, name: "Aldric");
            player.Client.Account.PrivLevel = (uint)ePrivLevel.GM; // staff also read who stopped it
            RecordingPackets packets = _harness.Packets;
            using OnlinePlayers _ = OnlinePlayers.Only(player);
            Shutdown("m_counter").SetValue(null, 60L);
            Shutdown("m_shuttingDown").SetValue(null, true);
            Shutdown("m_timer").SetValue(null, new Timer(_ => { }));
            Status.SetValue(GameServer.Instance, EGameServerStatus.GSS_Closed);

            try
            {
                string shown = Type(new ShutdownCommandHandler(), "&shutdown", "stop");

                Assert.That(shown, Does.Not.Contain("needs a character"));
                Assert.That(Shutdown("m_counter").GetValue(null), Is.EqualTo(0L));
                Assert.That(packets.Messages, Has.Count.EqualTo(2), "who stopped it, and that the restart is off");
                Assert.That(GameServer.Instance.ServerStatus, Is.EqualTo(EGameServerStatus.GSS_Open));
            }
            finally
            {
                Shutdown("m_counter").SetValue(null, 0L);
                Shutdown("m_shuttingDown").SetValue(null, false);
            }
        }

        private static FieldInfo Shutdown(string name) => typeof(ShutdownCommandHandler).GetField(name, HiddenStatic);
        private static readonly FieldInfo Status = typeof(GameServer).GetField("m_status", BindingFlags.Instance | BindingFlags.NonPublic);

        [Test]
        public void RepliesSyntaxAndDialogTextArePrinted()
        {
            var asked = new List<byte>();
            string shown = Type(new Handler(client =>
            {
                client.Out.SendMessage("a reply", eChatType.CT_System, eChatLoc.CL_SystemWindow);
                client.Out.SendCustomTextWindow("a window", ["its line"]);
                client.Out.SendCustomDialog("a notice", null);
                client.Out.SendCustomDialog("a question?", (_, answer) => asked.Add(answer));
                client.Out.SendDialogBox(eDialogCode.SimpleWarning, 0, 0, 0, 0, eDialogType.Ok, true, "a warning");
                new WhoCommandHandler().DisplayMessage(client, "a command's own reply");
            }), "&x");

            Assert.That(shown.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries), Is.EqualTo(new[]
                { "a reply", "a window", "its line", "a notice", "a question?", "a warning", "a command's own reply" }));
            Assert.That(asked, Is.EqualTo(new byte[] { 1 }), "a question is answered yes, as before");
        }

        // What is refused

        [Test]
        public void ACommandThatNeedsAPlaceOrASavedCharacterIsRefusedInOneLine()
        {
            Action<GameClient>[] needs =
            [
                client => client.Player.MoveTo(1, 1, 1, 1, 0),
                client => client.Player.AddToWorld(),
                client => client.Player.SaveIntoDatabase(),
                client => client.Player.Quit(true),
            ];

            foreach (Action<GameClient> need in needs)
            {
                _output.GetStringBuilder().Clear();
                Assert.That(Type(new Handler(need), "&thing"), Is.EqualTo("thing needs a character in the game; the server console has none." + Environment.NewLine));
            }
        }

        /// <summary>It can also be a real fault, so the line doesn't claim to know and points to the log.</summary>
        [Test]
        public void ACommandThatFindsSomethingMissingFailsInOneLine()
        {
            Action<GameClient>[] failures =
            [
                client => _ = client.Player.CurrentRegion.ID,
                client => _ = client.Player.DBCharacter.Name,
                _ => throw new NullReferenceException(),
            ];

            foreach (Action<GameClient> failure in failures)
            {
                _output.GetStringBuilder().Clear();
                Assert.That(Type(new Handler(failure), "&thing"), Is.EqualTo(
                    "thing failed, probably because it needs a character in the game (details in the server log)." + Environment.NewLine));
            }
        }

        [Test]
        public void NoListenerHearsOfACommandTypedAtTheConsole()
        {
            var commands = (Dictionary<string, ScriptMgr.GameCommand>)typeof(ScriptMgr).GetField("m_gameCommands", HiddenStatic).GetValue(null);
            var before = new Dictionary<string, ScriptMgr.GameCommand>(commands);
            GamePlayer player = _harness.NewPlayer(1, 50, name: "Aldric");
            int heard = 0;
            DOLEventHandler listener = (_, _, _) => heard++;
            GameEventMgr.AddHandler(GamePlayerEvent.ExecuteCommand, listener);

            try
            {
                commands.Clear();
                commands["&who"] = new() { m_cmd = "&who", m_lvl = (uint)ePrivLevel.Player, Usage = [], m_cmdHandler = new Handler(_ => { }) };
                Assert.That(ScriptMgr.HandleCommand(_console, "&who"), Is.True);
                Assert.That(heard, Is.Zero);
                Assert.That(ScriptMgr.HandleCommand(player.Client, "&who"), Is.True);
                Assert.That(heard, Is.EqualTo(1), "a player's command is heard");
            }
            finally
            {
                GameEventMgr.RemoveHandler(GamePlayerEvent.ExecuteCommand, listener);
                commands.Clear();
                foreach (var (name, command) in before) commands[name] = command;
            }
        }

        [Test]
        public void ARealPlayersFailureIsNotTurnedIntoARefusal()
        {
            GamePlayer player = _harness.NewPlayer(1, 50);
            Assert.That(() => ScriptMgr.RunCommandHandler(new Handler(_ => throw new NullReferenceException()), player.Client, ["&x"], out string _),
                Throws.TypeOf<NullReferenceException>());
        }

        [Test]
        public void ATypedCommandIsRunRefusedOrReportedAsFailed()
        {
            var commands = (Dictionary<string, ScriptMgr.GameCommand>)typeof(ScriptMgr).GetField("m_gameCommands", HiddenStatic).GetValue(null);
            var before = new Dictionary<string, ScriptMgr.GameCommand>(commands);
            var ran = new List<string>();
            void Add(string name, ePrivLevel level, Action<GameClient> run = null) => commands[name] = new ScriptMgr.GameCommand
            {
                m_cmd = name, m_lvl = (uint)level, Usage = [],
                m_cmdHandler = new Handler(client => { ran.Add(name); run?.Invoke(client); }),
            };

            try
            {
                commands.Clear();
                Add("&who", ePrivLevel.Player);
                Add("&bind", ePrivLevel.Player);
                Add("&settime", ePrivLevel.GM);
                Add("&mob", ePrivLevel.GM);
                Add("&breaks", ePrivLevel.GM, _ => throw new InvalidOperationException("no such thing"));

                foreach (string line in new[] { "&who", "&bind", "&settime 1 2", "&mob create", "&breaks" })
                    Assert.That(ScriptMgr.HandleCommand(_console, line), Is.True, line);

                Assert.That(ran, Is.EqualTo(new[] { "&who", "&settime", "&breaks" }));
                string[] shown = _output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
                Assert.That(shown[0], Does.StartWith("bind needs a character"));
                Assert.That(shown[1], Does.StartWith("mob needs a character"));
                Assert.That(shown[2], Is.EqualTo("breaks failed: no such thing (details in the server log)"));
                Assert.That(shown, Has.Length.EqualTo(3));
            }
            finally
            {
                commands.Clear();
                foreach (var (name, command) in before) commands[name] = command;
            }
        }

        [TestCase(ePrivLevel.Player, "&who", false)]
        [TestCase(ePrivLevel.Player, "&serverinfo", false)]
        [TestCase(ePrivLevel.Player, "&invite Aldric", true)]
        [TestCase(ePrivLevel.Player, "&send Aldric hello", true)]
        [TestCase(ePrivLevel.Player, "&quit", true)]
        [TestCase(ePrivLevel.Admin, "&shutdown stop", false)]
        [TestCase(ePrivLevel.Admin, "&serverproperties refresh", false)]
        [TestCase(ePrivLevel.GM, "&item create", true)]
        [TestCase(ePrivLevel.GM, "&item", true)]
        [TestCase(ePrivLevel.GM, "&item save my_sword", true)]
        [TestCase(ePrivLevel.GM, "&item load my_sword", false)]
        [TestCase(ePrivLevel.GM, "&item findname sword", false)]
        [TestCase(ePrivLevel.GM, "&jump Aldric to me", true)]
        [TestCase(ePrivLevel.GM, "&jump Aldric to ME", true)]
        [TestCase(ePrivLevel.GM, "&jump to Aldric", true)]
        [TestCase(ePrivLevel.GM, "&jump to region 1", true)]
        [TestCase(ePrivLevel.GM, "&jump to 1 2 3", true)]
        [TestCase(ePrivLevel.GM, "&jump rel 1 2 3", true)]
        [TestCase(ePrivLevel.GM, "&jump to 1 2 3 4", true)]
        [TestCase(ePrivLevel.GM, "&jump Aldric to jail", false)]
        [TestCase(ePrivLevel.GM, "&jump Aldric to Berra", false)]
        [TestCase(ePrivLevel.GM, "&jump Aldric to 1 2 3", false)]
        [TestCase(ePrivLevel.GM, "&jump Aldric to 1 2 3 27", false)]
        [TestCase(ePrivLevel.GM, "&zonebonus", false)]
        [TestCase(ePrivLevel.GM, "&player save all", false)]
        [TestCase(ePrivLevel.GM, "&player level 50", true)]
        [TestCase(ePrivLevel.Admin, "&Reload specs", false)]
        [TestCase(ePrivLevel.Admin, "&Reload mob", true)]
        [TestCase(ePrivLevel.Admin, "&plvl 2 Aldric", false)]
        [TestCase(ePrivLevel.Admin, "&plvl 1", true)]
        public void OnlyCommandsThatNeedACharacterAreRefused(ePrivLevel level, string line, bool refused)
        {
            Assert.That(ConsoleCommandRules.NeedsCharacter((uint)level, line.Split(' ')), Is.EqualTo(refused));
        }

        /// <summary>A name that is spelled wrong or was renamed would silently let the command through.</summary>
        [Test]
        public void EveryNameInTheRulesIsACommandOfThatLevel()
        {
            var levels = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
            foreach (CmdAttribute command in typeof(GameServer).Assembly.GetTypes()
                .SelectMany(type => type.GetCustomAttributes<CmdAttribute>(false)))
                levels[command.Cmd] = command.Level;

            Assert.That(ConsoleCommandRules.PlayerCommandsThatWork, Is.Not.Empty);
            Assert.That(ConsoleCommandRules.StaffCommandsThatNeedACharacter, Is.Not.Empty);
            Assert.That(ConsoleCommandRules.PlayerCommandsThatWork.Where(name => !levels.TryGetValue(name, out uint level) || level > 1), Is.Empty);
            Assert.That(ConsoleCommandRules.StaffCommandsThatNeedACharacter.Where(name => !levels.TryGetValue(name, out uint level) || level <= 1), Is.Empty);
        }

        // The stand-in is seen nowhere

        [Test]
        public void TheStandInIsInNoListNoCountAndNoSave()
        {
            GamePlayer player = _harness.NewPlayer(1, 50, name: "Aldric");
            using OnlinePlayers _ = OnlinePlayers.Only(player);
            int clients = ClientService.Instance.ClientCount;
            GameClient console = ConsoleCommandClient.Create(new ConsolePacketLib());

            Assert.That(ConsoleCommandClient.IsConsole(console), Is.True);
            Assert.That(ConsoleCommandClient.IsConsole(player.Client), Is.False);
            Assert.That(ConsoleCommandClient.IsConsole(null), Is.False);
            Assert.That(console.IsPlaying, Is.True, "or its replies are dropped (AbstractCommandHandler.DisplayMessage)");

            Assert.That(ClientService.Instance.GetPlayers(), Is.EqualTo(new[] { player }));
            Assert.That(ClientService.Instance.GetGmPlayers(), Is.Empty);
            Assert.That(ClientService.Instance.ClientCount, Is.EqualTo(clients));
            Assert.That(console.Player.ObjectState, Is.EqualTo(GameObject.eObjectState.Inactive), "GameClient.SavePlayer saves only active players");
            Assert.That(console.Player.CurrentRegion, Is.Null, "bots and monsters find players through their region");
            Assert.That(console.Player.Group, Is.Null);
            Assert.That(console.Player.Guild, Is.Null);
            Assert.That(console.Player.DBCharacter, Is.Null);
            Assert.That(() => console.SavePlayer(), Throws.Nothing);
        }

        [Test]
        public void TheConsoleCannotBeAPlayTestGuest()
        {
            string shown = Type(new EpicPlaytestCommandHandler(), "&epictest", "sweep", "start", "nosuchraid", "guest");
            Assert.That(shown, Does.Contain("A guest is the GM who starts the sweep in game"));

            GamePlayer gm = _harness.NewPlayer(1, 50);
            new EpicPlaytestCommandHandler().OnCommand(gm.Client, ["&epictest", "sweep", "start", "nosuchraid", "guest"]);
            Assert.That(_harness.Packets.Messages, Has.Some.Contains("No raid nosuchraid"), "a GM in the game is taken as the guest");
        }
    }
}
