using DOL.GS;
using NUnit.Framework;

/// <summary>The server fills the store at startup; tests register actors, effects and timers without one. No namespace: it runs once, before every test.</summary>
[SetUpFixture]
public sealed class ServiceObjectStoreSetUp
{
    [OneTimeSetUp]
    public void Init() => ServiceObjectStore.Init();
}
