using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace Atlas.Lab
{
    /// <summary>
    /// 2.17: retiring a decommissioned project's GitHub repo safely.
    ///   BackupHasEverything: the Lab's history file (the .bundle in the project's _Catalyzer folder) opens, and every
    ///   branch and tag GitHub has is in it. Only then may the repo be deleted.
    ///   GitHubKeys: the one token that may delete repos (delete_repo), kept in Windows' Credential Manager, never in a file.
    /// </summary>
    public static class GitHubCleanup
    {
        /// <summary>Does the backup hold every commit GitHub has? (false, why) when it doesn't, or can't be checked.</summary>
        public static async Task<(bool ok, string say)> BackupHasEverything(string bundle, string remoteUrl)
        {
            if (string.IsNullOrEmpty(bundle) || !File.Exists(bundle)) return (false, "NO HISTORY FILE IN THE LAB TO CHECK AGAINST");
            var tmp = Path.Combine(Path.GetTempPath(), "cz-verify-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                var init = await GitHub.Git(null, "init -q --bare \"" + tmp + "\"");
                if (init.code != 0) return (false, "COULDN'T CHECK: " + GitHub.First(init.output));
                var f = await GitHub.Git(tmp, "fetch -q \"" + bundle + "\" \"+refs/*:refs/backup/*\"", 600000);
                if (f.code != 0) return (false, "THE LAB'S HISTORY FILE DIDN'T OPEN: " + GitHub.First(f.output));
                var ls = await GitHub.Git(null, "ls-remote \"" + remoteUrl + "\"", 120000);
                if (ls.code != 0) return (false, "COULDN'T READ GITHUB: " + GitHub.First(ls.output));
                var heads = ls.output.Split('\n').Select(l => l.Trim().Split('\t')).Where(x => x.Length == 2 && x[0].Length >= 40)
                    .Where(x => (x[1].StartsWith("refs/heads/") || x[1].StartsWith("refs/tags/")) && !x[1].EndsWith("^{}"))
                    .ToList();
                var missing = new List<string>();
                foreach (var h in heads)
                    if ((await GitHub.Git(tmp, "cat-file -e " + h[0] + "^{commit}")).code != 0 && (await GitHub.Git(tmp, "cat-file -e " + h[0])).code != 0) missing.Add(h[1].Replace("refs/heads/", "").Replace("refs/tags/", "tag "));
                if (missing.Count > 0) return (false, "GITHUB HAS WORK THE LAB'S BACKUP DOESN'T: " + string.Join(", ", missing.Take(5)).ToUpperInvariant() + (missing.Count > 5 ? " …" : "") + "  //  SYNC IT FIRST");
                return (true, "THE LAB'S BACKUP HOLDS ALL " + heads.Count + " BRANCH(ES) AND TAG(S) GITHUB HAS");
            }
            finally { try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { } }
        }

        /// <summary>"owner/name" from a GitHub remote URL, or null.</summary>
        public static string FullName(string remoteUrl) => GitHub.Key(remoteUrl);
    }

    /// <summary>The delete_repo token, in Windows' Credential Manager (generic credential "Atlas/GitHub delete").</summary>
    public static class GitHubKeys
    {
        private const string Target = "Atlas/GitHub delete";
        public const string NewTokenUrl = "https://github.com/settings/tokens/new?scopes=delete_repo,repo&description=Atlas%20cleanup";

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct CREDENTIAL
        {
            public int Flags, Type;
            public string TargetName, Comment;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
            public int CredentialBlobSize;
            public IntPtr CredentialBlob;
            public int Persist, AttributeCount;
            public IntPtr Attributes;
            public string TargetAlias, UserName;
        }
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CredWrite(ref CREDENTIAL c, int flags);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CredRead(string target, int type, int flags, out IntPtr c);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CredDelete(string target, int type, int flags);
        [DllImport("advapi32.dll")] private static extern void CredFree(IntPtr c);
        private const int GENERIC = 1, LOCAL_MACHINE = 2;

        public static bool Has => Read() != null;

        public static string Read()
        {
            try
            {
                if (!CredRead(Target, GENERIC, 0, out var p) && !CredRead("Catalyzer/GitHub delete", GENERIC, 0, out p)) return null;   // 2.20: saved before the rename
                try
                {
                    var c = Marshal.PtrToStructure<CREDENTIAL>(p);
                    if (c.CredentialBlobSize <= 0) return null;
                    var s = Marshal.PtrToStringUni(c.CredentialBlob, c.CredentialBlobSize / 2);
                    return string.IsNullOrWhiteSpace(s) ? null : s;
                }
                finally { CredFree(p); }
            }
            catch { return null; }
        }

        public static bool Save(string token)
        {
            token = (token ?? "").Trim();
            if (token == "") return false;
            var bytes = Encoding.Unicode.GetBytes(token);
            var blob = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, blob, bytes.Length);
                var c = new CREDENTIAL { Type = GENERIC, TargetName = Target, CredentialBlobSize = bytes.Length, CredentialBlob = blob, Persist = LOCAL_MACHINE, UserName = "github" };
                return CredWrite(ref c, 0);
            }
            finally { Marshal.FreeHGlobal(blob); }
        }

        public static void Forget() { try { CredDelete(Target, GENERIC, 0); } catch { } }
    }
}
