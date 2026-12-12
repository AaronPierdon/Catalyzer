using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Atlas.Lab;
using Atlas.Sdk;

namespace Atlas
{
    /// <summary>
    /// The Lab's setup (spec: docs/design/LAB.md): OneDrive sign-in (MSAL, system browser), the Lab folder (a folder inside
    /// OneDrive, chosen in Settings → The Lab and the welcome), its top folders, and the LAB button. The board side (tabs,
    /// chip, Add to The Lab...) is HubWindow.LabV2.cs.
    /// </summary>
    public sealed partial class HubWindow
    {
        private string _odUser;
        private bool _odBusy;
        private bool OneDriveOn => _odUser != null;

        private static LabRoot LabNow => new LabRoot { Rel = Prefs.Value.LabPath, Drive = Prefs.Value.LabDrive ?? "personal" };

        private void InitLab()
        {
            if (Prefs.Value.OneDriveClientId is string cid && Guid.TryParse(cid, out _)) OneDrive.ClientId = cid;
            PluginHost.I?.AddAction(new ProjectAction
            {
                Id = "lab", Label = "LAB", Glyph = "", Order = -5, Tip = "ITS LAB FOLDER (ONEDRIVE): ASSETS, FILES, DOCS",
                AppliesTo = p => LabNow.IsSet && LabItemOf(p) != null,
                Run = p => { if (LabItemOf(p) is Lab.LabV2.Item it) OpenLabFolder(it); },
            });
            LoadLabSettings();
            if (!Prefs.Offline) EnsureLabRoot();
            _odUser = Prefs.Value.OneDriveUser;   // shown at once; confirmed (or cleared) quietly below
            if (!Prefs.Offline) _ = CheckOneDrive();
        }

        private async Task CheckOneDrive()
        {
            try
            {
                var who = await OneDrive.SignedInAs();
                _odUser = who;
                if (who != Prefs.Value.OneDriveUser) Prefs.Save(p => p.OneDriveUser = who);
            }
            catch (Exception ex) { Log.Write("onedrive check: " + ex.Message); }
        }

        // ------------------------------------------------------------------ setup (Settings → The Lab, and the welcome)

