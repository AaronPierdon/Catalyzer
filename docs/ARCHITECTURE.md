# ARCHITECTURE — Catalyzer

The inventory and the reasons: what Catalyzer is built from and why each piece was chosen. What it does for the
user is in [SUMMARY.md](SUMMARY.md). Contracts other code depends on are in `design/`: the link
([LINK](design/LINK.md)), `catalyzer.json` ([MANIFEST](design/MANIFEST.md)) and the plugin API
([PLUGINS](design/PLUGINS.md)).

## Stack at a glance
| Layer | Technology | Why this |
|---|---|---|
| App | .NET 10, WPF (`net10.0-windows`) | Windows-only desktop hub; same stack as Nexus, so the look and Nexus.Kit carry over |
| UI | code-built WPF: `OnRender` + `FrameworkElement`s, no XAML | chamfers, glow, decode-in text and live theme roles are easier to own in code than to fight in templates |
| Tray | Windows Forms `NotifyIcon` only | WPF has no tray icon; the menu itself is our glass `CzMenu` |
| Git | hidden `git.exe` processes | uses Aaron's real git config and Git Credential Manager, behaves exactly like his terminal, no native library to ship |
| GitHub | REST through `HttpClient`, the token borrowed from Git Credential Manager per request | no `gh` dependency and no stored secret: the key is never written or logged |
| Running things | Windows PowerShell 5.1, hidden, in a Job object (kill-on-close) | ships with Windows; the job guarantees nothing outlives Catalyzer |
| Settings / JSON | `System.Text.Json` | built in; settings are written atomically (temp file + move) and read tolerantly |
| OneDrive | MSAL.NET (system browser, `http://localhost`), Microsoft Graph over `HttpClient` | Microsoft's own sign-in library and its standard desktop flow; plain HTTP for the few Graph calls instead of the large Graph SDK |
| Extensibility | plugins: .dlls loaded into the default context against `Catalyzer.Sdk` | simple and fast; the cost (no unloading, so plugin on/off needs a restart) is accepted |

## Parts
| Part | Folder / project | Owns |
|---|---|---|
| **App** | `src/Catalyzer` | window, board, cards, drawers (settings, notes, feed, GitHub), dialogs (welcome, new project, cleanup), theme layer, tray, plugin host |
| **The Lab** | `src/Catalyzer/Lab/` + `HubWindow.Lab.cs`, `HubWindow.NewProject.cs` | project types, the Lab keys in `catalyzer.json`, OneDrive, NEW PROJECT's pipeline; the LAB button, chip and settings |
| **Tests** | `tests/Catalyzer.Tests` | xUnit: The Lab's rules and whole NEW PROJECT runs against throwaway folders and bare repos; a cloud test on the PC |
| **SDK** | `src/Catalyzer.Sdk` | the plugin API (API 5): themes, card actions and badges, project sources, background work, feeds, plugin settings. Add-only |
| **NexusPlugin** | `plugins/Catalyzer.Nexus` | the live Nexus theme (through `NexusPublicApi`) and the NEXUS button |
| **LinkPlugin** | `plugins/Catalyzer.Link` | LINK per card: a hidden Windows terminal through a mailbox in the repo |
| **HelpersPlugin** | `plugins/Catalyzer.Helpers` | a project's long-running scripts (`helpers` in `catalyzer.json`) |
| **Principles** | `principles/` | the Catalyzer Development Principles and the templates NEW PROJECT copies. Docs only, versioned in `principles/VERSION` |
| **tools** | `tools/` | `install.ps1` (Release → `%LOCALAPPDATA%\Programs\Catalyzer`, principles bundled), `uninstall.ps1`, `snap.ps1` |

The app never references a plugin or Nexus. Plugins only see the SDK.

## Libraries
| Library | Used for | Why this one |
|---|---|---|
| .NET 10 BCL (`System.Text.Json`, `HttpClient`, `FileSystemWatcher`, `Process`) | everything not UI | no third-party packages to update or audit |
| `Microsoft.Identity.Client` + `.Extensions.Msal` 4.92 | OneDrive sign-in, the encrypted token cache (DPAPI) | Microsoft's supported library for Entra / Microsoft account sign-in; hand-rolled OAuth would be the risk. The app's only NuGet packages |
| `Microsoft.VisualBasic.FileIO` | `_devSpace` cleanup to the Recycle Bin | the only built-in way to recycle rather than delete |
| Nexus.Kit (NexusPlugin only) | the live Nexus look | Nexus publishes its theme there; the app itself stays independent |

