# HANDOFF — Catalyzer

The baton between chats, and Claude's working list. Short and current: each chat rewrites *Last session* and keeps
the lists true. History is in git, not here.

## Last session — 2026-11-30 (4): flat categories (Catalyzer 2.0.1, principles 9.0.1)
- Aaron made `[+] Me\The Lab\Projects\` by hand: Art, Business, Games, Literature, Music, Photography, Software,
  Video, flat, and `Music\Bitwig\[+] Unsorted` (the DAW's drop folder). Code now matches: no `Media` level
  (`LabType.DefaultHome` unused), Games + Photography types, `LabV2.Ensure` mirrors Projects' categories into
  Products, `LabV2.Skip` also skips `[+]` folders. 135 tests.
- Top folders are now Ideas, Projects, Products, `_Catalyzer`, `_Scrapped` (no `_Inbox`, `_Archive`). `_Scrapped`
  mirrors the categories; Settings → The Lab shows its size and suggests a clean-up past 2% of the drive (min 1 GB).
  A *Scrap* action that moves a project there isn't built yet.
- **Next:** Aaron's test (below, "Ready to test"); then the Unsorted sorter (spec *Later*, first in line).

## Earlier — 2026-11-30 (3): The Lab 1.0 (Catalyzer 2.0.0, principles 9.0.0)
- **Spec frozen** with Aaron: Claude Doc "Catalyzer spec: idea → project → product", contract in
  `docs/design/LAB.md`. Build only from it; new ideas go to its *Later*.
- **Did:**
  - `Lab/LabV2.cs`: layout (`Ensure`: Ideas, Projects, Products, _Inbox, _Archive, _Catalyzer and nothing else),
    marker `_Catalyzer\catalyzer.json`, `Scan` (Projects\, sub-projects, skips `_` `.`), `AddRepo` (folder under
    Projects\Software, bundle + doc copies in `_Catalyzer`, `vault` remote as upstream, GitHub kept), `NewProject`
    (not code: folder, starter folders, README / ROADMAP / NOTES), `Zip`, `BreakGitHub`, `Get`. `Vault.BackupTo`,
    `AttachBundle`, `AdoptBundle` (bundle at any path).
  - `HubWindow.LabV2.cs`: LAB | CODE tabs (`Prefs.Tab`), code filter ALL / IN THE LAB / NOT IN THE LAB
    (`Prefs.CodeFilter`), the `lab2` chip + menu (open, zip, break the link, GET), card menu *Add to The Lab…*,
    the dialogs, Settings → The Lab (GET list, GitHub default), `AutoSync` (Lab repos only: push commits, fast-forward
    clean pulls, 5-minute back-off). `+` menu: New Lab project, New code project (old NEW PROJECT, software only, no
    Lab folder, *Add to The Lab* switch), Clone, Add a folder.
  - **Switched off (code kept):** InitGroups (group repos, group sync, the 30-minute backup of every repo, the Lab
    repo), InitLabFind (watcher, move offers), the old LAB chip, the 1.13.0 auto vault attach, the import pick, the
    "show every repo" switch (the scan is always on). Old Settings → The Lab sections replaced.
  - Projects.Read reads a Lab folder's `_Catalyzer\catalyzer.json`. Footer moved to row 3 (the tab bar is row 1).
- **Verified:** 135 tests (8 new in `LabV2Tests`). Snapshots looked at: the CODE tab, Settings → The Lab, New code
  project. **Not seen rendered:** the LAB tab with projects, the Add / Break / New Lab project dialogs (the snapshot
  has no Lab folder set).
- **Ready to test (the spec's acceptance list, together with Aaron):** UPDATE → Settings → The Lab → CHOOSE
  `[+] Me\The Lab` (adds Ideas, Products + its category folders, _Inbox, _Archive, _Catalyzer; Projects untouched) → CODE → right-click ChronoLog → Add to The Lab → watch
  `Projects\Software\ChronoLog\_Catalyzer` fill → commit + push (bundle, then GitHub) → the laptop GETs it,
  commits, pushes → the PC pulls → Break the GitHub link (zip first) → every other repo untouched → New Lab project
  MOSS (Business).
- **Aaron's real Lab folder** still has `Development\Media\Music` from before; Catalyzer ignores it (not under
  Projects\). He's cleaning his folders up himself.

## Earlier — 2026-11-30 (2): OneDrive is the truth, GitHub only publishes (Catalyzer 1.13.0, principles 8.2.0)
- **Aaron's decision (live chat, 11:09–11:13):** OneDrive holds every repo (its bundle) and is the source of truth;
  the local folder is where the work happens (a chat linked to the PC); GitHub is an edge case for sharing / showing
  off, and both at once must work. Cards: LAB, SOURCE, GIT window, GITHUB only when published. No `Development`
  level: category folders straight under the Lab.
- **Did:**
  - `Lab/Vault.cs`: the bundle as the `vault` git remote: `Attach` (URL = this PC's bundle path, re-set each run;
    tracks `vault/<branch>` when there's no other remote; writes the first bundle), `Push` (bundle, read back, track),
    `Get` (clone from OneDrive, remote renamed to vault), `Adopt` (ONEDRIVE FIRST for a GitHub repo), `List`, `.kind`
    (groups never offered by GET). **Guard:** `Backup` refuses when the bundle holds a head this repo lacks
    (`Missing`); before this, a stale PC's 30-minute backup could replace the other PC's newer bundle.
  - `Repo.cs`: `OnVault` / `Where` / `Others`; the same states said for OneDrive; PUSH routes to the vault, then
    GitHub for published ones; `--follow-tags`; `Tags`, `SinceTag`, `MakeTag` (annotated, never moves one).
  - Git window: CHECK ONEDRIVE, OneDrive wording, VERSIONS + MARK VERSION (`v` + the app's `<Version>`), PUBLISH TO
    GITHUB (no `-u` for vault repos), ONEDRIVE FIRST. Card: GIT button (Order 8), SOURCE for a code repo, FOLDER only
    when it isn't the Lab folder, LAB first (Order -5), card text ONEDRIVE / ONEDRIVE + GITHUB. Settings → THE VAULT:
    *In OneDrive, not on this PC* with GET. GitHub off by default for new software. Homes: `Media/Music`,
    `Media/Video`, `Media/Art` (`LabType.DefaultHome`). SDK API 6 (`GitState.OnVault`). `--snapshot` adds `catalyzer-git.png`.
- **Verified:** 127 tests (6 new in `VaultSyncTests`: tracking the bundle, two PCs sharing work through it, a stale
  PC refused by both PUSH and the backup with the other PC's work intact, versions in the bundle, ONEDRIVE FIRST
  pushing to both, homes). Snapshots looked at: cards (SOURCE · GIT · GITHUB · NEXUS) and the git window (VERSIONS).
  **Not tried by hand:** GET, ONEDRIVE FIRST and PUBLISH on real repos; the laptop.
- **Not touched:** Aaron's real Lab folder. It still has `The Lab\Development\Media\Music` on disk (the code never
  makes a Development level); Aaron moves it to `The Lab\Media\Music` himself, or asks.
- **Ready to test:** install 1.13.0 → Settings → The Lab → CHOOSE `[+] Me\The Lab` → a NEW PROJECT (Software, GitHub
  off) → commit → PUSH (the chip says SAVED TO ONEDRIVE) → on the laptop: Settings → The Lab → GET → commit, PUSH →
  back on the PC: CHECK ONEDRIVE → PULL ↓1. Then GIT → MARK VERSION.
- **Open (ask Aaron):** do code projects' docs stay in the repo (assumed yes); Sync on button only or also on open /
  close; adopt the 16 GitHub repos with ONEDRIVE FIRST now or one at a time; which GitHub repos stay published.

## Earlier — 2026-11-30: folders and projects (Catalyzer 1.12.0)
- **Built by the live chat** (with the link), from Aaron's talk this morning (Claude Doc "Voice chat handover", section
  2026-11-30): any folder is a container, a folder with a marker is a project, found by id not path.
  - `Lab/LabIndex.cs`: `LabIndex` (scan by marker; skips `_ . [+]` and links), `LabMarker` (`project.lab` in an
    own-repo project's Lab folder; never `catalyzer.json` there, groups would take it for a member), `LabMove`
    (checked rename, run-time re-check, log + undo + "leave it here" in `%LOCALAPPDATA%\Catalyzer\lab-moves.json`).
  - `HubWindow.LabFind.cs`: watcher + resolve after every board change: follows hand-moved folders (commits the new
    `lab`), LAB MISSING with LOCATE / FORGET, copies get their own id (asked), nesting sets `parent`, moved into
    another type's home asks for the type; type / parent changes offer the matching move.
  - Homes per type (`LabSettings.Homes`, Settings → The Lab → per type → home folder; `LabTypes.Home`): new Lab paths
    and group paths use it; repo names don't. `GroupRepo.FindGroups` now uses the index (groups under any home).
- **Verified:** 118 tests (26 new: index, skips, nesting, groups under any home, copies, bad markers, scan cap, homes,
  moves, refusals, an open file blocking a move on Windows, run-time re-check, undo, declines); snapshots render.
  **Not tried by hand:** the dialogs (move offer, copy, type-by-home), LOCATE, the watcher on the real Lab folder.
- **Not touched:** Aaron's real Lab folder; Settings → The Lab → Lab folder is still NOT SET on this PC, so none of
  this acts until he chooses it.
- **Ready to test:** choose `[+] Me\The Lab`; set Music's home to `Media/Music`; NEW PROJECT (Software, own repo)
  → drag its Lab folder somewhere else in Explorer → the card follows in seconds; change its type → the move offer;
  undo from the LAB chip.
- **Next build: ROADMAP chunk N** (R49 add a folder as a project, R50 app profiles, R51 app containers), agreed
  07:55. Ask Aaron the two open questions in R51 first (promote moves out or stays; album at filing time or later).
  Ideas from the live chat keep arriving in the Claude Doc "Voice chat handover"; its last two sections are current.

## Earlier — 2026-11-29 (9): the board is yours (Catalyzer 1.11.0)
- **Did:** no auto-scan (`Prefs.ScanRoots` false after the one-time import); `HubWindow.Import.cs` ("A fresh start",
  Settings → IMPORT, Add existing on a folder of repos); NEW PROJECT and clones add themselves (`Prefs.Extra`).
  ROADMAP chunk L (agents, pipelines). Snapshot `catalyzer-import.png` looked at.
- **Ready to test:** the fresh-start pick, then Settings → The Lab → sign in, CHOOSE `[+] Me\The Lab`, BACK UP NOW,
  MOSS (Business), a song (Music).

## Earlier — 2026-11-29 (8): OneDrive first, GitHub for code (Catalyzer 1.10.0)
- **Did:** GitHub only for code: `LabSettings.SoftwareOnGitHub` (default on) and `GitHubAllowed(type, code)`; NEW
  PROJECT shows *Also on GitHub* only for Software or projects with code; groups never go on GitHub. The phone's
  index (`index.json`, `lab.json`) as loose files in `The Lab\_Vault`. Principles 8.1.0.
- **Verified:** 95 tests.

## Earlier — 2026-11-29 (7): folders first (Catalyzer 1.9.0)
- **Did:** Aaron's "folders first" decision: the vault (`Lab/Vault.cs`: one bundle per project in `The Lab\_Vault`,
  verified then swapped in, monthly copies, loose doc copies, restore); GitHub opt-in (default off, existing repos
  untouched); Business / Hardware / Records one history each (kind `all`); Music `Years / Albums / Misc`; the
  new-files review (judging, INCLUDE / EXCLUDE / LATER, remembered; hand-made folders adopted); a README note in
  each Lab folder for OneDrive search; ideas inside groups can be parents. Made `OneDrive\[+] Me\The Lab`, pinned.
  Principles 8.0.0.
- **Verified:** 95 tests (vault backup / skip / monthly trim / docs / restore with every commit, branch and tag /
  damaged bundle; type-wide groups; adopting folders; own-repo Lab folders kept out; review); live: a group in the
  real OneDrive sandbox. The settings drawer renders without errors.
- **Ready to test:** Settings → The Lab → SIGN IN, CHOOSE `[+] Me\The Lab` (_Inbox, _Archive appear) → BACK UP NOW
  (every repo lands in `_Vault`) → NEW PROJECT → Business → MOSS → then Music → a song.

## Earlier — 2026-11-29 (6): settings and layout (Catalyzer 1.8.0)
- **Did:** Aaron's decisions: the Lab at `OneDrive\[+] Me\The Lab`; Records type; `_Inbox` and `_Archive`; Settings
  → The Lab → per type (group or own repo, group kind, starter folders, tracked patterns + APPLY to existing groups)
  and group sync (interval, at start, apps whose closing triggers it), kept in TheLab's lab.json; nothing over 100 MB
  committed (git drawer + group sync). Principles 7.4.0.
- **Verified:** 74 tests (settings round trip and junk, allowlist refresh keeping your lines, 101 MB file left out,
  Records). The settings editor itself wasn't seen rendered (below the snapshot's fold).
- **Ready to test:** rename the old Lab folder; make `[+] Me\The Lab`, Always keep on this device; Settings → The
  Lab → sign in, CHOOSE it (_Inbox and _Archive appear), CREATE the Lab repo; then a song and MOSS.

## Earlier — 2026-11-29 (5): chunk K (Catalyzer 1.7.0)
- **Did:** group repos (R29) with git reading straight from OneDrive (R30: git dir in `source\repos\.lab`, relative
  `.git` pointer, allowlist), group sync (start, 10 min, Bitwig closing), the Lab repo `TheLab` (R31), Retire or
  remove (R32), guardrails (R33), Lab layout by type (R28). Principles 7.3.0.
- **Verified:** 68 tests: groups, the allowlist, two-PC sync (behind, diverged, offline), attach, track files, the
  Lab repo, remove (standalone, group, member, refusals); live on this PC: a group in `OneDrive\[+] Me\The New
  Lab\_LabTest` and a real GitHub retire of a throwaway repo (`RETIRE--LabTest-…`, two, archived: Aaron can delete).
- **Ready to test:** install 1.7.0; sign in + CHOOSE the Lab folder; Settings → The Lab → THE LAB REPO → CREATE; NEW
  PROJECT → Music (in a group: 2026) → a song; open Bitwig there, save, close it: the GROUP chip says ✓; then MOSS.

## Earlier — 2026-11-29 (4): The Lab, Stage 1 (Catalyzer 1.6.0)
- **Did:** Catalyzer → The Lab migration, Stage 1 (ROADMAP chunk H). Project types and the Lab keys in
  `catalyzer.json` (`id`, `type`, `parent`, `lab`, `code`); OneDrive sign-in (MSAL, the Azure app "The Lab") and the
  Lab folder in Settings → The Lab and the welcome; NEW PROJECT rebuilt on `LabCreate` (types, inside-a-project, has
  code, Lab folder in OneDrive, private GitHub repo, `lab-*` topics); the LAB button (Nexus Explorer through SDK API 5
  folder openers, NexusPlugin 1.1.0) and the LAB chip (type, parent, Lab folder, new project inside). Principles
  7.2.0: `RETIRE--` (05 rule 13), every project in The Lab (07), two chats at once (04).
- **Verified:** `tests/Catalyzer.Tests` (44): rules, manifest edits, OneDrive paths, and whole NEW PROJECT runs (docs
  only, software, collection, failures that must make nothing, retries) against throwaway folders and bare repos.
  Snapshots of NEW PROJECT, Settings and the welcome looked at.
- **Ready to test:** install, Settings → The Lab → SIGN IN WITH MICROSOFT, CHOOSE `OneDrive\[+] Me\The New Lab`;
  then the cloud test (`$env:LAB_CLOUD_PATH="[+] Me/The New Lab"; dotnet test tests/Catalyzer.Tests --filter
  LabCloud`); then R22, MOSS.
- **Status doc for the live chat:** the Claude Doc "Lab Dev Status". Ideas from the live chat arrive in the Claude
  Doc "Voice chat handover"; its last section (group repos, the Lab repo, git reading OneDrive, clean up) became
  chunk K.
- **Gotcha:** the Lab folder's `[+]` is a wildcard to PowerShell: always `-LiteralPath` in scripts.

## Earlier — 2026-11-29 (3, docs only)
- **Agreed the next build: chunk H, Lab MVP1** (ROADMAP *Now*): R21 first-run setup (Lab folder, source folder,
  GitHub account), R12's MVP slice (NEW PROJECT also makes `<Lab>\<Project>\` + a LAB button), then R22: create
  the MOSS project as the acceptance test. Design docs stay in the repo; the Lab folder holds files.
- **The moss plan is in one Claude doc:** "Moss Oven – Automated Moss Lab" (has a *Start here* note; latest sections:
  sealed pods, cups are the product, end game automation, parts and sourcing, test design). It seeds MOSS.
- **Parked:** a server installer for folder sync without OneDrive.
- **No code changed.**
- **Next:** build R21 + R12 (MVP slice) with the link on; install at the end (it restarts Catalyzer; tell Aaron);
  then R22.

## Earlier — 2026-11-29 (docs only)
- **Direction decided: Catalyzer → The Lab.** One hub for every project type across GitHub (code) and a OneDrive
  Lab folder (files); Catalyzer becomes the repo / GitHub component. Written into README, SUMMARY, ROADMAP
  (*Direction* + chunk F: R11 types, R12 Lab folder, R13 backups, R14 focus mode, R15 files view, R16 rename;
  R3, R7, R8 and *Decided against* updated) and principles 7.1.0 (01 family table + principle 8).
- **Then (same day):** chunk G, the idea library: R17 orbs on shelves, R18 project ids and `@links` (no database;
  the files are the truth), R19 phone client straight to GitHub + OneDrive (no server of our own at first), R20
  the product test (build for Aaron, show a video, see if people ask). Direction gained "no setup tax" and "fun to
  be in"; R8 and *Decided against* aligned.
- **Aaron's NOTES checked** (2026-11-28 14:14 card chips overflow; 14:16 paste screenshots into notes + hex trace
  visuals): no conflict with The Lab, left as they are. For the screenshot note, the project's Lab folder (R12) is
  now a candidate home for pasted images, next to a local cache; discuss with Aaron before building, as he asked.
- **No code changed.** Nothing to test.
- **Next:** when Aaron picks The Lab up, start with R14 focus mode (small, and it serves the reason for all of this)
  or R11 + R12 together.

## Earlier — 2026-11-26 (2)
- **Did (Catalyzer 1.5.0, API 4, Link 1.1.0): Aaron's notes of 08:24 and 08:26.**
  - **Edit a note** in place (double-click, or right-click → Edit): keeps its stamp and check box, finds it by text if
    the file moved, backs up first; Esc cancels. Synced notes too (auto-sync pushes the edit).
  - **Card mood** (`BadgeState.Card`, API 4): LINKED → select tint; link RUNNING / git WORKING / INSTALLING / SYNCING
    → full energy (MAWP's busy damp: rise 2.2, settle 1.2; the two colours shift as a travelling wave, the brackets
    reach, a sheen sweeps); CONFLICT / INSTALL FAILED → red, DIVERGED → amber, breathing. Paced as status (`Pace.Pulse`:
    slow in ECO, still colour in STATIC).
  - **Card colours:** right-click → Card colours: primary + secondary from every theme's colours or a #hex, live
    preview (rest / working). `Prefs.CardColors`, not the repo.
  - Why MAWP TV is purple and MAWP Android blue: each repo's `catalyzer.json` sets `accent` (`#B26BFF`, `#3AA8FF`).
