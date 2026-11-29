# ROADMAP — Catalyzer

Where Catalyzer is going: ideas Aaron and Claude agreed are good, with the decisions made so far. Raw ideas start in
Aaron's NOTES and land here once agreed. Objectives are grouped into chunks; each chunk ships on its own. When a
chunk ships, its objectives leave this file (SUMMARY and ARCHITECTURE describe what's built). IDs are never reused.

## Direction — The Lab (decided 2026-11-29)
Catalyzer is refactored into **The Lab**: Aaron's one interface for every project, so he stops juggling clunky apps.
- **Every project type:** software, music, story / book, video, physical (e.g. the moss oven), business.
- **Two backends:**
  - **GitHub** for code, text and version control. Code repos stay in `source\repos`. **A git directory (`.git`) is
    never inside OneDrive** (OneDrive syncing `.git` locks files, makes conflicted copies and corrupts repos); a
    group repo's *files* may be, with its git directory in `source\repos\.lab` (R30).
  - **A OneDrive Lab folder** for files of every type: media, music projects, photos, renders, designs, CAD, and
    zip backups of source.
- **Catalyzer is a component inside The Lab:** the part that manages repos, git and GitHub (what it does today).
- **Focus first:** The Lab helps Aaron work on a few projects at a time, not track everything at once.
- **No setup tax:** starting work on an idea must cost one click. Building folders, assets and tools by hand used to
  eat the energy before the idea was ever touched; The Lab does that part.
- **A place that's fun to be in:** a wizard's library of glowing ideas, not a list (chunk G).

## Now
### H — Lab Stage 1 (Catalyzer → The Lab migration)
Built in 1.6.0: R21 setup (OneDrive sign-in + Lab folder in Settings and the welcome), R12's slice (NEW PROJECT makes
the Lab folder; LAB button), R11's types (nine, product words), the Lab keys (`id`, `type`, `parent`, `lab`,
`code`), type / parent changes from the LAB chip, GitHub topics. Design and decisions: ARCHITECTURE, MANIFEST.
- **R22 The MOSS project** (the acceptance test): install 1.6.0, sign in, choose the Lab folder, create MOSS
  (Business) through NEW PROJECT, then MOSS-Hardware and MOSS-Software inside it; flesh out MOSS's docs from the
  Claude doc "Moss Oven – Automated Moss Lab" (its *Start here* note says which sections are current). Then the
  chunk ships.
  - Decided: the Claude doc is brainstorming; the repo docs are the truth once MOSS exists.
  - Size: S
- Parked (not Stage 1): an installer that runs The Lab as a small server on the PC to keep folders in sync across
  devices when OneDrive isn't used — 2026-11-29.

### A — Every app on principles 5.0.0
- **R1 Principles badge**: each card shows its repo's `.catalyzer-principles` (or old `.nexus-principles`) against
  the current principles VERSION; behind = warn, with a tip that names the Update prompt.
  - Decided: a badge through the existing badge API; reads one file, no git.
  - Open: whether clicking it copies the Update prompt.
  - Size: S
- **R2 Convert the apps**: MAWP first (its doc plan is agreed: 19 docs → the five + `design/CONTRACT.md` and
  `design/RUNBOOK.md`), then Nexus and the rest, each in its own chat with "update to the latest principles".
  - Decided: the 5.0.0 and 5.1.0 changelogs are the recipe (5.1: the install contract and `<Version>`, which light
    the UPDATE chip); Aaron OKs deletions per repo. No app has `tools\install.ps1` yet, so no card shows UPDATE
    until its chat does this.
  - Size: M

### K — Lab Stage 1.5: group repos, the Lab repo, clean up (agreed 2026-11-29, next build)
From the voice handover ("Decided after MVP1 shipped"). The rule: **too many repos is the problem, not too many
projects in a repo.** Content projects (songs, books, art, videos) live as folders in **group repos**; git reads them
straight from OneDrive. Tested only on throwaway repos and `<Lab>/_LabTest`.
- **R28 Lab layout by type**: one project, one folder, under a type container: `<Lab>/<Type>/<project or group>/...`
  (`Hardware/MOSS-HW`, `Music/2026/Song A`). `lab` in catalyzer.json becomes a relative path; a single name still
  works.
  - Decided: 1.6.0 hasn't made real Lab folders yet (MOSS waits for this), so nothing moves.
  - Size: S
