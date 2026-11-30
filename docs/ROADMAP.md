# ROADMAP — Catalyzer

Where Catalyzer is going: ideas Aaron and Claude agreed are good, with the decisions made so far. Raw ideas start in
Aaron's NOTES and land here once agreed. Objectives are grouped into chunks; each chunk ships on its own. When a
chunk ships, its objectives leave this file (SUMMARY and ARCHITECTURE describe what's built). IDs are never reused.

## Direction — The Lab (decided 2026-11-29)
Catalyzer is refactored into **The Lab**: Aaron's one interface for every project, so he stops juggling clunky apps.
- **Every project type:** software, music, story / book, video, physical (e.g. the moss oven), business.
- **Folders first (decided 2026-11-29 18:40):** Aaron thinks in folders, so The Lab does. Code in `source\repos`
  (local git), everything else in `OneDrive\[+] Me\The Lab` (one folder per type: Software flat, Music in
  Years / Albums / Misc, Business / Hardware / Records one history each with a folder per project). Every project's
  history is backed up as ONE git bundle in `The Lab\_Vault` (plus monthly copies and loose doc copies). **OneDrive
  first, GitHub second: GitHub is for code** (Software on by default, other types with code can opt in, everything
  else never). Repos already on GitHub stay as they are. Catalyzer is The Lab's software and git part.
- **OneDrive is the source of truth; GitHub is only for publishing (decided 2026-11-30, built in 1.13.0).** The
  vault's bundle is each repo's git remote (`vault`): PULL / PUSH between the PC and the laptop go through OneDrive
  alone. GitHub is the edge case: PUBLISH TO GITHUB to share or show off; the vault stays the upstream and each push
  goes to GitHub after it. New Software is no longer on GitHub by default. Aaron works with Claude in a chat linked
  to the PC (not Claude Code, not the cloud), so nothing needs GitHub to reach his code. Cards: LAB (the OneDrive
  folder: assets), SOURCE (the code on this PC), GIT (the git window: changes, push / pull, versions), GITHUB only
  when published. Category folders sit straight under the Lab: Software, Business... and Media/Music, Media/Video,
  Media/Art; no Development level.
- **The phone (R19) reads OneDrive:** `The Lab\_Vault\index.json` and `lab.json` are loose files listing every
  project, so the phone app needs only the same Microsoft sign-in (Graph), no git and no GitHub.
- **Two backends (before folders first; GitHub is now opt-in):**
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

## Now — The Lab 1.0 shipped in 2.0.0 (spec `docs/design/LAB.md`)
Next is the acceptance test with Aaron (HANDOFF), then the spec's *Later* list in the order Aaron picks. The chunks
below were written for the 1.x Lab; where they disagree with the spec, the spec wins.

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

### K — Lab Stage 1.5 (built in 1.7.0)
R28 layout by type, R29 group repos, R30 git reading OneDrive + group sync, R31 the Lab repo, R32 retire or remove,
R33 guardrails: built and tested (SUMMARY, ARCHITECTURE). Left: R22 MOSS (chunk H) on the new layout.
- Known limit: deleting a GitHub repo needs the `delete_repo` permission, which git's sign-in doesn't carry; Delete
  opens the repo's settings page instead. Retire works.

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
  - Decided (2026-11-30): no bulk import yet. Aaron adds projects one at a time and keeps the Lab folder clean; after
    about four exist and work, the rest can go automatically with Claude's help. FL Studio's loose `.flp` files get
    wrapped into one folder per song, and shared folders (`Audio`, `Backup`, `Assorted`) are asked about one by one.
  - Size: M
- **R48 NEW PROJECT picks the folder**: choose where the Lab folder goes, a container under the type's home (e.g.
  `Media/Music/FL Studio` next to `Media/Music/MyMusicApp`), not only the home itself. Today: make it, then drag the
  folder; the card follows (1.12.0).
  - Size: S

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

### N — Standard projects and app containers (agreed 2026-11-30)
Two ways a project enters The Lab. Builds on 1.12.0 (markers, found by id, logged moves) and the group repos.
- **R49 Add a folder as a project** (standard: one folder, one project): + → Add project → pick a folder in the Lab;
  The Lab writes or updates its `project.lab`, guesses the type from the home it's in (changeable), then a sanity
  check lists what's inside, all ticked as part of it; anything that looks like its own project (a marker, its own
  DAW file) is flagged: part of it, make it a subproject, or leave it out (leaving out only stops counting it).
  - Size: S
- **R50 App profiles**: reusable settings per app, not per container: app (exe or process name), key file pattern
  (newest wins), name from (key file / folder / ask), ignore patterns (auto-backups, temp), loose files (wrap, the
  strong default, or leave), layout (flat / year / album / genre / your own), watch (folder, process, both), full
  scan (off / hourly / daily), settle (app closed, else 2 min quiet), backup (git key files on app close; zip the
  whole folder monthly). Built in: Bitwig, FL Studio, Ableton; copy and edit, or make one for any app.
  - Decided: profiles live in TheLab's `lab.json` (they follow Aaron to other PCs).
  - Size: M
- **R51 App containers**: a folder whose `project.lab` says `kind: container` and `profile: <app>`; it is a group repo
  with a profile (no third concept). Its songs / files are **ideas**: a marker with `status: idea`, no docs, no card.
  Flow: the app saves into the container's `New` folder (set once as the app's default save location) → settle →
  name it from the key file, wrap loose files (only the key file and files with the same stem; never while the app
  runs; first wrap a dry run, check it opens) → file it once into its layout folder (`2026\`), logged with undo →
  git commits the key files → the card shows NEW n, a list by last opened, and KEEP / PROMOTE / CULL per idea.
  - Decided: an idea moves once, right after it settles, never later (the app's recent-files list breaks once); the
    card's OPEN (launch the app with the file) is the normal way back in. A flat layout never moves anything.
  - Decided: no alert per idea; at most a daily digest; culling to `_Archive` is only ever suggested.
  - Decided: the separate re-org tool is scrapped; re-sorting old files is R25's import, with an approval summary.
  - Open: promote moves the song out into a standard project folder, or keeps it in place and adds docs?
  - Open: album layout needs a choice at filing time (ask then, or file by year and drag into an album later?).
  - Replaces R26 (New Bitwig project: the card's NEW button opens the app in the container) and feeds R27, R34, R36.
  - Size: L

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
  saved beside it) into `The Lab\_Vault\OneNote\<notebook>\<section>\<page>.md`, on a schedule. At worst, the raw text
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
