using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Catalyzer.Lab
{
    /// <summary>
    /// The vault (Aaron, 2026-11-29, "folders first"): every project with history gets ONE file in the Lab's OneDrive
    /// folder, a git bundle holding its whole history (all branches and tags), so OneDrive syncs one finished file and
    /// never git's thousands of live ones. Plus a dated copy per month, and the project's docs as loose .md copies so
    /// they can be read and searched from OneDrive without git.
    ///
    ///   &lt;Lab&gt;/_Vault/&lt;Name&gt;/&lt;Name&gt;.bundle           the latest (replaced atomically, only after it verified)
    ///   &lt;Lab&gt;/_Vault/&lt;Name&gt;/monthly/&lt;Name&gt;-2026-11.bundle   kept: the last N months
    ///   &lt;Lab&gt;/_Vault/&lt;Name&gt;/docs/...                       README, CLAUDE.md, docs/*.md (copies: edit the real ones)
    ///   &lt;Lab&gt;/_Vault/&lt;Name&gt;/vault.txt                     what this is, and how to restore it
    ///
    /// Restore anywhere, no GitHub needed:  git clone "&lt;Name&gt;.bundle" &lt;folder&gt;   (or Vault.Restore).
    /// Nothing here ever touches the project itself: it only reads it.
    /// </summary>
    public static class Vault
    {
        public const string Folder = "_Vault";
        public static int KeepMonthly = 12;
        private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);

        public sealed class Result { public bool Ok, Written, Skipped; public string Say = "", Bundle; }

        public static string Root(LabRoot lab) => lab?.Local() is string l ? Path.Combine(l, Folder) : null;

        /// <summary>A name safe as a folder and file name ("MAWP_Android", "Music-2026").</summary>
        public static string SafeName(string name)
        {
            var n = new string((name ?? "").Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c).ToArray()).Trim().TrimEnd('.');
            return n.Length == 0 ? "project" : n;
        }

        /// <summary>Bundle one repository (a normal repo folder, or a group's work tree with its .git pointer) into the vault.
        /// Skipped when its branches and tags haven't moved since the last bundle. Docs are copied each time they changed.</summary>
        public static async Task<Result> Backup(string repoFolder, string name, string vaultRoot, bool docs = true, CancellationToken ct = default)
        {
            var r = new Result();
            if (vaultRoot == null) { r.Say = "NO LAB FOLDER (SETTINGS → THE LAB)"; return r; }
            name = SafeName(name);
            await Gate.WaitAsync(ct);
            try
            {
                var dir = Path.Combine(vaultRoot, name);
                Directory.CreateDirectory(dir);
                var final = Path.Combine(dir, name + ".bundle");
                r.Bundle = final;

                // what the refs are now; nothing to do if they match the last bundle
                var (rc, refs) = await GitHub.Git(repoFolder, "for-each-ref --format=\"%(objectname) %(refname)\" refs/heads refs/tags", 60000);
                if (rc != 0) { r.Say = "NOT A GIT REPO: " + GitHub.First(refs); return r; }
                if (string.IsNullOrWhiteSpace(refs)) { r.Ok = true; r.Skipped = true; r.Say = "NO COMMITS YET"; return r; }
                var stamp = Hash(refs.Replace("\r", "").Trim());
                var stampFile = Path.Combine(dir, ".refs");
                bool same = File.Exists(final) && File.Exists(stampFile) && File.ReadAllText(stampFile).Trim() == stamp;

                if (!same)
                {
                    // build beside it, verify, then swap in (an old good bundle is never replaced by a bad one)
                    var tmp = Path.Combine(Path.GetTempPath(), "lab-vault-" + Guid.NewGuid().ToString("N") + ".bundle");
                    try
                    {
                        var (bc, bo) = await GitHub.Git(repoFolder, "bundle create -q \"" + tmp + "\" --branches --tags", 900000);
                        if (bc != 0 || !File.Exists(tmp)) { r.Say = "BUNDLE FAILED: " + GitHub.First(bo); return r; }
                        var (vc, vo) = await GitHub.Git(repoFolder, "bundle verify -q \"" + tmp + "\"", 300000);
                        if (vc != 0) { r.Say = "BUNDLE DIDN'T VERIFY: " + GitHub.First(vo); return r; }
                        await CopyWithRetry(tmp, final + ".part", ct);
                        File.Move(final + ".part", final, overwrite: true);
                        LabManifest.WriteAtomic(stampFile, stamp + "\n");
                        r.Written = true;
                    }
                    finally { try { File.Delete(tmp); } catch { } try { File.Delete(final + ".part"); } catch { } }
                }
                else r.Skipped = true;

                // a dated copy each month, the oldest dropped past KeepMonthly
                var monthly = Path.Combine(dir, "monthly");
                Directory.CreateDirectory(monthly);
                var thisMonth = Path.Combine(monthly, name + "-" + DateTime.Now.ToString("yyyy-MM") + ".bundle");
                if (!File.Exists(thisMonth) && File.Exists(final)) await CopyWithRetry(final, thisMonth, ct);
                foreach (var old in Directory.GetFiles(monthly, name + "-*.bundle").OrderByDescending(f => f, StringComparer.Ordinal).Skip(Math.Max(1, KeepMonthly)))
                    try { File.Delete(old); } catch { }

                if (docs) CopyDocs(repoFolder, Path.Combine(dir, "docs"));
                WriteAbout(dir, name);
                r.Ok = true;
                r.Say = r.Written ? "BACKED UP (" + Size(new FileInfo(final).Length) + ")" : "UP TO DATE";
            }
            catch (Exception ex) { r.Say = "BACKUP FAILED: " + ex.Message; }
            finally { Gate.Release(); }
            return r;
        }

        /// <summary>OneDrive can hold a file for a moment mid-sync: copy, retrying a few times.</summary>
        private static async Task CopyWithRetry(string from, string to, CancellationToken ct)
        {
            for (int i = 0; ; i++)
            {
                try { File.Copy(from, to, true); return; }
                catch (IOException) when (i < 4) { await Task.Delay(2000 * (i + 1), ct); }
            }
        }

        /// <summary>The project's docs as loose copies: README.md, CLAUDE.md and every .md under docs/ (and a group's
        /// members' notes). Only files that changed are written; copies of docs that are gone are left (never deleted).</summary>
        public static int CopyDocs(string repoFolder, string to)
        {
            int n = 0;
            var files = new List<string>();
            foreach (var f in new[] { "README.md", "CLAUDE.md" }) if (File.Exists(Path.Combine(repoFolder, f))) files.Add(f);
            var docs = Path.Combine(repoFolder, "docs");
            if (Directory.Exists(docs)) files.AddRange(Directory.GetFiles(docs, "*.md", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(repoFolder, f)));
            foreach (var rel in files)
            {
                var src = Path.Combine(repoFolder, rel);
                var dst = Path.Combine(to, rel);
                try
                {
                    var text = File.ReadAllBytes(src);
                    if (File.Exists(dst) && File.ReadAllBytes(dst).AsSpan().SequenceEqual(text)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.WriteAllBytes(dst, text);
                    n++;
                }
                catch (Exception ex) { Log.Write("vault docs " + rel + ": " + ex.Message); }
            }
            return n;
        }

        private static void WriteAbout(string dir, string name)
        {
            var f = Path.Combine(dir, "vault.txt");
            if (File.Exists(f)) return;
            File.WriteAllText(f,
                name + " in The Lab's vault\r\n\r\n" +
                name + ".bundle  the whole history (every branch and tag), refreshed after each change.\r\n" +
                "monthly\\       a copy from each month, the last " + KeepMonthly + " kept.\r\n" +
                "docs\\          copies of its README, CLAUDE.md and docs, to read anywhere. Edit the real ones in the project.\r\n\r\n" +
                "To get the project back (no GitHub needed):\r\n    git clone \"" + name + ".bundle\" " + name + "\r\n", new UTF8Encoding(false));
        }

        /// <summary>Bring a project back from a bundle into a new folder (which must not exist yet). The bundle is checked first.</summary>
        public static async Task<(bool ok, string say)> Restore(string bundle, string intoFolder)
        {
            if (!File.Exists(bundle)) return (false, "NO SUCH BUNDLE");
            if (Directory.Exists(intoFolder) && Directory.EnumerateFileSystemEntries(intoFolder).Any()) return (false, "THE FOLDER IS ALREADY THERE AND NOT EMPTY");
            var (lc, lo) = await GitHub.Git(null, "bundle list-heads \"" + bundle + "\"", 120000);   // verify needs a repo; clone checks every object
            if (lc != 0 || string.IsNullOrWhiteSpace(lo)) return (false, "THE BUNDLE IS DAMAGED OR EMPTY: " + GitHub.First(lo));
            var (cc, co) = await GitHub.Git(null, "clone -q \"" + bundle + "\" \"" + intoFolder + "\"", 900000);
            return cc == 0 ? (true, "RESTORED INTO " + intoFolder.ToUpperInvariant()) : (false, "RESTORE FAILED: " + GitHub.First(co));
        }

        private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).Substring(0, 32);
        public static string Size(long b) => b >= 1 << 30 ? (b / (double)(1 << 30)).ToString("0.0") + " GB" : b >= 1 << 20 ? (b / (double)(1 << 20)).ToString("0.0") + " MB" : Math.Max(1, b >> 10) + " KB";
    }
}
