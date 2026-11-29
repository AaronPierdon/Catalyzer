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

## Now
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
- **R12 The Lab folder**: NEW PROJECT also creates the project's folder in the OneDrive Lab, and the card gets a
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

## Later
### D — The dev kit identity
- **R7 Devkit**: a home for the principles plus reusable assets (themes, controls, scripts, templates), with
  The Lab as its companion tool.
  - Decided: the app's name is **The Lab** (R16); naming the kit later is cheap, GitHub redirects old links.
  - Open: one repo (The Lab + principles + assets, as today) or two (a devkit repo, The Lab as an app in it);
    whether 08-ASSETS's shared assets move in.
  - Size: M

### E — More than one machine, more than one repo
- **R8 Cross-device Lab**: the same board on the laptop (maybe the phone later), GitHub and the OneDrive Lab folder
  as the backends, each PC running its own link.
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
  The Lab uses them, it never syncs files itself — 2026-11-22, updated 2026-11-29
- Git repos inside OneDrive — OneDrive syncing `.git` corrupts repos; code lives in `source\repos`, the Lab folder
  gets zip backups — 2026-11-29
- A hard dependency on Nexus — Nexus only arrives through a plugin — 2026-11-22
- Notes as a shared to-do list (Inbox / Next up / Ideas / Bugs / Done, written by chats too) — NOTES is Aaron's
  alone; Claude's list is HANDOFF, agreed ideas are ROADMAP (principles 5.0.0) — 2026-11-24
- A separate TODO.md — it duplicates HANDOFF + ROADMAP + NOTES — 2026-11-24
- Conflict resolution, rebase, stash, branch management, force-push or history editing inside Catalyzer — those
  need judgment; Visual Studio's Git window does them — 2026-11-25
- VS Code as the hand-off for git — Aaron works in Visual Studio Community — 2026-11-25