## Main classes
| Class | File | What it's for |
|---|---|---|
| `App` | `src/Catalyzer/App.cs` | start-up, single instance, `--snapshot`, `--autostart` |
| `Board` | `Board.cs` | the project list, rescans, the folder watcher |
| `Projects` | `Projects.cs` | finding projects, reading `catalyzer.json`, reading git |
| `ProjectCard` | `ProjectCard.cs` | one card: header, git line, activity, badges, buttons |
| `HubWindow` (partial: `.Settings` `.Work` `.Feed` `.Notes` `.GitHub` `.NewProject` `.Welcome` `.DevSpace` `.Dialog`) | `HubWindow*.cs` | the window and everything on it |
| `Notes` | `Notes.cs` | reading and editing `docs/NOTES.md`, and syncing it (NOTES.md only) |
| `NotesCache` | `NotesCache.cs` | the notes backups: snapshot each new version, cap the size, purge projects that left |
| `Repo` | `Repo.cs` | whole-repo git: where it stands (`State`, `Kind`, block reasons), and safe `Pull` / `Push` / `CommitFiles` |
| `HubWindow.Git` | `HubWindow.Git.cs` | the GIT chip, the git drawer, FETCH ALL, Visual Studio on Git Changes |
| `HubWindow.Apps` | `HubWindow.Apps.cs` | UPDATE / INSTALL on each app's card: repo `<Version>` vs installed exe, runs the app's `tools\install.ps1` hidden |
| `HubWindow.Update` | `HubWindow.Update.cs` | the UPDATE chip: repo version vs running version, runs `tools\install.ps1 -Log` hidden |
| `GitHub` | `GitHub.cs` | GitHub REST (repos, create, `Has`, `SetLabTopics`) and hidden git for clone / push |
| `LabTypes` | `Lab/LabTypes.cs` | the nine types and their Lab starter folders; name rules, ids (slugs), loop checks, topics |
| `LabManifest` | `Lab/LabManifest.cs` | the Lab keys in `catalyzer.json`: read tolerantly, edit atomically keeping other keys |
| `OneDrive` | `Lab/OneDrive.cs` | MSAL sign-in, Graph calls (item by path, create folder, children) with retries, local ↔ OneDrive paths |
| `LabCreate`, `LabFolder`, `LabRoot` | `Lab/LabCreate.cs` | NEW PROJECT without UI: checks, templates by type, commit, GitHub, topics, the Lab folder (cloud first) |
| `GroupRepo` | `Lab/GroupRepo.cs` | a group repo: create (separate git dir + relative pointer + allowlist), members, sync, attach, track, size |
| `LabV2` | `Lab/LabV2.cs` | 2.0.0's Lab: layout, the `_Catalyzer\catalyzer.json` marker, scan of Projects\, Add to The Lab, New Lab project, zip, break the GitHub link, GET |
| `Vault` | `Lab/Vault.cs` | one git bundle per project in `<Lab>/_Vault` (verified, swapped in atomically, skipped when refs haven't moved, refused when the bundle has commits this repo lacks), monthly copies, loose doc copies, restore; the bundle as the `vault` git remote (Attach, Track, Push, Get, Adopt, List) |
| `LabSettings` | `Lab/LabSettings.cs` | per-type and sync settings: tolerant JSON, safe values only, defaults from LabTypes |
| `LabRepo` | `Lab/LabRepo.cs` | TheLab repo: lab.json + index.json, written on change, committed alone |
| `LabIndex`, `LabMarker`, `LabMove` | `Lab/LabIndex.cs` | the Lab's projects by marker (`project.lab` / a member's catalyzer.json), wherever they sit; the marker; checked, logged, undoable folder moves |
| `HubWindow.LabFind` | `HubWindow.LabFind.cs` | reconciles cards with the index (watcher + every rescan): follows moved folders, LAB MISSING + LOCATE, copies, nesting = parent, move offers |
| `LabRemove` | `Lab/LabRemove.cs` | retire or remove: the plan, its summary, the steps (the outside world passed in, so tests fake it) |
| `HubWindow.Groups` | `HubWindow.Groups.cs` | group cards (a project source over `<Lab>/<Type>/*`), the GROUP chip, sync triggers, the Lab repo, the REMOVE dialog |
| `HubWindow.Lab` | `HubWindow.Lab.cs` | the LAB button and chip, type / parent changes, Settings → The Lab, the welcome's step 3 |
| `PluginHost` | `Plugins.cs` | loads plugins, implements `ICatalyzerHost` |
| `ThemeService`, `Cz` | `Theme.cs`, `Controls.cs` | theme roles as `Cz*` resources; the drawn controls (Glass, CzButton, Chip, CzMenu…) |
| `Prefs`, `Log` | `Prefs.cs` | settings.json; the log (rolls at 1 MB) |
| `LinkPlugin`, `Link` | `plugins/Catalyzer.Link/LinkPlugin.cs` | the link: mailbox, queue, runner, feed |
| `HelpersPlugin` | `plugins/Catalyzer.Helpers/HelpersPlugin.cs` | helpers: start, stop, restart, logs, trust |

