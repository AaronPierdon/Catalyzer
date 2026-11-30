# SUMMARY — Catalyzer

What Catalyzer does for Aaron, in plain words. How it's built is in [ARCHITECTURE.md](ARCHITECTURE.md).

## Direction: The Lab
Catalyzer is becoming **The Lab** (ROADMAP → *Direction*): every kind of project, not only code, on one board, across
GitHub (documents, code, versions) and a OneDrive Lab folder (files of every type). Stage 1 is built (1.6.0, below:
*The Lab*); Stage 2 (adopting loose projects into a parent) is next.

## In one paragraph
Aaron builds several apps at once (Nexus, MAWP and its phone and TV siblings, utilities) across machines and chats.
Catalyzer is the one place they all live: every repo as a glass card with its git state, its notes and a hidden
terminal its Claude chat can use. New projects start here, already wired to GitHub, the principles and Claude. It
also carries the rulebook every app follows (`principles/`), so the hub and its rules ship together.

## Features
### The board
- **A card per repo** under the projects folder (`source\repos` by default; more folders, single projects and
  hidden ones in Settings). New repos appear by themselves.
- Each card shows the branch, CLEAN / n CHANGED / n TO PUSH / TO PULL, the last commit and 21 days of activity, plus
  buttons: FOLDER, GITHUB, CODE, VS, TERMINAL, NEXUS, and the project's own (from its `catalyzer.json`). Extras fold
  into a ⋯ menu.
- Search (Ctrl+F), rescan (F5), hide, move to front, and a right-click menu (copy path, edit catalyzer.json, card
  colours, refresh).
- **Card colours:** a primary and a secondary per card (right-click → Card colours; kept in Catalyzer's settings, not
  the repo). Default primary: `catalyzer.json`'s `accent`, else the theme's.
- **The card's mood:** linked → the card takes the select colour; the link, git, an install or a notes sync working
  → full energy, its two colours shift through each other (MAWP's busy look); a serious problem (a conflict, a
  diverged branch, a failed install) → the whole card goes red / amber. Everything else stays on the chips and text.

### The Lab 1.0 (2.0.0) — read this first; the sections below it are history
- **Spec:** `docs/design/LAB.md`. The Lab folder holds **Ideas, Projects, Products** (plus `_Inbox`, `_Archive`,
  `_Catalyzer`); choosing it makes those and nothing else.
