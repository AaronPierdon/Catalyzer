# ROADMAP — Catalyzer

Where Catalyzer is going: ideas Aaron and Claude agreed are good, with the decisions made so far. Raw ideas start in
Aaron's NOTES and land here once agreed. Objectives are grouped into chunks; each chunk ships on its own. When a
chunk ships, its objectives leave this file (SUMMARY and ARCHITECTURE describe what's built). IDs are never reused.

## Direction (spec frozen 2026-11-30: `docs/design/LAB.md`)
Catalyzer takes Aaron's work from **idea to project to product**. **Catalyzer Lab** is the home (Ideas, Projects,
Products in OneDrive); **Catalyzer Code** is the code toolkit. The project folder in OneDrive is the source of truth,
the local repo is where work happens, GitHub is only for publishing. Nothing enters The Lab on its own.
- **Focus first:** The Lab helps Aaron work on a few projects at a time, not track everything at once.
- **No setup tax:** starting work on an idea must cost one click; The Lab builds the folders and docs.
- **A place that's fun to be in:** cards that look like what they are (chunk O), a library of glowing ideas (chunk G).
- **The spec wins:** where an older chunk below disagrees with `docs/design/LAB.md`, the spec is right.

## Now
### O — The spec's Later list (after Aaron's test of 2.0.x), in the order Aaron picks
- **R52 The Unsorted sorter** (first): any `[+] Unsorted` folder (Bitwig and FL Studio save there; copy anything
  started elsewhere in). Scan, a slide-out list with checkboxes, a category dropdown with *Add new*, APPLY to move the
  ticked ones (summary first); year / album / your own categories; removing a category asks twice and steers its
  projects back to Unsorted or a year folder; optional Windows notification when something lands; a setting so other
  users can rename or switch off the Unsorted folders. Good details from the dropped chunk N (app profiles: key file
  pattern, settle after the app closes, never move while the app runs) feed it.
  - Size: M
- **R53 Scrap**: moves a project's whole folder to `_Scrapped\<category>` (summary first); deleting stays Aaron's,
  from Explorer with the folder selected and a "backed up?" warning. Size: S
- **R54 Follow a moved Lab folder**: re-point a repo's `vault` remote when its project folder moves (today it has to
  be added again). Needed before nesting families. Size: S
- **R55 Family links**: a Business linked to its Hardware and Software projects, the MAWP family grouped on the board;
  metadata only, nothing moves. Size: S
- **R56 Distinct cards per type**: circuit traces for code, typing characters and pencils for literature, waveforms
  for music; alive and informative without words. Size: L
- **R57 The idea library** (2.1.0 built the files, the IDEAS / NOTES tabs and Google Tasks import): categories and
  tags (`_Catalyzer\taxonomy.json`, editing the header from the app), batch import from `Notes & Ideas`, *Make it a
  project*. Size: M