## How the main flows work
### Start-up
1. `App.Main` keeps one copy running (a second start brings the first back, even from the tray), then `Boot`:
   theme service → `Board` → `PluginHost.LoadAll` → `HubWindow` → rescan.
2. `Board.Rescan` → `Projects.Scan` finds the repos; `Projects.Read` reads each `catalyzer.json`; `Projects.LoadGit`
   reads git in the background.
3. `HubWindow.BuildCards` makes a `ProjectCard` per project; plugins add buttons, badges, themes and work.

### Notes
1. `HubWindow.InitNotes` registers the `notes` and `notes-sync` badges; `NotesBadge` counts notes, cached by file
   time.
2. `OpenNotes` loads `Notes` and draws the list. Enter → `Notes.Add` (top of `## Notes`, stamped
   `yyyy-MM-dd HH:mm`).
3. `Notes.Sync` commits NOTES.md alone, fetches, brings in GitHub's commits only if they touch nothing but NOTES.md
   (fast-forward or merge; a conflict is aborted and reported), and pushes only if every unpushed commit is
   notes-only. Triggered by the SYNC chip, the drawer, and auto-sync 60 s after the last edit.
4. **WIPE + SYNC:** confirm → `PullIfSafe` → backup → `Notes.Wipe` (keeps the intro, empties the notes) → `Sync`.
5. A `FileSystemWatcher` per `docs\` folder refreshes the chip and drawer when anything changes the file, and
   `NotesCache.Snapshot` saves the new version.

### Git on the card
1. `Board.GitLoaded` (after every `Projects.LoadGit`) → `RefreshRepo` → `Repo.Read`: `status --porcelain=v1 -b -z`,
   in-progress markers (`MERGE_HEAD`, `rebase-*`…), `index.lock`, unfinished link requests, `FETCH_HEAD`'s time,
   incoming / outgoing logs, risky-file flags. `Finish` turns that into one `Kind`, a one-line `Why`, and
   `CanPull` / `CanPush` / `CanCommit` with the reason when they're off.
2. `GitBadge` draws the chip; `GitGo` does the one sensible thing for its `Kind`.
3. `Repo.Pull` re-reads with a fetch and refuses unless `CanPull`, then `merge --ff-only @{u}`. `Repo.Push` re-reads
   with a fetch, refuses unless `CanPush`, then `push` (or, for a new branch, `ls-remote` first and `push -u` only if
   GitHub has no branch by that name). `Repo.CommitFiles` does `add -A` and `commit` with `--pathspec-from-file`, so
   only the ticked files go in.
4. Every action runs through `RunGit` (one at a time per repo, blocked while notes sync), then re-reads the repo,
   git and notes state.
5. A 15-minute timer and FETCH ALL fetch every repo, three at a time.

### NEW PROJECT (The Lab)
1. The dialog fills a `LabCreate.Plan`. A chosen parent without an id gets one first (its `catalyzer.json`, committed).
2. `LabCreate.Run`: `CheckLocal` (name, folder free, type, principles, parent, Lab set) and `CheckRemote` (GitHub
   `Has`, the Lab folder free, in the cloud when signed in). Nothing is made until all pass.
3. `Scaffold` copies the templates by type (`CLAUDE.docs.md` and no `src`/`tools`/ARCHITECTURE without code), then
   `LabManifest.Set` writes `id`, `type`, `parent`, `lab`, `code`.
4. `git init`, first commit; GitHub `Create` (private by default) and push; `SetLabTopics` (a failure is a warning).
5. `LabFolder.Create`: signed in → Graph creates `<Lab>/<name>` and the starter folders (reusing any that exist);
   else the synced local copy. A failure here is a warning: the project stays, the LAB chip can make it later.

### Changing type or parent
`ApplyLab` refuses a manifest with comments or one it can't read, gives ids to whoever lacks one, refuses loops
(`LabTypes.MakesLoop` over the board's id → parent map), writes the keys, commits `catalyzer.json` alone through
`RunGit` (`Repo.CommitFiles`, then `Push` if there's a remote), retags the GitHub topics, and rescans. Then (1.12.0)
if the Lab folder isn't under where its parent's Lab folder or its type's home says, `OfferLabMove` shows from → to;
`LabMove.Make` checks it (exists, no clash, not into itself, not a group or inside one, not the Lab's own folders,
6 folders deep at most), `LabMove.Run` checks again and renames (an open file makes Windows refuse: nothing moves),
logs it, and the `lab` key follows.

### Finding projects in the Lab folder (1.12.0)
`LabResolve` runs 3 s after any board change and after any folder event under the Lab root (a `FileSystemWatcher`).
It scans the Lab with `LabIndex.Scan` (off the UI thread; skips `_ . [+]` folders and links; 30,000 folders at most),
then for each card with a `lab` key: there → stamp `project.lab` if missing, and the nesting check; gone → the one
folder carrying its id becomes its `lab` (committed), or it's LAB MISSING. Duplicated ids ask once per copy. It never
runs under `--snapshot`. `GroupRepo.FindGroups` now uses the same index, so groups are found under any home.

### Group sync
`GroupRepo.Sync` (one at a time per group): `fetch` → if GitHub is ahead, `reset --mixed @{u}` (HEAD moves, no file
changes: OneDrive already brought them; a diverged HEAD is kept as `refs/lab-backup/<time>`) → `add -A` (retried while
OneDrive holds a lock) → commit what differs → push (one more round if GitHub moved meanwhile). Offline: commit now,
push next time. Triggered at the first scan, every 10 minutes, 5 s after Bitwig's process goes away, and by hand.

### Updating Catalyzer
`CheckUpdate` (whenever the Catalyzer repo is re-read) compares `<Version>` in `src/Catalyzer/Catalyzer.csproj` with
the running assembly. UPDATE runs `tools\install.ps1 -Log %LOCALAPPDATA%\Catalyzer\update.log` hidden: it builds
into `_devSpace\publish` first, then closes Catalyzer, copies on top, and starts the new copy (or the old one again
if a later step failed). If the script exits while this copy still runs, the build failed and the chip says so.

### LINK
1. `LinkPlugin.Toggle` → `Link.Activate` prepares `.catalyzer\link\` (`.gitignore`, `README.md`, `run.sh`, `STATUS`),
   sets aside old requests, starts a 750 ms poll and a 15 s heartbeat.
2. A chat runs `run.sh '<PowerShell>'`, which writes `in\<id>.ps1`.
3. `Link.Tick` → `PickUp` moves it to `out\` (adding the BOM PowerShell 5.1 needs), reads its options, queues it.
   Requests tracked by git are refused.
4. `Link.Launch` starts the hidden runner in the kill-on-close job; it writes `out\<id>.log` and `.done`.
5. `Tail` streams the log into the card's feed.

### Closing with work running
`HubWindow.InitWork` → `Closing`: if `PluginHost.Running > 0`, `Prefs.CloseWithWork` decides: `Prompt`, `ToTray` or
`Exit` (stops everything).

## Data
```
source\repos\*  --scan-->  Project (+ catalyzer.json)  --git.exe-->  GitState  -->  ProjectCard
      | docs\NOTES.md  <--Notes-->  notes drawer --SYNC--> git commit/pull/push      | badges (notes, link, helpers)
      |        \--watcher--> NotesCache --> %LOCALAPPDATA%\Catalyzer\notes-cache\<project>\
      | .catalyzer\link\in\*.ps1  --LinkPlugin-->  powershell (hidden, job)  --> out\*.log/.done --> feed
