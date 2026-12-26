using DOL.Logging;
using NUnit.Framework;

/// <summary>A class keeps the logger it was loaded with, and one made before this call throws on every error it writes, in every later test. No namespace: it runs once, before every test.</summary>
[SetUpFixture]
public sealed class LoggingSetUp
{
    [OneTimeSetUp]
    public void Init() => LoggerManager.InitializeWithExplicitLibrary(null, LogLibrary.None);
}
