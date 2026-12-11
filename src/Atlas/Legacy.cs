using System;
using System.IO;

namespace Atlas
{
    /// <summary>
    /// 2.20: the app was called Catalyzer. On the first start as Atlas, what the old name kept is copied over (never moved,
    /// so the old copy keeps working until the installer retires it):
    ///   %APPDATA%\Catalyzer      → %APPDATA%\Atlas       (settings.json, your plugins, plugin data)
    ///   %LOCALAPPDATA%\Catalyzer → %LOCALAPPDATA%\Atlas  (logs, notes backups, the Google token, caches)
    /// Only when the Atlas folder doesn't have its own yet. The Remote Inbox's local cache isn't copied (it's fetched again).
    /// Names that are file formats keep "catalyzer": .catalyzer\ (the link, the principles), catalyzer.json, the Lab's
    /// _Catalyzer folders, the CATALYZER_* environment variables.
    /// </summary>
    public static class Legacy
    {
        public const string OldName = "Catalyzer";

        public static void Migrate()
        {
            try
            {
                var roam = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string oldR = Path.Combine(roam, OldName), newR = Path.Combine(roam, "Atlas");
                string oldS = Path.Combine(oldR, "settings.json"), newS = Path.Combine(newR, "settings.json"), markR = Path.Combine(newR, "migrated-from-catalyzer.txt");
                if (File.Exists(oldS) && !File.Exists(newS)) { Copy(oldR, newR); File.WriteAllText(markR, "Copied from " + oldR + " on " + DateTime.Now.ToString("o") + Environment.NewLine); }
                // copied earlier, never changed by Atlas since, and the old app changed its settings after: take the newer ones
                else if (File.Exists(oldS) && File.Exists(markR) && File.GetLastWriteTime(newS) <= File.GetLastWriteTime(markR).AddSeconds(5) && File.GetLastWriteTime(oldS) > File.GetLastWriteTime(newS))
                { File.Copy(oldS, newS, true); File.WriteAllText(markR, "Settings copied again from " + oldR + " on " + DateTime.Now.ToString("o") + Environment.NewLine); }
                string oldL = Path.Combine(local, OldName), newL = Path.Combine(local, "Atlas");
                var mark = Path.Combine(newL, "migrated-from-catalyzer.txt");
                if (Directory.Exists(oldL) && !File.Exists(mark))
                {
                    Copy(oldL, newL, skip: "remote-inbox.git");
                    Directory.CreateDirectory(newL);
                    File.WriteAllText(mark, "Copied from " + oldL + " on " + DateTime.Now.ToString("o") + Environment.NewLine);
                }
            }
            catch { }
        }

        /// <summary>Every file under <paramref name="from"/> that <paramref name="to"/> doesn't already have.</summary>
        private static void Copy(string from, string to, string skip = null)
        {
            foreach (var dir in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(from, dir);
                if (skip != null && (rel == skip || rel.StartsWith(skip + Path.DirectorySeparatorChar))) continue;
                Directory.CreateDirectory(Path.Combine(to, rel));
            }
            Directory.CreateDirectory(to);
            foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(from, f);
                if (skip != null && rel.StartsWith(skip + Path.DirectorySeparatorChar)) continue;
                var dest = Path.Combine(to, rel);
                if (File.Exists(dest)) continue;
                try { File.Copy(f, dest); } catch { }
            }
        }
    }
}