- **Verified:** builds clean; snapshots looked at (linked cards tint). Not tried by hand: editing a note, the colours
  dialog, a working card's motion.
- **Ready to test:** link a repo and run something (card should come alive); double-click a note; right-click a card →
  Card colours.

## Earlier — 2026-11-26
- **Did (Catalyzer 1.4.0): visuals levels, for the RDP file server (6600H ran hot).**
  - `Visuals.cs`: FULL / BALANCED / ECO / STATIC, one level **on this PC** (default FULL) and one **over Remote
    Desktop** (default ECO; RDP renders WPF in software, so every frame and DropShadow is CPU). Settings → *Visuals*,
    plus *Hex floor* and *Reduce motion* (moved there). Prefs: `visualsLocal`, `visualsRemote`, `hexFloor`.
  - Every frame clock (`Cz.Tick`) is paced by the level (`Pace.Ambient / Pulse / Feedback`), stops when its owner is
    hidden or done, and wakes on demand: cards no longer tick at 60 fps at rest, LEDs only tick while pulsing.
  - Ambience (backdrop, reactor, LED pulses) stops while minimized, in the tray, locked or the RDP session is
    disconnected (`SystemEvents.SessionSwitch`).
  - Below FULL the theme's own backdrop (the Nexus plugin's, unthrottled) is swapped for Catalyzer's; ECO and STATIC
    drop glow (live: existing glow layers are cleared).