        /// <summary>OneDrive sign-in + the Lab folder, as a panel the settings drawer and the welcome both show.</summary>
        private FrameworkElement LabSetup(Action changed)
        {
            var box = new StackPanel();
            var (accRow, accSet) = Step("");
            void Acc()
            {
                if (_odBusy) accSet("SIGNING IN  //  FINISH IN YOUR BROWSER (CANCEL BELOW)", Tone.Select, true);
                else if (OneDriveOn) accSet("ONEDRIVE  //  SIGNED IN AS " + _odUser.ToUpperInvariant() + "  (" + (Prefs.Value.LabDrive ?? "personal").ToUpperInvariant() + ")", Tone.Ok, false);
                else accSet("ONEDRIVE  //  NOT SIGNED IN", Tone.Dim, false);
            }
            Acc();
            box.Children.Add(accRow);
            var btns = new WrapPanel { Margin = new Thickness(0, 8, 0, 4) };
            CancellationTokenSource cts = null;
            if (!OneDriveOn)
            {
                var sign = new CzButton(_odBusy ? "CANCEL" : "SIGN IN WITH MICROSOFT", null, "", primary: !_odBusy) { Margin = new Thickness(0, 0, 8, 8) };
                sign.Click = async () =>
                {
                    if (_odBusy) { cts?.Cancel(); return; }
                    _odBusy = true; Acc(); sign.SetLabel("CANCEL");
                    cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
                    try
                    {
                        var who = await OneDrive.SignIn(cts.Token);
                        string drive = "personal";
                        try { drive = await OneDrive.DriveType() == "business" ? "business" : "personal"; } catch (Exception ex) { Log.Write("drive type: " + ex.Message); }
                        _odUser = who;
                        Prefs.Save(x => { x.OneDriveUser = who; if (x.LabPath == null || x.LabDrive != drive) { x.LabDrive = drive; } });
                        Say("ONEDRIVE  //  SIGNED IN AS " + who.ToUpperInvariant());
                    }
                    catch (OperationCanceledException) { Say("ONEDRIVE SIGN-IN CANCELLED"); }
                    catch (Exception ex) { Log.Write("onedrive sign-in: " + ex.Message, show: true); }
                    finally { _odBusy = false; cts?.Dispose(); cts = null; }
                    changed?.Invoke();
                };
                btns.Children.Add(sign);
            }
            else
            {
                btns.Children.Add(new CzButton("SIGN OUT", async () =>
                {
                    try { await OneDrive.SignOut(); } catch (Exception ex) { Log.Write("onedrive sign-out: " + ex.Message); }
                    _odUser = null; Prefs.Save(x => x.OneDriveUser = null); Say("ONEDRIVE  //  SIGNED OUT ON THIS PC"); changed?.Invoke();
                }, "") { Margin = new Thickness(0, 0, 8, 8) });
            }
            box.Children.Add(btns);

            // the Lab folder
            var lab = LabNow;
            var local = lab.Local();
            box.Children.Add(Cz.Mono("LAB FOLDER", 10, "CzTextDimBrush").Also(t => t.Margin = new Thickness(0, 10, 0, 6)));
            var where = lab.IsSet ? "ONEDRIVE / " + string.Join(" / ", OneDrive.Segments(lab.Rel)).ToUpperInvariant() : "NOT SET";
            box.Children.Add(Cz.Mono(where, 11.5, lab.IsSet ? "CzTextBrush" : "CzTextFaintBrush").Also(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, 8); }));
            var lb = new WrapPanel();
            lb.Children.Add(new CzButton(lab.IsSet ? "CHANGE" : "CHOOSE", () => { ChooseLabFolder(); changed?.Invoke(); }, "", primary: !lab.IsSet) { Margin = new Thickness(0, 0, 8, 8) });
            if (local != null && Directory.Exists(local)) lb.Children.Add(new CzButton("OPEN", () => PluginHost.I?.OpenFolder(local), "") { Margin = new Thickness(0, 0, 8, 8) });
            box.Children.Add(lb);
            string state;
            if (!lab.IsSet) state = "Pick a folder inside OneDrive (make a new one in the picker if you like). Choosing it makes Projects, _Catalyzer and _Scrapped inside, and nothing else: no project goes in until you add it.";
            else if (local == null) state = "OneDrive isn't set up on this PC, so the Lab works through the cloud only (sign in above).";
            else if (!Directory.Exists(local)) state = "It isn't on this PC (yet): OneDrive may still be syncing it.";
            else if (!Pinned(local)) state = "Tip: in File Explorer, right-click it → Always keep on this device, so every project folder made in the cloud lands here too.";
            else state = "Kept on this device: project folders made in the cloud land here by themselves.";
            box.Children.Add(Note(state));
            return box;
        }

        // ------------------------------------------------------------------ the Lab's settings and its root

        /// <summary>The Lab's settings, kept in this PC's prefs.</summary>
        private void LoadLabSettings()
        {
            LabSettings s = null;
            if (Prefs.Value.LabSettings is string j)
                try { s = LabSettings.FromJson(System.Text.Json.Nodes.JsonNode.Parse(j)); } catch (Exception ex) { Log.Write("lab settings: " + ex.Message); }
            LabSettings.Current = s ?? new LabSettings();
        }

        private void SaveLabSettings() => Prefs.Save(x => x.LabSettings = LabSettings.Current.ToJson().ToJsonString());

        /// <summary>The Lab's top folders (Projects, _Catalyzer, _Scrapped) and Projects' categories mirrored into _Scrapped.
        /// Nothing else is made, moved or deleted.</summary>
        private void EnsureLabRoot()
        {
            var local = LabNow.Local();
            if (local == null || !Directory.Exists(local)) return;
            try { var made = Lab.LabV2.Ensure(local); if (made.Count > 0) Log.Write("the lab: made " + string.Join(", ", made), show: true); }
            catch (Exception ex) { Log.Write("lab root: " + ex.Message, show: true); }
            // 2.21: each project's _Catalyzer → ⌬ Catalyzer, once (the repos' OneDrive links follow on the rescan)
            if (!Prefs.Offline) try { var tidied = Lab.LabV2.TidyMeta(local); if (tidied.Count > 0) Log.Write("the lab: _Catalyzer → " + Lab.LabV2.MarkedMeta + " in " + string.Join(", ", tidied), show: true); }
            catch (Exception ex) { Log.Write("lab root: " + ex.Message, show: true); }
        }

        private static bool Pinned(string dir) { try { return ((int)File.GetAttributes(dir) & 0x80000) != 0; } catch { return false; } }

        private void ChooseLabFolder()
        {
            var drive = Prefs.Value.LabDrive ?? "personal";
            var root = OneDrive.LocalRoot(drive);
            if (root == null) { Say("ONEDRIVE ISN'T SET UP ON THIS PC  //  INSTALL OR SIGN IN TO THE ONEDRIVE APP, THEN TRY AGAIN"); return; }
            var cur = LabNow.Local();
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "The Lab folder: a folder inside OneDrive", InitialDirectory = cur != null && Directory.Exists(cur) ? cur : root };
            if (dlg.ShowDialog(this) != true) return;
            var rel = OneDrive.ToRel(dlg.FolderName, root);
            if (rel == null) { Say("PICK A FOLDER INSIDE ONEDRIVE  //  " + root.ToUpperInvariant()); return; }
            if (rel == "") { Say("PICK (OR MAKE) A FOLDER INSIDE ONEDRIVE, NOT ONEDRIVE ITSELF"); return; }
            if (_board.Items.Any(x => dlg.FolderName.StartsWith(x.Folder + "\\", StringComparison.OrdinalIgnoreCase) || string.Equals(dlg.FolderName, x.Folder, StringComparison.OrdinalIgnoreCase)))
            { Say("THAT'S INSIDE A SOFTWARE PROJECT  //  THE LAB FOLDER MUST NOT BE INSIDE ONE"); return; }
            Prefs.Save(x => x.LabPath = rel);
            EnsureLabRoot();
            Say("LAB FOLDER  //  ONEDRIVE / " + rel.ToUpperInvariant());
            _ = VerifyLabInCloud(rel);
            _board.Rescan();
        }

        private async Task VerifyLabInCloud(string rel)
        {
            if (!OneDriveOn) return;
            try
            {
                var it = await OneDrive.ItemByPath(rel);
                if (it == null) Say("THE LAB FOLDER ISN'T IN ONEDRIVE'S CLOUD YET  //  IS THE ONEDRIVE APP SYNCING?");
                else if (!it.IsFolder) Say("THAT'S A FILE IN ONEDRIVE, NOT A FOLDER");
            }
            catch (Exception ex) { Log.Write("lab verify: " + ex.Message); }
        }
    }
}