- **R58 Release**: a project's outputs into `<The Warehouse>\<category>\<Name>\<version>`, linked both ways. Size: M
- **R60 Lists**: `Lists\` as .md / .csv, a viewer and simple editing in the LISTS tab, and lists apps watch (a
  downloader reads its list). Size: M
- **R63 Attachments** (Aaron, 2026-11-30): an idea or note stays one flat .md; its images and files go in
  `<folder>\_attachments\<id>\` (by id, so renames never break it) with a relative Markdown link added to the .md.
  Drag and drop onto a row or card, or a small upload button beside it; later from the phone app. A picture marker on
  rows that have some; moving or scrapping an idea takes its folder along. Never one folder per idea. Size: S
- **R62 List watchers** (Aaron, 2026-11-30): link a list file to a Google Tasks list (locked in by the list's id, the
  same rename / gone warnings as ideas and notes); each open task is added to that one file, read back, then marked
  done, never one file per task. `ListName.md`: a line (`- title`, its notes indented under it). `ListName.csv`:
  Aaron picks the column for the task's title and the column for its notes when he links it (other columns left
  empty; header kept; quoting done right). Same rules as ideas: atomic write, dedup by task id (a hidden id column
  or an HTML comment), failures stay open in Tasks; one Tasks list feeds one place only. Size: M
- **R61 Indexing**: make sure Windows Search indexes the File Cabinet's .md text (or Catalyzer's own index past a few
  thousand files). Size: S
- **R59 Git browser** in the Code tab (tree, git status colours, file history). Size: M
- Later still: lists to a standard data format (My Media.xlsx retires into MAWP's database), type templates (R11),
  the phone app (R19), agents (chunk L), the story writer.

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
### L — Agents and pipelines in The Lab (talked through 2026-11-29)
The ladder: chat → skills → agents → scheduled tasks → orchestrated pipelines. Build each rung only when the one
below is trusted. A project's CLAUDE.md is already an agent's briefing; the link is already the execution channel;
the Dev Status doc is already the report.
- **R37 The Nexus polisher agent**: given an app, snapshot every screen, check against the Nexus skills (nexus-ui,
  nexus-adopt), fix what's off, report with before / after shots. First experiment: one app, judge the output.
  - Size: M
- **R38 A reviewer agent**: fresh eyes on a change before install (logic, safety, docs updated).
  - Size: S
- **R39 Style bibles** (Literature): per story world, Aaron's voice and vibe, sample passages, characters, as a skill.
  Writing stays a conversation (AI drafts, Aaron paraphrases and steers). Later: a **continuity checker** agent
  across a series (timeline, characters), reading the project's folder.
  - Size: S
- **R40 Lab pipelines (the orchestrator)**: work streams as pipelines of agents per project type (e.g. nightly for
  every app: tests, polish pass, HANDOFF, a "needs you" list in the morning). The Lab is the dispatch board. Only
  after R37 and R38 have earned trust.
  - Size: L
- **R41 Claude Code on the PC** for software work (direct, not through the link), with the link kept for phone and
  voice sessions.
  - Size: S
- Music: Claude helps with theory, arrangement, MIDI for Bitwig, Bitwig controller scripts (JavaScript) and a
  session-buddy chat; sound generation and live playing need other tools.

### M — Markdown for everything, and out of OneNote (agreed 2026-11-30)
Decided: everything Aaron writes is Markdown (plain text: any app, any AI, git-friendly, provider-proof). Word only
for documents that must look a certain way for someone else. Excel stays (it makes data presentable); plain data
lists can be CSV. OneNote stays for now, until R44 backs it up as text.
- **R42 The Lab's Markdown editor (PC)**: a Nexus-styled editor in The Lab: live preview, headings, nested lists,
  checklists, tables, paste an image (saved as a file beside the note, linked in it), fun to use.
  - Size: M
- **R43 Edit Markdown on the phone** (part of R19): open a .md from the Lab folder through Graph, edit, save back;
  Graph's eTag (If-Match) refuses to overwrite a newer copy, so two devices never clobber each other.
  - Size: M
- **R44 OneNote, backed up as text, automatically**: Microsoft Graph's OneNote API (delegated Notes.Read, added to
  the Azure app "The Lab") reads every notebook, section and page; The Lab converts each page to Markdown (images
  saved beside it) into `<File Cabinet>\OneNote\<notebook>\<section>\<page>.md` (a folder Aaron picks), on a schedule. At worst, the raw text
  of everything is always there.
  - Size: M
- **R45 Move notebooks into The Lab**: from R44's export, pick notebooks / sections and turn them into Lab projects
  (story frameworks → Literature, business ideas → Business, learning → Records), with a summary to approve first.
  - Size: M
- **R46 Convert Word docs to Markdown**: a batch conversion keeping headings and nested lists (e.g. the life plan,
  old roadmaps); the .docx is kept beside it until Aaron deletes it.
  - Size: S
- **R47 COLD BACKUP**: a button that mirrors the Lab folder to a plugged-in drive (3-2-1: PC, OneDrive, cold drive)
  and a reminder when it's been too long; OneDrive syncs mistakes too, so it isn't a backup on its own.
  - Size: S
- Later, in the phone app: a notes widget.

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

### G — The idea library (now R57's look: the orbs are Lab ideas, .md files in `Ideas\`)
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
- The 1.x Lab (chunks F, H, I, J, K, N): group repos (Music Years / Albums / Misc, Business / Hardware / Records one
  history each), git reading straight from OneDrive, group sync, the `TheLab` repo, `_Vault`, `project.lab` markers
  with a folder watcher and move offers, per-type homes, "every project has a repo", GitHub topics `lab-*`, the
  board import pick — replaced by the spec (`docs/design/LAB.md`): a project is a folder with `_Catalyzer`, git only
  for code (or when asked), nothing enters on its own; removed from the code in 2.0.3 — 2026-11-30
- Retire-or-remove deleting a local clone or a Lab folder — the spec never deletes; Scrap (R53) moves to `_Scrapped`
  — 2026-11-30
- `_Inbox` and `_Archive` at the Lab's root — `[+] Unsorted` folders and `_Scrapped` do those jobs — 2026-11-30
- One repo per song (or per small content project) — a thousand repos in eight years; a song is a folder, git only
  when asked — 2026-11-29, updated 2026-11-30
- A shared helper queue with MAWP's helper (`_Helpers`) — scrapped by Aaron; the link replaced it — 2026-11-22
- Automating the Claude desktop app through `claude://` links — they only prefill prompts and always ask before
  using a folder; scheduled tasks (Morning brief) do the job — 2026-11-23
- Being a code editor or a git client — Catalyzer launches the real ones and shows state — 2026-11-22
- A custom backend database or file sync — the OneDrive Lab folder is the backend (files, and each code project's
  history as one bundle); The Lab uses OneDrive's sync, it never syncs files itself. A database may only ever be a
  cache rebuilt from the files (R18) — 2026-11-22, updated 2026-11-30
- A `.git` folder inside OneDrive — OneDrive syncing it corrupts repos; code lives in `source\repos`, its history
  goes to OneDrive as one bundle file — 2026-11-29, updated 2026-11-30
- A hard dependency on Nexus — Nexus only arrives through a plugin — 2026-11-22
- Notes as a shared to-do list (Inbox / Next up / Ideas / Bugs / Done, written by chats too) — NOTES is Aaron's
  alone; Claude's list is HANDOFF, agreed ideas are ROADMAP (principles 5.0.0) — 2026-11-24
- A separate TODO.md — it duplicates HANDOFF + ROADMAP + NOTES — 2026-11-24
- Conflict resolution, rebase, stash, branch management, force-push or history editing inside Catalyzer — those
  need judgment; Visual Studio's Git window does them — 2026-11-25
- VS Code as the hand-off for git — Aaron works in Visual Studio Community — 2026-11-25