- **Principles 6.0.0:** new hard rule 05 #11, commit and push every piece of work straight away, in every project
  (04, 06, PROMPTS, template CLAUDE.md, this CLAUDE.md follow). Every other app needs the Update prompt.
- **Principles 6.1.0:** the wrap-up list (04 *Working with Aaron*, 06): 4+ features or fixes → one line each, `check:`
  on the risky ones.
- **Principles 7.0.0:** hard rule 05 #12, nothing personal or machine-specific in any repo (so repos can go
  public); temp data in `_devSpace/`. Catalyzer enforces it: `Repo` adds `_devSpace/` to every repo's
  `.git/info/exclude` and never lists or commits a `_devSpace` path (it was only flagged before).
- **Verified:** builds clean (Linux, `EnableWindowsTargeting`). **Not yet run on Windows or snapshotted.**
- **Ready to test:** on the server, Settings → Visuals shows *OVER REMOTE DESKTOP ◂ NOW*; compare CPU in Task
  Manager at FULL vs ECO.

## Previous session — 2026-11-25
- **Did (Catalyzer 1.3.1, principles 5.1.0):**
  - **1.3.1:** the git chip works with a remote that isn't called `origin` (Nexus's is `Nexus`): it uses the
    branch's tracked remote, else `origin`, else the only one; fetch is `--all`. It said NOT ON GITHUB before.
  - **Git on the card:** a GIT chip per card (PULL ↓n / PUSH ↑n / PUBLISH BRANCH / COMMIT n / DIVERGED / CONFLICT /
    ✓ IN STEP), click does the next step; the git drawer (incoming / outgoing commits, changed files with
    checkboxes and risk flags, message, COMMIT, COMMIT + PUSH); FETCH ALL in the header plus a quiet 15-minute
    fetch; a TO PULL stat. Odd states block the buttons and open Visual Studio on Git Changes (`View.GitWindow`),
    or bring an already-open Visual Studio to the front.
  - **One-click update:** the UPDATE chip when the repo's `<Version>` is newer than the running copy;
    `install.ps1` now builds first, then closes, installs on top and restarts, and restarts the old copy if a
    later step fails (`-Log`, `install.cmd`).
  - Notes sync now says "NOTES WAIT FOR n UNPUSHED COMMIT(S)" instead of the vague message.
  - **1.3.0 / principles 5.1.0: UPDATE on every app's card.** The install contract (build first, close, install on
    top, restart, `-Log`, exit 0 / 1, old copy back on failure) in 07 and the template `install.ps1`; `<Version>`
    bumped by every shipped change; 04: with the link off a chat ends with "Build and install: click UPDATE on the
    <App> card". `HubWindow.Apps`: the chip (UPDATE a → b / INSTALL / INSTALLING / ✓ INSTALLED / INSTALL FAILED),
    paths from `catalyzer.json` "app" or the template layout; old scripts without `-Log` still run, output captured.
  - **1.2.1: close to the tray** by default (X hides; tray right-click → Exit; one-time balloon hint; Run at
    Windows start goes to the tray; a Windows shutdown really quits). Setting: General → *Close to the tray*.
  - 1.1.0 (yesterday): principles 5.0.0, the notes rework, the cleanup.