plugins\*\*.dll  --PluginHost-->  themes · actions · badges · sources · background work · feeds
```
Where each store lives is in [SUMMARY → Where its data lives](SUMMARY.md#where-its-data-lives).

## Decisions and patterns
- **Repos are the source of truth; Catalyzer keeps no database.** Everything it shows is read from the folder,
  git and `catalyzer.json`, so a chat and Catalyzer always agree.
- **The link is a file mailbox, not a server.** Nothing listens on a port; a chat already sees the repo folder, so
  that's the channel. Requests that arrived with a pull or clone (tracked by git) are refused.
- **Notes sync touches NOTES.md only.** It never pushes a chat's unpushed work and never pulls code; anything else
  is left for the project's chat.
- **Nothing runs from a cloned repo until Aaron says so.** A helper's `auto` works only after a first manual start
  (`trusted.json`).
- **Git: only the safe one-click cases.** Fast-forward pulls, non-forced pushes, commits of chosen files. Anything
  that needs judgment (conflicts, merges, rebases, branches, history) goes to Visual Studio's Git window. Aaron uses
  Visual Studio Community, not VS Code, so that's the hand-off.
- **Every git action re-reads first.** The chip can be minutes old; `Pull` and `Push` fetch and re-check before they
  touch anything, so a stale button can't do something unsafe.
- **Updates build before they close.** A broken build never takes Catalyzer (or any app) away. The same install
  contract (principles 07) covers every app, so one chip and one code path update all of them; installs run as their
  own process, outside Catalyzer's job, so they survive Catalyzer restarting.
- **The Lab's tree is metadata.** `parent` ids in each `catalyzer.json`, read on every scan; no index and no
  database. Lab folders sit flat under the Lab root, so moving a project never moves files.
- **Folders first; the vault, not GitHub, is the backup.** A bundle is one finished file, so OneDrive syncs it
  safely; git's live files never enter OneDrive. A bundle is built in %TEMP%, verified, then moved over the old one,
  so a bad backup never replaces a good one. GitHub is an opt-in remote per project.
- **2.0.0: the project folder carries everything.** Marker, history bundle, doc copies and zips sit in the project's
  own `_Catalyzer` folder (not a central `_Vault`), so a folder moved or copied by hand keeps its project. The board
  learns The Lab from one scan of `Projects\` per rescan (`LabV2Source`), cached for the chips and tabs. A code
  project is linked to its repo by the repo's folder name (`repo` in the marker), the same on every PC; the `vault`
  remote's URL is this PC's path to the bundle. The superseded 1.x Lab (groups, `_Vault`, the Lab repo, the folder
  watcher) is switched off at its `Init*` calls, not deleted yet: removing it is a separate, careful change.
- **The vault is a git remote (1.13.0).** git fetches straight from a bundle file, so a repo's `vault` remote points
  at its bundle and its branch tracks `vault/<branch>`: `Repo` keeps one model (ahead / behind / pull / diverged) for
  OneDrive and GitHub alike, and only PUSH differs (`Vault.Push` writes a bundle instead of `git push`). The remote
  URL is a path on this PC, so `Attach` sets it again on every PC at start (`.git/config` isn't committed). A bundle is
  never replaced by a history that's missing any of its heads (`Vault.Missing`): two PCs share one file, and a stale
  PC (or the 30-minute backup) must not erase the other's work. Repos with GitHub are only attached when Aaron
  chooses ONEDRIVE FIRST; until then GitHub stays their upstream and the vault their backup. Known gap: OneDrive may
  still be downloading the other PC's newest bundle; a push then waits for "pull first", it never loses work.
- **Group repos: the work tree is the truth.** OneDrive moves the files between PCs; git only records versions. So a
  sync never merges or checks out: it moves HEAD and commits what's on disk. The git folder stays out of OneDrive.
- **Cloud first, local fallback.** Lab folders are made through Graph when signed in (the OneDrive client brings
  them down, pinned like their parent); otherwise in the synced copy. Settings store the Lab folder relative to the
  OneDrive root, so they work on any PC; the local root comes from the OneDrive client's registry entry.
- **Tokens never touch settings or logs.** MSAL's cache is DPAPI-encrypted per Windows user; settings keep only the
  account name for display.
- **Never delete for the user.** GitHub actions don't delete; `_devSpace` cleanup lists first and recycles.
- **The SDK is add-only.** `Api.Version` goes up when something arrives; nothing is renamed or removed, and plugins
  declare a `MinApi`.
- **No colour literals.** UI asks for roles (`CzAccentBrush`, `Tone.Ok`); themes fill them.

## Where to change things
- **The look:** themes in `Theme.cs`, drawn controls in `Controls.cs`.
- **A setting:** `Prefs.cs` (data) + `HubWindow.Settings.cs` (its row).
- **A card button:** a project's own go in its `catalyzer.json`; global ones in a plugin's `AddAction`.
- **A new plugin:** copy `plugins/Catalyzer.Helpers`; see [design/PLUGINS.md](design/PLUGINS.md).
- **What a chat reads about the link:** `plugins/Catalyzer.Link/Assets/README.md` (written into every linked repo).

## Outside connections
- **GitHub:** git remotes and REST, with Aaron's credentials from Git Credential Manager.
- **OneDrive:** Microsoft Graph (`Files.ReadWrite`, `User.Read`, delegated) through the Azure app registration
  "The Lab" (a public client id in `OneDrive.DefaultClientId`; Settings can override it as `oneDriveClientId`).
- **Nexus:** the settings bus and theme, through NexusPlugin only.
- **Claude chats:** through the repo folder: `.catalyzer\link`, `docs\NOTES.md`, `principles/`.
