using System;
using DOL.Database;
using DOL.Events;
using DOL.GS.PacketHandler;

namespace DOL.GS
{
    /// <summary>
    /// The client a command typed at the server console runs as: an admin account named "Console" with a stand-in
    /// character (<see cref="ConsolePlayer"/>). It is never handed to ClientService, so it is in no player list or count.
    /// </summary>
    public static class ConsoleCommandClient
    {
        public const string AccountName = "Console";
        // Players read this name, e.g. "The server console stopped the server shutdown!". The spaces keep it unlike any character's.
        public const string PlayerName = "The server console";

        public static GameClient Create(IPacketLib output)
        {
            GameClient client = new(null)
            {
                Account = new DbAccount
                {
                    Name = AccountName,
                    Language = ServerProperties.Properties.SERV_LANGUAGE,
                    PrivLevel = (uint)ePrivLevel.Admin,
                    CustomParams = [],
                },
                // Replies are dropped for a client that is not playing (AbstractCommandHandler.DisplayMessage). Set before the
                // character: the state change loads a playing character's friends list.
                ClientState = GameClient.eClientState.Playing,
                Out = output,
            };
            client.Player = new ConsolePlayer(client) { Name = PlayerName, Realm = eRealm.None };
            return client;
        }

        public static bool IsConsole(GameClient client) => client?.Player is ConsolePlayer;
    }

    /// <summary>
    /// The stand-in character of the server console: no saved character and no place in the world. What would give it
    /// either throws, and the command answers with a refusal (ScriptMgr.RunCommandHandler).
    /// </summary>
    public sealed class ConsolePlayer(GameClient client) : GamePlayer(client, null)
    {
        public override bool AddToWorld() => throw new ConsoleNeedsCharacterException();
        public override bool MoveTo(ushort regionID, int x, int y, int z, ushort heading) => throw new ConsoleNeedsCharacterException();
        public override void SaveIntoDatabase() => throw new ConsoleNeedsCharacterException();
        public override bool Quit(bool forced) => throw new ConsoleNeedsCharacterException();

        // No game event is about the console: quests, bots and the rest never hear of it.
        public override void Notify(DOLEvent e, object sender, EventArgs args) { }
    }

    public sealed class ConsoleNeedsCharacterException() : Exception("The server console has no character in the game.");
}