- **Verified:** the app and Link / Helpers plugins build clean. `Repo` passed 31 scenarios against real repos with a
  bare remote: in step, behind clean / dirty / untracked-only, ahead, push while GitHub moved, diverged,
  mid-merge conflict, detached, index.lock, link busy, new branch publish, same-name branch on GitHub (refused),
  deleted-on-GitHub with and without unique commits, no remote, commit of exactly the ticked files with something
  else staged, `.env` and line-ending flags. **Not yet run on Windows or looked at.**
- **Ready to test:** double-click `tools\install.cmd` once (1.1.0 doesn't have the UPDATE chip yet). Then the GIT
  chip on Catalyzer's own card should say PUSH ↑3: click it. Open the git panel on a repo with changes; try
  Visual Studio from a card's right-click menu.

## Next
1. Aaron tests 1.6.0 + 1.7.0 together (*Last session* → Ready to test), then R22 MOSS.
2. Aaron, once: Settings → The Lab → SIGN IN WITH MICROSOFT, CHOOSE `OneDrive\[+] Me\The New Lab`. Then the cloud
   test, then R22 MOSS on the new layout. He tests 1.6.0 and chunk K together.
3. Stage 2 (chunk I): adoption, moving between groups with history, the parent README front door, importing the
   old idea folders.
0. Before Catalyzer goes public: scan its whole git history for rule 12 (IPs, emails, user paths, keys).
1. Aaron installs 1.2.0 (`tools\install.cmd`), pushes Catalyzer from its GIT chip, then the NOTES SYNC chip
   clears.
2. Snapshot and look at: the git drawer, the GIT chips, the header (FETCH ALL, UPDATE chip), the notes drawer.
3. Check that `/Command View.GitWindow` opens Git Changes in his Visual Studio (if it complains, the command name
   changes in `OpenVsGit`).
4. ROADMAP → *Now* (chunk A): the principles badge, then MAWP's docs to 5.0.0.
5. Helpers: add real `helpers` to the projects that have them (ask Aaron which).

## Bugs

## Known gaps
- A project whose branch was deleted on purpose still sits in its bundle, so the vault guard refuses every later
  push ("pull first"). Fix by hand for now: delete the branch's ref from the bundle by re-bundling (a FORGET BRANCH
  button is a small follow-up).
