using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Catalyzer.Lab;
using Xunit;

namespace Catalyzer.Tests
{
    /// <summary>
    /// The real thing against OneDrive, on Aaron's PC only: runs when LAB_CLOUD_PATH is set (the Lab folder, relative to
    /// the OneDrive root) and The Lab is signed in (it shares Catalyzer's encrypted token cache). Everything it makes
    /// goes in &lt;Lab&gt;/_LabTest/run-&lt;time&gt;; nothing is deleted (delete _LabTest by hand when you like).
    ///   $env:LAB_CLOUD_PATH = "[+] Me/The New Lab"; dotnet test tests/Catalyzer.Tests --filter LabCloud
    /// </summary>
    public class LabCloudTests
    {
        private static string Rel => Environment.GetEnvironmentVariable("LAB_CLOUD_PATH");

        [Fact]
        public async Task LabCloud_MakesAFolderInTheCloudThatSyncsDown()
        {
            if (string.IsNullOrWhiteSpace(Rel)) return;   // not configured: nothing to check here
            var who = await OneDrive.SignedInAs();
            Assert.False(who == null, "sign in to OneDrive in Catalyzer first (Settings → The Lab)");

            var root = await OneDrive.ItemByPath(Rel);
            Assert.NotNull(root); Assert.True(root.IsFolder);
            var (test, _) = await OneDrive.CreateFolder(root.Id, "_LabTest", reuse: true);
            Assert.True(test.IsFolder);

            var lab = new LabRoot { Rel = OneDrive.Join(Rel, "_LabTest"), Drive = await OneDrive.DriveType() == "business" ? "business" : "personal" };
            var name = "run-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            Assert.False(await LabFolder.Exists(lab, name, true));
            var subs = LabTypes.Find("hardware").LabFolders;
            var r = await LabFolder.Create(lab, name, subs, signedIn: true);
            Assert.Equal("cloud", r.How); Assert.False(r.Existed); Assert.StartsWith("https://", r.WebUrl);
            Assert.True(await LabFolder.Exists(lab, name, true));

            // the starter folders are there in the cloud
            var made = await OneDrive.ItemByPath(OneDrive.Join(lab.Rel, name));
            var kids = (await OneDrive.Children(made.Id)).Select(k => k.Name).ToList();
            foreach (var s in subs) Assert.Contains(s, kids);

            // a second run reuses it (the retry case), nothing is lost
            var again = await LabFolder.Create(lab, name, subs, signedIn: true);
            Assert.True(again.Existed);

            // a name with OneDrive-awkward characters survives the path encoding
            var odd = await LabFolder.Create(lab, name + " [+] #1 & more", Array.Empty<string>(), signedIn: true);
            Assert.False(odd.Existed);
            Assert.NotNull(await OneDrive.ItemByPath(OneDrive.Join(lab.Rel, name + " [+] #1 & more")));

            // and the OneDrive client brings it down to this PC (pinned parents keep it local)
            var local = lab.LocalOf(name);
            Assert.NotNull(local);
            for (int i = 0; i < 90 && !Directory.Exists(local); i++) await Task.Delay(1000);
            Assert.True(Directory.Exists(local), "not synced down after 90 s: " + local);
        }
    }
}