- **R29 Group repos**: a group is a project with `"group": "<kind>"` (music: year, album, genre; books and other
  content: series, universe, genre, year, area; every type: misc, an "Unsorted" bin). Its work tree is its OneDrive
  folder (`<Lab>/Music/2026`), its members are sub-folders with their own catalyzer.json (`parent` = the group's
  id), and its GitHub repo is `<Type>-<Group>` (private).
  - Decided: `parent` stays the logical tree (MOSS holds MOSS-HW, separate repos); a group is storage. Both are read
    from the manifests: no index is the truth.
  - Decided: NEW PROJECT for Music, Literature, Art, Video defaults to "in a group" (Music: this year's), with
    "its own repo" one click away; the others default to their own repo. It lists the type's groups + *new group*.
  - Decided: groups show as cards; members don't (a group chip lists them: "42 SONGS", open folder).
  - Size: L
- **R30 Git reads straight from OneDrive**: the group's git directory lives in `source\repos\.lab\<repo>.git`
  (never in OneDrive); the OneDrive folder holds only a one-line `.git` file with a *relative* path (works on any PC
  with the same layout under the profile). A `.gitignore` allowlist tracks only what belongs in git (music:
  `*.bwproject`, `*.md`, catalyzer.json; audio and Bitwig's own files stay OneDrive files); a file picker adds more.
  - **Group sync**: fetch → if GitHub is ahead, `reset --mixed` to it (OneDrive already brought the files; nothing on
    disk changes) → commit what differs → push. The work tree is the truth; a diverged history is kept as a local
    backup ref, never lost. Runs on start (catches up after a crash or a closed Catalyzer), every 10 minutes, and
    when Bitwig closes. Files OneDrive has locked mid-sync: retried, warned only if it keeps failing.
  - **Attach on another PC**: a group whose `.git` file points nowhere gets ATTACH: clone the GitHub repo into its git
    directory and `reset --mixed`.
  - Spike done 2026-11-29 on `_LabTest`: separate git dir, relative `.git` file through `[+]`, the allowlist, and the
    behind-PC `reset --mixed` all worked.
  - Size: L
- **R31 The Lab repo**: one small private repo, `TheLab` in source\repos: `lab.json` (groups per type, where their
  work trees are, Lab-wide settings that follow Aaron across PCs: Lab root, guardrails, allowlists) and `index.json`
  (every project's id, name, type, parent, group, folder, last changed: the phone's cache). Written and pushed by The
  Lab; never the truth for who belongs where (each project's own file is); REBUILD remakes it from the files.
  - Size: M
- **R32 Clean up and remove** (day one, must work): REMOVE on a project's menu opens one summary of everything that
  will go, approved first:
  - GitHub: **Retire** (default: rename `RETIRE--<name>`, then archive; reversible) · **Delete** (typed name; needs
    the GitHub delete permission, which git's sign-in usually lacks: then it opens the repo's settings page) · keep;
  - this PC: the local clone to the Recycle Bin (refused with unpushed or uncommitted work unless typed) · keep;
  - OneDrive: the Lab folder to OneDrive's recycle bin (~30 days) · keep;
  - a project in a group: Retire renames its folder `RETIRE--<name>`; Remove sends it to the recycle bin; both
    commit in the group (history keeps it);
  - children are listed, and are taken out of it (parent cleared) or the removal stops.
  - Size: M
- **R33 Guardrails**: repos per type (own repos + groups): a warning at 50, red at 100 with a deliberate override in
  NEW PROJECT; a group repo warns at 800 MB and goes red at 1 GB (suggests splitting, e.g. 2027a / 2027b).
  - Size: S
- Then **R22 MOSS** (chunk H) on the new layout.

## Next
### I — Lab Stage 2: adoption (agreed 2026-11-29)
- **R23 Adopt a loose project into a parent**: merge its repo into a subfolder of the parent's repo with full
  history (`git subtree`-style), rename the old repo `RETIRE--<name>` and archive it on GitHub (principles 05 rule
  13), merge its docs (a Claude chat's job), and tidy its Lab folder into the parent's (Graph move / rename).
  - Decided: always a summary of every move, rename and archive, approved in The Lab's own UI first; OneDrive
    deletes go to its recycle bin (~30 days); repos are never deleted.
  - Decided: today's default is separate repos linked by `parent` (Stage 1); merging is the opt-in.
  - Also here: moving a project between groups (a year to an album), a group changing kind, and a song graduating
    to its own repo, keeping history: the same repo-to-repo move.
  - Size: L
- **R24 The parent's README as a front door**: a Lab-made block between markers in a parent's README lists each child
  as a card linking to its repo (SVG banners and badges for the look: GitHub allows no CSS or JS); regenerated when
  children join or leave, the rest of the README untouched.
  - Size: M
- **R25 Import the existing idea folders**: the old Lab folder's business, story, art, music and software idea
  folders become Lab projects (or orbs, R17), with a summary to approve first. Then the Lab-root setting moves from
  "The New Lab" to the real one.
  - Size: M

### J — Music projects (on group repos, R29)
- **R26 New Bitwig project**: from a template or blank, makes the song folder in its group and opens Bitwig there
  (Bitwig saves new recordings into the song folder, so they stay OneDrive files).
  - Size: S
- **R27 Cull and clean**: list songs by last opened and status, archive the impulsive ones in a few clicks (R32).
  - Size: M
- **R34 Song metadata**: status (idea, sketch, in progress, mixing, released, archived), BPM, key, tags, in the
  song's own catalyzer.json; the index and the cull view read them.
  - Size: S
- **R35 Freeze a song**: for a finished or abandoned song: collect outside samples into the folder, bounce a stereo
  master and stems to WAV, record the plugins used in its notes, zip the folder to cold storage, mark it archived.
  - Size: M
- **R36 Idea inbox**: voice memos and phone recordings that become a song folder in one click.
  - Size: S
- Later, in a Business project: releases (distributor, cover art, dates).

### B — Notes from anywhere
- **R3 Notes from the phone**: "note this for <App>" in any chat lands a timestamped line in that repo's NOTES;
  Catalyzer shows it after the next fetch or SYNC.
  - Decided: the chat writes NOTES on Aaron's word only (PROMPTS → *Note this*); pull-on-open already brings it in.
  - Decided: a project with no app yet gets a Lab project (R12), with its own NOTES, instead of a shared "ideas" repo.
  - Size: S

### C — Card tools
- **R4 Claude Code button**: a card button that opens Claude Code in that repo (and its recent sessions), as an
  alternative to the chat + link.
  - Size: S
- **R6 Drag to reorder cards** (today: move to front, and `Order` in settings).
  - Size: S

### F — The Lab
- **R11 Type templates** (the types themselves shipped in 1.6.0): type-specific extra docs (e.g. Literature: characters,
  timeline) and each type's backup rule.
  - Size: M
- **R12 The Lab folder** (the NEW PROJECT slice and the LAB button shipped in 1.6.0; the rest stays here): NEW PROJECT also creates the project's folder in the OneDrive Lab, and the card gets a
  **LAB** button that opens it. Non-git projects (only a Lab folder with a `catalyzer.json` and NOTES) show as cards
  too, and The Lab scans the Lab folder like `source\repos`.
  - Decided: the Lab root is a setting (default: `OneDrive\The Lab`); never put a git repo inside it.
  - Size: M
- **R13 Backups per type**: each type's rule runs on a schedule, e.g. software: zip the source (without `.git`,
  build outputs and `_devSpace`) into its Lab folder weekly, keeping the last N.
  - Size: M
- **R14 Focus mode**: pin up to 3 active projects; every other card dims to PARKED (still searchable, still
  syncing notes). Parked is not dead.
  - Size: S
- **R15 Files view**: a card's drawer shows its Lab folder's files next to its git state, so one card answers
  "where is everything for this project".
  - Size: M
- **R16 The rename**: the app, window, install folder and Start menu entry become **The Lab**; Catalyzer is the
  repo / GitHub component inside it. Settings and plugins carry over.
  - Open: whether the GitHub repo is renamed too (GitHub redirects old links), and a new name for the "VM / lab chat"
    in principles 04 so the two don't clash.
  - Size: M

### G — The idea library
- **R17 The library of orbs**: every idea (including the existing folders of story, business, art and song ideas)
  sits on a shelf as a softly glowing orb. Pick one up and it becomes active and brightens; work on it and it grows
  more intricate and lit; put it back and it keeps everything done to it. Only a few orbs in hand at once (R14).
  In the starship look (01), energy dial applies.
  - Decided: an orb is a Lab project (R12); turning it into real work is one click (folders, notes, repo if code).
  - Open: how the existing idea folders are imported (one orb per file, or per folder).
  - Size: L
- **R18 Project IDs and links**: every project gets a stable unique id in its `catalyzer.json`. Notes and roadmap
  lines link to another project with a tag (`@moss-oven`). The Lab scans on start and builds the link web in memory;
  linked orbs share a hue and lean toward each other, and tapping a link shows the notes that connect them ("why").
  - Decided: the files are the truth; **no database** for this. If speed ever needs one, it's a cache rebuilt from
    the files, never the source.
  - Size: M
- **R19 The Lab on the phone**: a phone client for on-the-go notes and browsing the library. It talks straight to
  GitHub (notes, roadmaps, ids) and OneDrive (Lab files) through their APIs: **no server of our own** at first.
  - Decided: notes already sync through GitHub (Catalyzer's notes sync), so the phone mostly reads and writes those
    files.
  - Open: a server of our own (on the file server) only if needed later: running things on the PC from the phone
    (link, builds), live push between devices, heavy indexing.
  - Size: L
- **R20 Could it be a product?** Build it for Aaron first. Then post a short video of the library (orbs glowing and
  linking); if people keep asking where to get it, that's the signal to think about selling it. Polishing for
  strangers (installers, support, other setups) is a different job, only taken on by choice.
  - Size: S

## Later
### D — The dev kit identity
- **R7 Devkit**: a home for the principles plus reusable assets (themes, controls, scripts, templates), with
  The Lab as its companion tool.
  - Decided: the app's name is **The Lab** (R16); naming the kit later is cheap, GitHub redirects old links.
  - Open: one repo (The Lab + principles + assets, as today) or two (a devkit repo, The Lab as an app in it);
    whether 08-ASSETS's shared assets move in.
  - Size: M

### E — More than one machine, more than one repo
- **R8 Cross-device Lab**: the same board on the laptop, GitHub and the OneDrive Lab folder as the backends, each PC
  running its own link. The phone is R19.
  - Open: per-machine settings vs shared; how a card shows "not cloned here".
  - Size: L
- **R9 Project groups**: work on several repos as one (MAWP PC + Android + TV): a group card, linked together, the
  family's CONTRACT one click away.
  - Size: M
- **R10 Nexus integration**: Catalyzer as a Nexus developer utility, always standalone so Nexus reinstalls never
  touch it.
  - Size: M

## Decided against — don't bring back
- One repo per song (or per small content project) — a thousand repos in eight years; group repos instead —
  2026-11-29
- A shared helper queue with MAWP's helper (`_Helpers`) — scrapped by Aaron; the link replaced it — 2026-11-22
- Automating the Claude desktop app through `claude://` links — they only prefill prompts and always ask before
  using a folder; scheduled tasks (Morning brief) do the job — 2026-11-23
- Being a code editor or a git client — Catalyzer launches the real ones and shows state — 2026-11-22
- A custom backend database or file sync — GitHub (code) and the OneDrive Lab folder (files) are the backends;
  The Lab uses them, it never syncs files itself. A database may only ever be a cache rebuilt from the files
  (R18) — 2026-11-22, updated 2026-11-29
- A `.git` folder inside OneDrive — OneDrive syncing it corrupts repos; code lives in `source\repos`; a group repo
  keeps its git directory there too and only a one-line `.git` pointer file in OneDrive (R30) — 2026-11-29
- A hard dependency on Nexus — Nexus only arrives through a plugin — 2026-11-22
- Notes as a shared to-do list (Inbox / Next up / Ideas / Bugs / Done, written by chats too) — NOTES is Aaron's
  alone; Claude's list is HANDOFF, agreed ideas are ROADMAP (principles 5.0.0) — 2026-11-24
- A separate TODO.md — it duplicates HANDOFF + ROADMAP + NOTES — 2026-11-24
- Conflict resolution, rebase, stash, branch management, force-push or history editing inside Catalyzer — those
  need judgment; Visual Studio's Git window does them — 2026-11-25
- VS Code as the hand-off for git — Aaron works in Visual Studio Community — 2026-11-25
