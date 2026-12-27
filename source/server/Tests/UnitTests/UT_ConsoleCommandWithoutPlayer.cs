using System;
using DOL.GameServerConsole;
using DOL.GS;
using DOL.GS.Commands;
using NUnit.Framework;

namespace DOL.UnitTests;

/// <summary>
/// DR-042 (2026-11-08): a command typed at the server console has no saved character, and handlers that read it
/// (e.g. /stats) threw a NullReferenceException that ScriptMgr logged as a HandleCommand error.
/// </summary>
[TestFixture]
public sealed class UT_ConsoleCommandWithoutPlayer : DutyLeaseFixture
{
    private sealed class ReadsThePlayer : ICommandHandler
    {
        public void OnCommand(GameClient client, string[] args) => _ = client.Player.DBCharacter.Name;
    }

    private sealed class Works : ICommandHandler
    {
        public bool Ran;
        public void OnCommand(GameClient client, string[] args) => Ran = true;
    }

    private sealed class Breaks : ICommandHandler
    {
        public void OnCommand(GameClient client, string[] args) => throw new InvalidOperationException("broken");
    }

    private PetTestLanguageScope _language;

    [SetUp]
    public void SetServerLanguage() => _language = new PetTestLanguageScope();

    [TearDown]
    public void RestoreServerLanguage() => _language.Dispose();

    private static GameClient Console() => ConsoleCommandClient.Create(new ConsolePacketLib());

    [Test]
    public void ACommandThatNeedsAPlayerAnswersInsteadOfThrowing()
    {
        GameClient console = Console();

        bool ran = ScriptMgr.RunCommandHandler(new ReadsThePlayer(), console, ["&stats"], out string refusal);

        Assert.That(ran, Is.False);
        Assert.That(refusal, Does.StartWith("stats failed, probably because it needs a character"));
    }

    [Test]
    public void ACommandThatNeedsNoPlayerStillRuns()
    {
        Works handler = new();

        Assert.That(ScriptMgr.RunCommandHandler(handler, Console(), ["&serverproperties"], out string refusal), Is.True);
        Assert.That(handler.Ran, Is.True);
        Assert.That(refusal, Is.Null);
    }

    [Test]
    public void OtherFailuresAreNotHidden()
    {
        Assert.That(() => ScriptMgr.RunCommandHandler(new Breaks(), Console(), ["&x"], out _), Throws.InvalidOperationException);
    }
}
