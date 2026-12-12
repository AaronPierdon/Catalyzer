using System.Runtime.CompilerServices;

namespace Atlas.Tests
{
    /// <summary>The tests write test-log.txt, never the app's log.txt (their temp Lab folders used to show up in it).</summary>
    internal static class TestLog
    {
        [ModuleInitializer]
        internal static void Init() => Log.UseFile("test-log.txt");
    }
}
