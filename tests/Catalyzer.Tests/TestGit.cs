using System.Diagnostics;

namespace Catalyzer.Tests
{
    /// <summary>Plain git for the tests (stdout, trimmed).</summary>
    public static class TestGit
    {
        public static string Run(string dir, string args)
        {
            var psi = new ProcessStartInfo("git", "-C \"" + dir + "\" " + args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };   // marked folders (▤) in paths
            using var p = Process.Start(psi); var o = p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd(); p.WaitForExit();
            return o.Trim();
        }
    }
}