- OneDrive may still be downloading the other PC's newest bundle when you push: the push is refused until it lands
  (never lost), and CHECK ONEDRIVE a minute later shows PULL.
- Deleting a GitHub repo from The Lab needs `delete_repo`, which git's sign-in lacks (it opens the settings page).
- Moving a project between groups (with history) is Stage 2 (R23).
- A group (or a song inside one) moved by hand in Explorer loses its git link: its `.git` pointer is a relative path
  (Stage 2, R23). The Lab never offers to move those; own-repo Lab folders move freely.
- Group members aren't cards (by design); the GROUP chip lists the first 25, the folder has the rest.
- Editing a `catalyzer.json` that has `//` comments is refused (System.Text.Json would drop them); remove them first.
- NEW PROJECT's GitHub check uses the PC's git sign-in account; a repo under another account isn't seen.
- The LAB button can't open a Lab folder on a PC without the OneDrive app unless signed in (then OneDrive on the web).
- A helper's (or link request's) grandchildren started in its first milliseconds could escape the job (it's
  assigned right after start); in practice PowerShell takes far longer to start.
- The GitHub panel lists the repos the PC's git sign-in can see. A second account (StackView is under `Aetrocles`)
  shows only if that sign-in has access.
- The Nexus helper must not be a Catalyzer helper: installing Catalyzer would kill it mid-install. Through the link,
  install Catalyzer with `run.sh -s` (survive).
- The link runs whatever it's sent, as Aaron: the chat's rules are the guard, and the feed is the record.
- Plugin on/off and import need a restart (assemblies can't unload from the default context).
- Notes backups are read by a chat through the link only (`%LOCALAPPDATA%` isn't in the repo folder).