- **Two tabs:** **LAB** (every project in `Projects\`) and **CODE** (every repo in the source folder), with ALL /
  IN THE LAB / NOT IN THE LAB.
- **Add to The Lab** (a repo card's right-click, or the git window): `Projects\Software\<Name>` with
  `_Catalyzer\catalyzer.json`, the repo's whole history as `_Catalyzer\<Name>.bundle` (its `vault` remote and
  upstream), doc copies; GitHub stays: each push saves to OneDrive, then GitHub. Lab repos sync by themselves:
  commits are pushed, clean pulls fast-forward, nothing is merged; a stale PC is refused, never overwrites.
- **Break the GitHub link** (the LAB chip's menu): a zip into `_Catalyzer\backups`, then the remote goes; GitHub's
  copy is left as it is.
- **New Lab project** (not code): its folder under `Projects\<category>`, starter folders, README / ROADMAP / NOTES.
  **New code project**: a repo in the source folder, with *Add to The Lab* as a switch.
- **The other PC:** Settings → The Lab → *In The Lab, not on this PC* → GET (or the card's chip).
- **Off since 2.0.0:** group repos and their sync, the backup of every repo, the Lab repo, the folder watcher and
  move offers, the import pick.

### The Lab (1.6.0)
- **Nine project types**, named for what the project makes: Software, Hardware, Literature, Art, Video, Music,
  Business, Organization, Collection (a bare container, e.g. the MAWP family).
- **Settings → The Lab** (and the welcome's step 3): **SIGN IN WITH MICROSOFT** (the browser opens once; after that
  it stays signed in) and **CHOOSE** the Lab folder, a folder inside OneDrive. It says whether the folder is kept on
  this device (right-click → Always keep on this device, so project folders made in the cloud land on the PC too).
- **NEW PROJECT** asks what it is (the type), a name, a line, what it sits **inside** (another project, or none),
  **Has code**, **Lab folder**, **On GitHub**, **Private**, and shows where the repo and the Lab folder will go. It
  checks everything first (name, folder, GitHub, the Lab), then makes the repo (documents only, or with code),
  commits, creates the private GitHub repo, pushes, tags it (`lab-<type>`, `lab-in-<parent>`), and makes the Lab
  folder in OneDrive with the type's starter folders (Hardware: Photos, CAD, Datasheets, Test logs, Parts). Not
  signed in? It makes the folder in the synced copy and OneDrive takes it up. A Lab problem never undoes the project.
- **LAB button** on each card with a Lab folder: opens it in Nexus Explorer (or File Explorer); if OneDrive hasn't
  brought it down yet, opens it in OneDrive on the web.
- **LAB chip** (type, and ↑ the parent): click to change the type, put the project inside another one or take it
  out, make its Lab folder, or start a new project inside it. The same lines are in the card's right-click menu, so
  existing repos (MAWP, Nexus...) can join The Lab. Each change commits `catalyzer.json` alone and pushes it.

### Group repos and clean up (1.7.0)
- **Group repos:** Music, Literature, Art and Video projects go **in a group** by default (Music: this year's), one
  folder each in OneDrive (`<Lab>/Music/2026/Song A`), with no repo of their own; NEW PROJECT lists the type's groups
  and makes a new one (year, album, genre, series... or Unsorted) when asked. Names can have spaces.
- **Git reads straight from OneDrive:** a group keeps only its documents and project files in git (music: the
  `.bwproject`, notes); audio stays in OneDrive. Its git folder lives beside the repos, never in OneDrive.
- **Group sync** commits and pushes by itself when Catalyzer starts (catching up after a crash), every 10 minutes and
  when Bitwig closes; a PC that was behind catches up without touching a file. The GROUP chip shows the count and the
  last sync (✓ 3M, SYNC ✗, ATTACH on a PC where it isn't set up yet); its menu syncs now, starts a new song here,
  *Track files…*, and lists the members (open, notes, retire or remove).
- **Retire or remove** (every card's menu, and each group member): one summary of everything that will happen, then
  one button. Retire (default) renames the repo `RETIRE--<name>` and archives it; Delete needs the typed name (and a
  GitHub permission git's sign-in doesn't have: it opens the repo's settings instead); the folder goes to the
  Recycle Bin, the Lab folder to OneDrive's recycle bin; unpushed work stops it; projects inside are taken out.
- **The Lab repo** (Settings → The Lab → CREATE): `TheLab`, private: the groups, settings that follow you to other
  PCs, and an index of every project for the phone; kept current by itself.
- **Guardrails:** NEW PROJECT warns at 50 repos of a type and wants a deliberate *Make it anyway* at 100; a group
  warns at 800 MB and goes red at 1 GB.

### Folders and projects (1.12.0)
- **Your folders, The Lab's projects.** Arrange the Lab folder however you like (`Software\`, `Businesses\`,
  `Media\Music\FL Studio\<song>`). Any folder is just a folder; a folder with a `project.lab` file in it is a
  project, and what's inside it is its stuff or its subprojects.
- **Move folders yourself:** inside the Lab folder, the card follows by itself (in a few seconds). Moved outside or
  deleted: the LAB chip says LAB MISSING; LOCATE browses to it, FORGET drops the link. Dragged into another
  project's folder, it becomes that project's subproject; dragged into another type's home, The Lab asks whether its
  type changes too. A copied project folder gets asked about and given its own id.
- **Or let The Lab move them:** change a project's type or parent and The Lab offers to move its Lab folder to match
  (to the type's home, or into the parent's folder). You see from → to first; LEAVE IT HERE is remembered; the LAB
  chip can undo the last move. Anything with a file open (FL Studio, Bitwig) stops the move and nothing changes.
- **Homes per type:** Settings → The Lab → per type → *Home folder* (e.g. Music → `Media/Music`). New projects of
  that type go there.

### The board is yours (1.11.0)
- The board no longer fills itself from `source\repos`. It shows the projects you picked, the ones made in The Lab
  (NEW PROJECT, clones) and your Lab groups. The first start of 1.11.0 asks once ("A fresh start": tick what
  belongs; only Catalyzer is ticked, it carries the LINK). Settings → Project folders → IMPORT asks again; a toggle
  brings back the old show-everything way. + → Add an existing folder adds one repo, or offers the pick for a folder
  of repos. Nothing on disk changes: a project left out is only off the board.

### Folders first: the vault (1.9.0)
- **The vault:** every project with history (code repos and groups) is backed up into `The Lab\_Vault\<Name>\` as
  ONE file, `<Name>.bundle` (its whole history, all branches and tags), refreshed when it changes (checked every 30
  minutes, after each group sync, and when a project is made), plus a copy per month (12 kept by default) and
  `docs\` with plain copies of its README, CLAUDE.md and docs to read or search anywhere. Restore without GitHub:
  `git clone <Name>.bundle`. Settings → The Lab → THE VAULT: on / off, months kept, BACK UP NOW, OPEN.
- **OneDrive first, GitHub second (1.10.0): GitHub is for code.** New Software projects go on GitHub by default
  (*Also on GitHub*, per project; Settings → THE VAULT can flip the default); other types show the switch only when
  they have code; Music, Business, Hardware, Records and the rest never touch GitHub (groups and the Lab repo are
  local + vault). Nothing already on GitHub changes.
- **OneDrive is the truth, GitHub only publishes (1.13.0).** A repo that isn't on GitHub pulls from and pushes to
  its own bundle (the `vault` remote): commit on the laptop, PUSH, and the PC's GIT chip says PULL ↓1 at its next
  check. PUSH is refused while OneDrive holds the other PC's newer work (pull first), and so is the automatic backup.
  Settings → The Lab → *In OneDrive, not on this PC* → GET puts a project on the laptop. The git window: PULL / PUSH
  (OneDrive), CHECK ONEDRIVE, VERSIONS (the last tags, commits since, MARK VERSION with the app's version filled in),
  PUBLISH TO GITHUB (the vault stays upstream; each push then goes to GitHub too), and ONEDRIVE FIRST for a repo on
  GitHub today. Cards: LAB · SOURCE · GIT · GITHUB (only when published). GitHub is off by default for new software.
- **For the phone:** `The Lab\_Vault\index.json` (every project) and `lab.json` (groups, settings) are kept as plain
  files in OneDrive.
- **Business, Hardware, Records: one history each**, a folder per project (`Business\MOSS`). An own-repo project's
  Lab folder in there is kept out of it. A folder you make by hand shows up as *new* ("make it a project?").
- **Music:** `Music\Years\2026`, `Music\Albums\<name>`, `Music\Misc`, a history each. Software stays flat.
- **New files:** after each sync, files that appeared in a project's folder are judged (include: notes, docs, small
  images, DAW project files; ask: unknown; never asked: audio, video, caches, the DAW's own folders, over 50 MB). The
  GROUP chip says *3 NEW*; *Review* lists them with INCLUDE / EXCLUDE / LATER. Answers are remembered.
- **Searchable notes:** each project's Lab folder gets a README.md (what it is, its type, its repo), so OneDrive's
  search finds "moss propagation" and shows the folder.
- An idea inside a group can be a parent (MOSS-Firmware inside MOSS).

### The Lab's settings and layout (1.8.0)
- **The Lab folder:** `OneDrive\[+] Me\The Lab` (Aaron's choice, set in Settings → The Lab), kept on the device. Its
  root: one folder per type (Software, Hardware, Literature, Art, Video, Music, Business, Organization, Records,
  Collection), plus **_Inbox** (drop anything, sort later) and **_Archive** (retired and frozen projects), made by The
  Lab.
- **Records** (a tenth type): a file cabinet of lists, JSON, text and logs in a plain repo AI can edit through GitHub;
  its backups and media go in its Lab folder. Zips are fine up to GitHub's limit: anything over 100 MB is never
  committed (the git drawer won't, group sync leaves it out and says so).
- **Settings → The Lab → Per type:** whether new projects go in a group or their own repo, the default group kind,
  the starter folders, and what git keeps in a group (e.g. add `*.als` for Ableton); **APPLY** updates existing
  groups and keeps your own tracked lines. **Group sync:** every 5 / 10 / 30 / 60 minutes or off, at start or not,
  and which apps closing trigger it (Bitwig by default; add Ableton, REAPER...). These live in TheLab's `lab.json`,
  so they follow you to other PCs.

### Starting and managing projects
- **First-run welcome:** pick the projects folder; GitHub works through the PC's existing git sign-in (nothing
  stored).
- **GitHub panel:** every repo on the account against this PC: CLONE what's missing, PUSH what's ahead, PUBLISH a
  local repo. Nothing is ever deleted.
- **NEW PROJECT:** see *The Lab* above; it ends with the Claude handoff (project instructions and a kickoff prompt,
  each with COPY), worded for projects with or without code.

### Git on the card
- A **GIT chip** on every card says where the repo stands against GitHub and what to do next, and clicking it does
  it: **PULL ↓n**, **PUSH ↑n**, **PUBLISH BRANCH**, **COMMIT n** (opens the git panel), or **✓ IN STEP** (click to
  check GitHub now). Its tip says when GitHub was last checked. Right-click: pull, push, git panel, check now,
  Visual Studio, GitHub.
- **Odd situations block the buttons** and send you to **Visual Studio's Git Changes window** (the solution opens
  on it; if Visual Studio already has it open, that window comes to the front): a conflict or a merge / rebase in
  progress, both sides moved (DIVERGED), a detached HEAD, a branch deleted on GitHub, git busy, or a chat running
  something through the link.
- **Safe by design:** pull only fast-forwards and never with uncommitted changes; push never forces, checks GitHub
  first and refuses if GitHub moved; a new branch is published only if GitHub has none by that name.
- **The git panel** (from the chip): what GitHub has that you don't and the other way round (commit by commit), the
  changed files with checkboxes (new files and flagged ones start unticked: possible secrets like `.env` or keys,
  files over 50 MB, `_devSpace` scratch, line-ending-only changes), a suggested message you can edit, **COMMIT**
  and **COMMIT + PUSH**. It commits exactly the ticked files.
- **FETCH ALL** in the header checks GitHub for every project and says what needs doing ("2 TO PULL · 1 TO
  PUSH"); it also happens quietly every 15 minutes. The header counts TO PULL and TO PUSH.

### Updating your apps
- Every app that follows the install contract (principles 07) gets a chip on its card: **UPDATE a → b** when its
  repo's version is newer than the installed exe, **INSTALL** when it isn't installed, nothing when they match.
  One click runs the app's own `tools\install.ps1` hidden: build, close the app, install on top, restart it. The chip
  pulses while it runs, then says ✓ INSTALLED or INSTALL FAILED (click: the log, in
  `%LOCALAPPDATA%\Catalyzer\installs\`). Right-click: install now, the log, the install folder.

### Updating Catalyzer
- When the Catalyzer repo holds a newer version than the one running, an **UPDATE** chip lights in the header.
  One click builds it, closes Catalyzer, installs on top and starts the new one, in about a minute. If the build
  fails, the running copy stays and the chip says so (click: the log; right-click: try again). Settings, links and
  notes backups always stay. `tools\install.cmd` does the same by double-click.

### Notes (Aaron's own)
- A **NOTES** chip on every card shows how many notes the repo's `docs/NOTES.md` holds; clicking it slides in the
  notes drawer.
- Type and press Enter: the note lands at the top, stamped with the date and time. RAW edits the whole file; EDITOR
  opens it in the editor; double-click a note (or right-click → Edit)
  to change it, synced or not (it keeps its stamp; auto-sync pushes the edit); right-click to copy or remove it.
- **SYNC** commits NOTES.md alone, brings in notes written elsewhere (phone, another PC) and pushes. It happens by
  itself a minute after the last edit (Settings can turn that off), and a SYNC ↑/↓ chip shows when the card is out
  of step.
- **WIPE + SYNC** clears the notes for a fresh slate once a chat has pulled them in, after a confirm, and syncs.
- **Backups:** every version Catalyzer sees is kept in `%LOCALAPPDATA%\Catalyzer\notes-cache\`, up to a size cap
  per project (Settings, 100 MB by default). A project's backups are deleted when it leaves the board. NOTES
  BACKUPS (in the drawer) opens the folder.

### Working with Claude
- **LINK:** one click gives a repo a hidden Windows terminal its chat can use for builds, git and installs. Every
  command shows in the card's feed. Links come back when Catalyzer starts (a setting).
- **Helpers:** a project's long-running scripts run hidden from its card, and stop when Catalyzer stops. A helper
  only starts by itself after Aaron has started it once.
- **`_devSpace` chip:** the scratch pad's size; a cleanup that lists old files first and sends them to the Recycle
  Bin.

### The window
- **X keeps Catalyzer in the tray** (it keeps checking GitHub); click the tray icon to open it, right-click → Exit
  Catalyzer to quit. A one-time hint says so. Settings → General → *Close to the tray* turns it off (then X quits, or
  asks when work is running: ask / stop all / keep in tray). Run at Windows start goes straight to the tray.
  Windows shutting down always really quits.
- Live themes (4 built in, plus Nexus through its plugin), reduce motion, visuals levels (FULL / BALANCED / ECO / STATIC, a separate one over Remote Desktop; ambience pauses when nobody can see it), a single instance.
- **Plugins:** switch on or off, import a .dll or .zip (Settings → Plugins).

## A typical session
1. Catalyzer starts with Windows into the tray; open it from the tray or the Start menu.
2. Glance at the board: what's changed, what's ahead, which notes are new.
3. Jot a note on a card, or start a NEW PROJECT and paste the handoff into Claude.
4. Click LINK on the card a chat is working in; watch its commands in the feed.

## Where its data lives
| What | Where |
|---|---|
| Settings | `%APPDATA%\Catalyzer\settings.json` |
| Plugin data | `%APPDATA%\Catalyzer\plugin-data\<id>\` |
| Log | `%LOCALAPPDATA%\Catalyzer\log.txt` |
| Notes backups | `%LOCALAPPDATA%\Catalyzer\notes-cache\<project>\` |
| Update log | `%LOCALAPPDATA%\Catalyzer\update.log` |
| Install | `%LOCALAPPDATA%\Programs\Catalyzer` (Apps & Features entry; `tools\uninstall.ps1`) |
| OneDrive sign-in | `%LOCALAPPDATA%\Catalyzer\msal.cache` (encrypted for your Windows account; Settings → The Lab → SIGN OUT clears it) |

In a repo it only writes `docs/NOTES.md` (from the notes drawer), `.catalyzer/` (the link mailbox, git-ignored) and,
for NEW PROJECT, the new folder. It never deletes a repo, locally or on GitHub.

## Works with
- **GitHub:** clone, pull, push, publish, notes sync, topics, through the PC's git sign-in.
- **OneDrive:** Lab folders, through Microsoft Graph with your Microsoft sign-in (files you own only).
- **Visual Studio** (Community is fine): everything git that isn't a safe one-click case.
- **Nexus:** the live Nexus look and the NEXUS button, through NexusPlugin. Catalyzer runs fine without it.
- **Claude chats:** through the repo folder: the link mailbox, `docs/NOTES.md` and the principles.
