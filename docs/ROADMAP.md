# ROADMAP — Catalyzer

Where Catalyzer is going: ideas Aaron and Claude agreed are good, with the decisions made so far. Raw ideas start in
Aaron's NOTES and land here once agreed. Objectives are grouped into chunks; each chunk ships on its own. When a
chunk ships, its objectives leave this file (SUMMARY and ARCHITECTURE describe what's built). IDs are never reused.

## Direction — The Lab (decided 2026-11-29)
Catalyzer is refactored into **The Lab**: Aaron's one interface for every project, so he stops juggling clunky apps.
- **Every project type:** software, music, story / book, video, physical (e.g. the moss oven), business.
- **Two backends:**
  - **GitHub** for code, text and version control. Repos stay in `source\repos`, **never inside OneDrive** (OneDrive
    syncing `.git` locks files, makes conflicted copies and corrupts repos).
  - **A OneDrive Lab folder** for files of every type: media, music projects, photos, renders, designs, CAD, and
    zip backups of source.
- **Catalyzer is a component inside The Lab:** the part that manages repos, git and GitHub (what it does today).
- **Focus first:** The Lab helps Aaron work on a few projects at a time, not track everything at once.
- **No setup tax:** starting work on an idea must cost one click. Building folders, assets and tools by hand used to
  eat the energy before the idea was ever touched; The Lab does that part.
- **A place that's fun to be in:** a wizard's library of glowing ideas, not a list (chunk G).

## Now
### H — Lab MVP1 (agreed 2026-11-29: next build, about an hour or two, works for Aaron's setup)
The smallest step that makes Catalyzer a place to start any project. The test that it works: **create the MOSS
project** (moss propagation, seeded from the Claude doc "Moss Oven – Automated Moss Lab") and come away with a
clean entry point for its ideas, files and code.
- **R21 First-run setup**: Settings (and a first-run prompt) ask for three things: the **Lab folder** (where new
  project folders go; recommended a OneDrive folder so it's everywhere, default `OneDrive\The Lab`), the **source
  folder** (where code is built and run, default `source\repos`) and the **GitHub account**.
  - Decided: only Aaron's environment has to work for now.
  - Size: S
- **R12 The Lab folder** (from chunk F, pulled into this chunk): NEW PROJECT creates the repo in the source folder
  (as today) **and** `<Lab>\<Project>\` for files (photos, test logs, listings, designs); the card gets a **LAB**
  button that opens it.
  - Decided: design docs (ROADMAP, NOTES, HANDOFF, SUMMARY) stay **in the repo**, so they sync through GitHub and
    the notes drawer works as today. The Lab folder holds everything git shouldn't (big files, media, backups).
  - Open: whether a project with no code at all still gets a repo (simplest for MVP1: yes, docs-only repo).
- **R22 The MOSS project**: after R21 + R12 ship, create MOSS through NEW PROJECT and flesh out its skeleton from
  the Moss Oven doc (its "Start here" note says which sections are current). Then call it done.
- Parked (not MVP1): an installer that runs The Lab as a small server on the PC to keep folders in sync across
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

## Next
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
- **R11 Project types**: NEW PROJECT asks for a type (software / music / story / video / physical / business). Each
  type has its own template: which docs, which folders, which design files, its backup rule.
  - Decided: templates live with the principles (`principles/templates/<type>/`); software keeps today's template.
  - Size: M
- **R12 The Lab folder** (MVP1 slice moved to chunk H; the rest stays here): NEW PROJECT also creates the project's folder in the OneDrive Lab, and the card gets a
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
- A shared helper queue with MAWP's helper (`_Helpers`) — scrapped by Aaron; the link replaced it — 2026-11-22
- Automating the Claude desktop app through `claude://` links — they only prefill prompts and always ask before
  using a folder; scheduled tasks (Morning brief) do the job — 2026-11-23
- Being a code editor or a git client — Catalyzer launches the real ones and shows state — 2026-11-22
- A custom backend database or file sync — GitHub (code) and the OneDrive Lab folder (files) are the backends;
  The Lab uses them, it never syncs files itself. A database may only ever be a cache rebuilt from the files
  (R18) — 2026-11-22, updated 2026-11-29
- Git repos inside OneDrive — OneDrive syncing `.git` corrupts repos; code lives in `source\repos`, the Lab folder
  gets zip backups — 2026-11-29
- A hard dependency on Nexus — Nexus only arrives through a plugin — 2026-11-22
- Notes as a shared to-do list (Inbox / Next up / Ideas / Bugs / Done, written by chats too) — NOTES is Aaron's
  alone; Claude's list is HANDOFF, agreed ideas are ROADMAP (principles 5.0.0) — 2026-11-24
- A separate TODO.md — it duplicates HANDOFF + ROADMAP + NOTES — 2026-11-24
- Conflict resolution, rebase, stash, branch management, force-push or history editing inside Catalyzer — those
  need judgment; Visual Studio's Git window does them — 2026-11-25
- VS Code as the hand-off for git — Aaron works in Visual Studio Community — 2026-11-25
