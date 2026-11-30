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

        public sealed class Result { public bool Ok, Written, Skipped, Behind; public string Say = "", Bundle; }

        public static string Root(LabRoot lab) => lab?.Local() is string l ? Path.Combine(l, Folder) : null;

        /// <summary>A name safe as a folder and file name ("MAWP_Android", "Music-2026").</summary>
        public static string SafeName(string name)
        {
            var n = new string((name ?? "").Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c).ToArray()).Trim().TrimEnd('.');
            return n.Length == 0 ? "project" : n;
        }

        /// <summary>Bundle one repository (a normal repo folder, or a group's work tree with its .git pointer) into the vault.
        /// Skipped when its branches and tags haven't moved since the last bundle. Docs are copied each time they changed.</summary>
        public static Task<Result> Backup(string repoFolder, string name, string vaultRoot, bool docs = true, CancellationToken ct = default) =>
            vaultRoot == null ? Task.FromResult(new Result { Say = "NO LAB FOLDER (SETTINGS → THE LAB)" }) : BackupTo(repoFolder, Path.Combine(vaultRoot, SafeName(name)), name, docs, ct);

        /// <summary>Bundle into a given folder (2.0.0: a Lab project's own _Catalyzer folder): &lt;dir&gt;/&lt;name&gt;.bundle, its
        /// monthly copies, doc copies and notes beside it.</summary>
        public static async Task<Result> BackupTo(string repoFolder, string dir, string name, bool docs = true, CancellationToken ct = default)
        {
            var r = new Result();
            name = SafeName(name);
            await Gate.WaitAsync(ct);
            try
            {
                Directory.CreateDirectory(dir);
                var final = Path.Combine(dir, name + ".bundle");
                r.Bundle = final;

                // what the refs are now; nothing to do if they match the last bundle
                var (rc, refs) = await GitHub.Git(repoFolder, "for-each-ref --format=\"%(objectname) %(refname)\" refs/heads refs/tags", 60000);
                if (rc != 0) { r.Say = "NOT A GIT REPO: " + GitHub.First(refs); return r; }
                if (string.IsNullOrWhiteSpace(refs)) { r.Ok = true; r.Skipped = true; r.Say = "NO COMMITS YET"; return r; }
                // two PCs share one bundle: never replace it with a history that's missing the other PC's work
                if (File.Exists(final) && await Missing(repoFolder, final) is string missing)
                {
                    r.Behind = true;
                    r.Say = "ONEDRIVE HAS WORK THIS PC DOESN'T (" + missing + ")  //  PULL FIRST";
                    return r;
                }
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
                // what this bundle is, so GET FROM ONEDRIVE never offers a group (they sync their own way) as a plain repo
                var kind = File.Exists(Path.Combine(repoFolder, ".git")) ? "group" : "repo";
                var kf = Path.Combine(dir, ".kind");
                if (!File.Exists(kf) || File.ReadAllText(kf).Trim() != kind) LabManifest.WriteAtomic(kf, kind + "\n");
                // a repo that tracks this bundle reads it back, so its ahead / behind stay true
                if (r.Written)
                {
                    var (uc, url) = await GitHub.Git(repoFolder, "remote get-url " + Remote, 15000);
                    if (uc == 0 && string.Equals(url.Trim(), final, StringComparison.OrdinalIgnoreCase)) await GitHub.Git(repoFolder, "fetch --quiet " + Remote, 300000);
                }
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

        // ================================================================== the vault as a git remote (Aaron, 2026-11-30)
        // OneDrive is the source of truth, GitHub is only for publishing. A repo that isn't on GitHub tracks a remote
        // called "vault" whose URL is its bundle: git fetches straight from a bundle file, so PULL, ahead / behind and
        // the git drawer work as they do with GitHub; PUSH writes a new bundle (Backup) instead of git push. The URL is
        // this PC's path, so it's set again on each PC (Attach); .git/config is never committed.

        public const string Remote = "vault";

        public static string BundleOf(string vaultRoot, string name) => vaultRoot == null ? null : Path.Combine(vaultRoot, SafeName(name), SafeName(name) + ".bundle");

        /// <summary>The first bundle head this repo doesn't have (as "branch abc1234"), or null when the repo holds
        /// everything in the bundle. Missing objects count as missing.</summary>
        public static async Task<string> Missing(string repoFolder, string bundle)
        {
            var (lc, heads) = await GitHub.Git(repoFolder, "bundle list-heads \"" + bundle + "\"", 120000);
            if (lc != 0) return null;   // unreadable (mid-sync): Backup's own verify decides
            foreach (var line in heads.Replace("\r", "").Split('\n'))
            {
                var f = line.Trim().Split(' ', 2);
                if (f.Length < 2 || f[0].Length < 7 || f[1] == "HEAD") continue;
                var sha = f[0]; var name = f[1].Replace("refs/heads/", "").Replace("refs/tags/", "tag ");
                var (ec, _) = await GitHub.Git(repoFolder, "cat-file -e " + sha + "^{commit}", 30000);
                if (ec != 0) return name + " " + sha.Substring(0, 7);
                var (rc, ro) = await GitHub.Git(repoFolder, "rev-list -n 1 " + sha + " --not --branches --tags", 60000);
                if (rc != 0 || ro.Trim() != "") return name + " " + sha.Substring(0, 7);
            }
            return null;
        }

        /// <summary>Point the repo's "vault" remote at its bundle (adding it if needed) and, when the repo has no other
        /// remote, make the vault its upstream: the first bundle is written if there isn't one. Groups (a .git pointer
        /// file) are left alone; they sync their own way.</summary>
        public static Task<(bool ok, string say)> Attach(string repoFolder, string name, string vaultRoot) =>
            vaultRoot == null ? Task.FromResult((false, "NO LAB FOLDER")) : AttachBundle(repoFolder, BundleOf(vaultRoot, name));

        /// <summary><see cref="Attach"/> with the bundle's own path (2.0.0: inside the project's _Catalyzer folder).</summary>
        public static async Task<(bool ok, string say)> AttachBundle(string repoFolder, string bundle)
        {
            if (!Directory.Exists(Path.Combine(repoFolder, ".git"))) return (false, "NOT A PLAIN REPO");
            var (_, remotes) = await GitHub.Git(repoFolder, "remote", 15000);
            var list = remotes.Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x != "").ToList();
            if (list.Contains(Remote))
            {
                var (_, url) = await GitHub.Git(repoFolder, "remote get-url " + Remote, 15000);
                if (!string.Equals(url.Trim(), bundle, StringComparison.OrdinalIgnoreCase))
                    await GitHub.Git(repoFolder, "remote set-url " + Remote + " \"" + bundle + "\"", 15000);
            }
            else
            {
                var (ac, ao) = await GitHub.Git(repoFolder, "remote add " + Remote + " \"" + bundle + "\"", 15000);
                if (ac != 0) return (false, "COULDN'T ADD THE VAULT REMOTE: " + GitHub.First(ao));
            }
            bool only = list.All(x => x == Remote);
            if (!File.Exists(bundle))
            {
                if (!only) return (true, "ATTACHED (NO BUNDLE YET)");
                var b = await BackupTo(repoFolder, Path.GetDirectoryName(bundle), Path.GetFileNameWithoutExtension(bundle));
                if (!b.Ok || b.Skipped && !File.Exists(bundle)) return (b.Ok, b.Say);
            }
            var (fc, fo) = await GitHub.Git(repoFolder, "fetch --quiet " + Remote, 300000);
            if (fc != 0) return (false, "COULDN'T READ THE BUNDLE: " + GitHub.First(fo));
            if (only) await Track(repoFolder);
            return (true, "ATTACHED");
        }

        /// <summary>ONEDRIVE FIRST for a repo that's on GitHub today: the vault becomes its upstream (pushes write the
        /// bundle, then go to GitHub too). Refused when OneDrive has work this PC lacks. Undo: track origin again.</summary>
        public static Task<(bool ok, string say)> Adopt(string repoFolder, string name, string vaultRoot) =>
            vaultRoot == null ? Task.FromResult((false, "NO LAB FOLDER")) : AdoptBundle(repoFolder, BundleOf(vaultRoot, name));

        /// <summary><see cref="Adopt"/> with the bundle's own path. A repo with no commits yet is refused.</summary>
        public static async Task<(bool ok, string say)> AdoptBundle(string repoFolder, string bundle)
        {
            var (hc, _) = await GitHub.Git(repoFolder, "rev-parse -q --verify HEAD", 15000);
            if (hc != 0) return (false, "NO COMMITS YET: COMMIT ONCE, THEN ADD IT");
            var (ok, say) = await AttachBundle(repoFolder, bundle);
            if (!ok) return (ok, say);
            var b = await BackupTo(repoFolder, Path.GetDirectoryName(bundle), Path.GetFileNameWithoutExtension(bundle));
            if (!b.Ok) return (false, b.Say);
            var (fc, fo) = await GitHub.Git(repoFolder, "fetch --quiet " + Remote, 300000);
            if (fc != 0) return (false, "COULDN'T READ THE BUNDLE: " + GitHub.First(fo));
            var (bc, branch) = await GitHub.Git(repoFolder, "symbolic-ref -q --short HEAD", 15000);
            if (bc != 0) return (false, "NOT ON A BRANCH");
            var (sc, so) = await GitHub.Git(repoFolder, "branch --set-upstream-to " + Remote + "/" + branch.Trim() + " " + branch.Trim(), 15000);
            return sc == 0 ? (true, "ONEDRIVE FIRST: PUSHES SAVE TO ONEDRIVE, THEN GITHUB") : (false, GitHub.First(so));
        }

        /// <summary>The current branch tracks vault/&lt;branch&gt; when the vault has it and nothing else is tracked.</summary>
        public static async Task Track(string repoFolder)
        {
            var (bc, branch) = await GitHub.Git(repoFolder, "symbolic-ref -q --short HEAD", 15000);
            branch = branch.Trim();
            if (bc != 0 || branch == "") return;
            var (uc, _) = await GitHub.Git(repoFolder, "rev-parse --abbrev-ref " + branch + "@{u}", 15000);
            if (uc == 0) return;
            var (vc, _) = await GitHub.Git(repoFolder, "rev-parse -q --verify refs/remotes/" + Remote + "/" + branch, 15000);
            if (vc == 0) await GitHub.Git(repoFolder, "branch --set-upstream-to " + Remote + "/" + branch + " " + branch, 15000);
        }

        /// <summary>PUSH for a repo whose upstream is the vault: write the bundle (refused when OneDrive has work this PC
        /// lacks), then read it back so ahead / behind are true, and track the branch if it's new.</summary>
        public static async Task<(bool ok, string say)> Push(string repoFolder)
        {
            var (uc, url) = await GitHub.Git(repoFolder, "remote get-url " + Remote, 15000);
            url = url.Trim();
            if (uc != 0 || !url.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase)) return (false, "NO VAULT REMOTE");
            var r = await BackupTo(repoFolder, Path.GetDirectoryName(url), Path.GetFileNameWithoutExtension(url));
            if (!r.Ok) return (false, r.Say);
            await GitHub.Git(repoFolder, "fetch --quiet " + Remote, 300000);
            await Track(repoFolder);
            return (true, r.Written ? "SAVED TO ONEDRIVE " + r.Say.Replace("BACKED UP ", "") : "ONEDRIVE ALREADY HAS IT");
        }

        /// <summary>Bring a project from the vault onto this PC: clone the bundle, then the clone's remote becomes
        /// "vault" (git names it origin) and the branch tracks it.</summary>
        public static async Task<(bool ok, string say)> Get(string bundle, string intoFolder)
        {
            var (ok, say) = await Restore(bundle, intoFolder);
            if (!ok) return (ok, say);
            await GitHub.Git(intoFolder, "remote rename origin " + Remote, 15000);
            await GitHub.Git(intoFolder, "fetch --quiet " + Remote, 300000);
            await Track(intoFolder);
            return (true, "ON THIS PC: " + intoFolder.ToUpperInvariant());
        }

        /// <summary>The vault's plain repos (folders holding a bundle; groups left out).</summary>
        public static List<(string name, string bundle, DateTime when, long size)> List(string vaultRoot)
        {
            var list = new List<(string, string, DateTime, long)>();
            if (vaultRoot == null || !Directory.Exists(vaultRoot)) return list;
            foreach (var d in Directory.GetDirectories(vaultRoot))
            {
                var n = Path.GetFileName(d);
                var b = Path.Combine(d, n + ".bundle");
                var k = Path.Combine(d, ".kind");
                try { if (File.Exists(k) && File.ReadAllText(k).Trim() == "group") continue; } catch { }
                if (File.Exists(b)) { var fi = new FileInfo(b); list.Add((n, b, fi.LastWriteTime, fi.Length)); }
            }
            return list.OrderBy(x => x.Item1, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).Substring(0, 32);
        public static string Size(long b) => b >= 1 << 30 ? (b / (double)(1 << 30)).ToString("0.0") + " GB" : b >= 1 << 20 ? (b / (double)(1 << 20)).ToString("0.0") + " MB" : Math.Max(1, b >> 10) + " KB";
    }
}
