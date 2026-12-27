using DOL.GameServerConsole;
using DOL.GS;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>Living Server 7adb58b15: the server console runs commands as an admin account with a stand-in character.</summary>
    [TestFixture]
    public class UT_ConsoleCommandClient : DutyLeaseFixture
    {
        private PetTestLanguageScope _language;

        [SetUp]
        public void SetServerLanguage() => _language = new PetTestLanguageScope();

        [TearDown]
        public void RestoreServerLanguage() => _language.Dispose();

        [Test]
        public void TheConsoleRunsCommandsAsAnAdminWithAStandInCharacter()
        {
            GameClient console = ConsoleCommandClient.Create(new ConsolePacketLib());
            Assert.That(console.Account, Is.Not.Null);
            Assert.That(console.Account.PrivLevel, Is.EqualTo((uint)ePrivLevel.Admin));
            Assert.That(console.Account.Name, Is.EqualTo(ConsoleCommandClient.AccountName));
            Assert.That(console.Player.Name, Is.EqualTo(ConsoleCommandClient.PlayerName));
        }
    }
}
