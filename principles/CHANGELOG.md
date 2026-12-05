# Changelog

Newest first. Each entry says what changed and **what an app must do**.

## 9.7.0 — 2026-12-05
**One sync model** (05 rule 11): local only = commit; GitHub only = pull + push; in The Lab = OneDrive is the source
of truth and GitHub a mirror, whatever reaches GitHub first folded in. A chat fetches (`git fetch --all`) before
reading where a repo stands.

**What an app must do:** nothing in code. A chat follows the fetch-first step. Bump `.catalyzer-principles` to
`9.7.0` when next touched.

## 9.6.0 — 2026-12-03
**A Life category and marked Lab folders** (07): `Life` is a person's own life as one project (plans, journal,
health, money), at most one per person. The Lab's top folders may be marked by hand (`▤ Projects`, `⌬ Catalyzer`,
`⌬ Scrapped`); the marked one is The Lab's.

**What an app must do:** an app that finds The Lab's folders looks for a marked one first and never makes a plain
duplicate beside it. Bump `.catalyzer-principles` to `9.6.0` when next touched.

## 9.5.0 — 2026-12-01
**Backups on a rotation** (07): grandfather–father–son, yearlies forever, checked copies in `⧌ Backups`; clean-up
removes only an app's own copies, by the user's rules, once the user turns it on.

**What an app must do:** nothing unless it keeps backups; then follow 07. Bump `.catalyzer-principles` to `9.5.0`
when next touched.

## 9.4.0 — 2026-12-01
**Folder marks without brackets** (07, 09): `⌬` app data and attachments, `↑` exports, `↓` imports, `▤` drawer and
library folders, `⧌` backups. Explorer still sorts them above numbers and letters. Windows PowerShell 5 scripts that
name them are saved as UTF-8 with a BOM.

**What an app must do:** skip folders starting with the new marks (and keep skipping the old bracketed ones). Bump
`.catalyzer-principles` to `9.4.0` when next touched.

## 9.3.0 — 2026-12-01
**Naming** (new 09): file names are plain words (≤ 80 characters, ISO dates); links go by id (`[⌬] Attachments\<id>\`);
the symbol palette for marks; how it sits with the standards. **Everything is an asset** (01): Catalyzer grows into
an asset manager; the File Cabinet stays a separable module. **Say when an idea goes against the standards** (04).
`[⌬]` also covers app-managed content like attachments (07).

**What an app must do:** nothing in code. Link companions of a file by its id, never its name. Bump
`.catalyzer-principles` to `9.3.0` when next touched.

## 9.2.0 — 2026-12-01
**Folder marks** (07): `[▤]` drawer, `[→]` incoming, `[←]` leaving / exports, `[⏣]` archives and backups, `[⌬]` app
data / temp / dev space in personal storage; `_` stays inside repos and an app's own folders. Only for top-level and
key container folders. PowerShell scripts use `-LiteralPath` for marked paths; never emoji.

**What an app must do:** an app that scans folders skips marked ones (as it skips `_` and `.`); scripts that touch
marked paths use `-LiteralPath`. Bump `.catalyzer-principles` to `9.2.0` when next touched.

## 9.1.0 — 2026-11-30
**Three homes** (07): ideas and notes leave The Lab for The File Cabinet (`Ideas\`, `Notes\`, `Lists\`); Products
is gone, finished things go to The Warehouse (was the Media Cabinet). The Lab is Projects, `_Catalyzer` and
`_Scrapped`.

**What an app must do:** nothing in code. Don't write ideas or products into The Lab; the empty `Ideas` and
`Products` folders Catalyzer made before are Aaron's to delete. Bump `.catalyzer-principles` to `9.1.0` when next
touched.

## 9.0.3 — 2026-11-30
**Clean-up** (06, PROMPTS, templates): the push rule for Lab repos is in the template CLAUDE.md, PROMPTS and the
checklist; `templates/CLAUDE.docs.md` is gone (projects that aren't code are Lab folders, not repos).

**What an app must do:** nothing. A chat working in a repo that's in The Lab follows 05 rule 11 (`git push origin
HEAD`). Bump `.catalyzer-principles` to `9.0.3` when next touched.

## 9.0.2 — 2026-11-30
**Pushing a project in The Lab** (05 rule 11): a chat pushes with `git push origin HEAD` (GitHub, if the repo has it),
never a bare `git push`; Catalyzer saves to OneDrive itself. Catalyzer is Aaron's only front end for pushing.

**What an app must do:** nothing.

## 9.0.1 — 2026-11-30
**Flat categories** (07): no `Media` level; Games and Photography added; Products mirrors Projects' categories;
`[+]` folders (like `Music\Bitwig\[+] Unsorted`) are never projects.

**What an app must do:** nothing.

## 9.0.0 — 2026-11-30
**The Lab is Ideas, Projects and Products** (01, 04, 05 rule 11, 07; spec: Catalyzer `docs/design/LAB.md`). A Lab
project is a folder under `Projects\<category>` with `_Catalyzer\catalyzer.json`; its history, doc copies and zip
backups live in that `_Catalyzer` folder. Nothing enters The Lab on its own: *Add to The Lab* for a repo, *New Lab
project* for anything else. Group repos, `_Vault`, the `TheLab` repo and per-type homes at the Lab's root are gone.

**What an app must do:** nothing. Repos stay as they are until Aaron adds one. Bump `.catalyzer-principles` to
`9.0.0` when next touched.

## 8.2.0 — 2026-11-30
**OneDrive is the source of truth; GitHub is only for publishing** (01, 04, 05 rule 11, 07). The vault's bundle is a
real git remote (`vault`): a repo that isn't on GitHub pulls from and pushes to it, so the PC and the laptop share
work through OneDrive alone. A push is refused when the bundle has the other PC's newer work. New software projects
no longer go on GitHub by default. Category folders sit straight under the Lab (`Media/Music`, no `Development`).
"Push" in rule 11 means push to the project's upstream, vault or GitHub.

**What an app must do:** nothing. Repos on GitHub keep working as they are; *ONEDRIVE FIRST* in Catalyzer's git
window moves one over when Aaron wants. Bump `.catalyzer-principles` to `8.2.0` when next touched.

## 8.1.0 — 2026-11-29
**OneDrive first, GitHub second: GitHub is for code** (07). Software goes on GitHub by default; other projects only
when they have code; music, business, hardware ideas, records and the rest never. The phone reads The Lab through
OneDrive (`_Vault\index.json`).

**What an app must do:** nothing. Bump `.catalyzer-principles` to `8.1.0` when next touched.

## 8.0.0 — 2026-11-29
**Folders first** (07). Projects are folders; git history is local and backed up by The Lab's **vault**: one git
bundle per project in `OneDrive\[+] Me\The Lab\_Vault`, monthly copies, and loose copies of its docs. **GitHub is no
longer required**: it's an opt-in remote per project, for showing off and for cloud work. Business, Hardware and
Records are one history each (a folder per project); Music is Years / Albums / Misc; Software stays flat.

**What an app must do:** nothing to its files. Repos already on GitHub stay. New ones go on GitHub only when Aaron
wants them there. Bump `.catalyzer-principles` to `8.0.0` when next touched.

## 7.4.0 — 2026-11-29
**Records, the Lab root, and the 100 MB rule** (07): a Records type for file-cabinet repos; `_Inbox` and `_Archive` at
the Lab folder's root; nothing over 100 MB is ever committed (GitHub refuses it; it stays in the Lab folder).

**What an app must do:** nothing. Bump `.catalyzer-principles` to `7.4.0` when next touched.

## 7.3.0 — 2026-11-29
**Group repos, and the OneDrive rule made exact** (07). Content projects (songs, books, art, videos) live as folders
in group repos (a year, an album, a series, or Unsorted), not a repo each. The rule is now: **a `.git` folder is never
inside OneDrive**; a group repo's files may be (its git folder stays in `source\repos\.lab`, joined by a one-line
pointer). Lab folders sit under their type: `<Lab>/<Type>/<Project>`. Retiring is a menu item: Catalyzer 1.7.0's
*Retire or remove* (Retire = `RETIRE--` + archive, 05 rule 13).

**What an app must do:** nothing. Bump `.catalyzer-principles` to `7.3.0` when next touched.

## 7.2.0 — 2026-11-29
**Every project in The Lab, retiring, and two chats at once.**
- **Every project, not only apps** (07, new section): nine types; every project has a repo for its documents (code
  optional, `CLAUDE.docs.md` for projects without code); its other files go in its OneDrive Lab folder; where it
  sits is `type` + `parent` in `catalyzer.json`, never folders. Catalyzer 1.6.0 does all of this from NEW PROJECT
  and the LAB chip.
- **`RETIRE--<name>`** (05 rule 13, new): retired repos and branches are renamed, then archived, never deleted.
- **Two chats at once** (04, new section): a dev chat builds and keeps a `<App> Dev Status` Claude Doc current; a
  live chat talks with Aaron and reads it when asked.
- 05 rule 12: a public OAuth client id (an app registration, not a person) may ship in code.

**What an app must do:** nothing in its files. Retire with `RETIRE--` from now on. To place an existing app in The
Lab, use its card's LAB menu (type, parent); that writes `id`, `type` and `parent` into its `catalyzer.json` and
commits it. Bump `.catalyzer-principles` to `7.2.0` when next touched.

## 7.1.0 — 2026-11-29
**The Lab** (01 *The family*, principle 8). Catalyzer is being refactored into The Lab: one hub for every project,
code or not, across two backends: GitHub for code and versions, and a OneDrive Lab folder for files of every type.
Catalyzer becomes The Lab's repo / GitHub component. **Git repos never live inside OneDrive**: code stays in
`source\repos`; the Lab folder gets zip backups. (Plan: Catalyzer ROADMAP → *Direction*, chunk F.)

**What an app must do:** nothing yet. Keep the repo out of OneDrive. When The Lab ships Lab folders (R12), the app's
card gets a LAB button with no change in the repo. Bump `.catalyzer-principles` to `7.1.0` when next touched.

## 7.0.0 — 2026-11-26
**Nothing personal or machine-specific in the repo** (05 rule 12, new hard rule), so any repo can be made public.
No IPs, host names, phone numbers, emails, real names, account ids, local user paths or keys in code or config.
Real values go in `%APPDATA%\<App>\settings.json`, environment variables or user input. The repo ships placeholders.
Temp data goes in `_devSpace/`, which never reaches git: `.gitignore` lists it, and Catalyzer (1.4.0) adds it to
every repo's `.git/info/exclude` and never lists or commits it.

**What an app must do:**
1. Search the repo for IPs, emails, phone numbers, `C:\Users\`, host names and keys. Move each one out (settings,
   env var, `_devSpace`) and leave a placeholder.
2. Make sure `.gitignore` has `_devSpace/`.
3. Before making the repo public: scan the whole git history too, and tell Aaron what's in it.
4. Bump `.catalyzer-principles` to `7.0.0`.

## 6.1.0 — 2026-11-26
**The wrap-up list** (04 *Working with Aaron*, 06): when a chat delivers 4 or more features or fixes, its reply
lists them, one short line each, with `check:` (what to try or watch for) on the items that need it. Concise.

**What an app should do:** nothing in its files. Chats follow it from now on. Bump `.catalyzer-principles` to
`6.1.0` when next touched.

## 6.0.0 — 2026-11-26
**Commit and push every piece of work, every time** (05 rule 11, new hard rule). When a change works, the chat
commits it and pushes to GitHub through the link straight away, without asking. It doesn't wait for the end of the
chat. With the link off it asks for LINK. If it still can't commit, its reply opens with `NOT COMMITTED / NOT
PUSHED: <why>` and HANDOFF → *Next* starts with it. This replaces 04's "push before a chat ends". 06's
checklist, the project instructions (PROMPTS) and the template CLAUDE.md say the same.

**What an app must do:**
1. Commit and push anything left uncommitted now.
2. Add the template CLAUDE.md's line under *New chat* ("Every piece of work ends committed and pushed…") to the app's
   CLAUDE.md.
3. Re-paste PROMPTS → *Project instructions* into the app's Claude project if it has the old wording.
4. Bump `.catalyzer-principles` to `6.0.0`.

## 5.1.0 — 2026-11-25
**The install contract** (07): every C# / .NET app's `tools\install.ps1` builds first (a failed build leaves the
running app alone), then closes the app, installs on top, restarts it, takes `-Log`, exits 0 / 1, and brings the old
copy back if it fails after closing. Catalyzer shows **UPDATE a → b** on the card when the repo's `<Version>` is
newer than the installed exe (and **INSTALL** when it isn't installed), and one click runs the script hidden.

**Versions** (07): `<Version>` in the main `.csproj`, bumped by every change that ships (PATCH / MINOR / MAJOR).

**Shipping** (04): with the link off, a chat ends with "Build and install: click UPDATE on the <App> card".

**What an app should do** (when next touched):
1. Replace `tools\install.ps1` with the template's (set `$app`), or bring its own up to the contract.
2. Put `<Version>1.0.0</Version>` (or its real version) in the main `.csproj` if it has none.
3. If it isn't laid out like the template, add `"app": { "exe", "version", "install" }` to `catalyzer.json`.
4. Bump `.catalyzer-principles` to `5.1.0`.

## 5.0.0 — 2026-11-24
**Five docs, one owner each** (07). The standard set is now:
- `docs/NOTES.md` — **Aaron's alone.** Raw ideas, each one timestamped (`- 2026-11-24 14:57 — …`). Chats never edit
  it; they pull notes in when asked (PROMPTS → *Pull my notes in*), and Aaron wipes it with Catalyzer's
  **WIPE + SYNC**. Catalyzer backs up every version in `%LOCALAPPDATA%\Catalyzer\notes-cache\`.
- `docs/SUMMARY.md` — what the app does for a user and every feature: an informal functional spec. Replaces VISION
  and STATE → *What's live*.
- `docs/ARCHITECTURE.md` — the inventory and the reasons (stack, libraries, parts, main classes, flows, data,
  decisions). Absorbs GUIDE.
- `docs/HANDOFF.md` — *Last session*, *Next*, *Bugs*, *Known gaps*: the baton and Claude's working list. Short,
  rewritten each chat, no history log. Absorbs NOTES → *Next up* / *Bugs* and STATE → *Known gaps*.
- `docs/ROADMAP.md` — agreed ideas with their decisions, in chunks: *Now*, *Next*, *Later*, and *Decided against*
  (kept forever). Absorbs NOTES → *Ideas*, VISION → *Where it could go*, STATE → *Removed / decided against*, and
  every plan doc.

**Gone:** VISION, GUIDE, STATE, and plan / topic docs. **New:** `docs/design/` holds only live contracts (a protocol,
a runbook for live data, a file format, a plugin API). App families keep their contract at `docs/design/CONTRACT.md`.
CLAUDE.md is the project's instructions; the Claude project's instructions only point to it (PROMPTS).

**What an app must do** (in its next chat, as its own commit, listing what it deletes first):
1. Make SUMMARY, ARCHITECTURE, HANDOFF and ROADMAP from `templates/`, moving every true fact out of the old docs:
   VISION → SUMMARY + ROADMAP; GUIDE → ARCHITECTURE; STATE → SUMMARY / HANDOFF *Known gaps* / ROADMAP *Decided
   against*; old HANDOFF → keep only what's still true in *Last session* / *Next*; plan docs → ROADMAP chunks (built
   parts → ARCHITECTURE).
2. NOTES: Claude's items (*Next up*, *Bugs*, *Ideas*, *Done*) move to HANDOFF / ROADMAP or are dropped if done.
   Aaron's own notes stay, converted to the timestamped format under `## Notes` (use the date they carry, or the
   git date). Ask Aaron before dropping any of his words.
3. Keep only live contracts as `docs/design/*.md`; delete VISION, GUIDE, STATE and the finished plans.
4. Update CLAUDE.md's *New chat* steps to the template, and the Claude project's instructions to PROMPTS →
   *Project instructions*.
5. Bump `.catalyzer-principles` to `5.0.0`.

## 4.0.0 — 2026-11-23
**Spartan repos** (07). The repo layout is now a rule, not a suggestion:
- the root holds only README, CLAUDE, `catalyzer.json`, the marker, the solution and the git files;
- everything else goes in `src/`, `tests/`, `tools/`, `docs/` or `_devSpace/`;
- one solution;
- topic docs only for things that exist;
- retired code and plans are deleted (git remembers), not kept in `docs/history/`;
- prototypes live on `proto/` branches;
- big files stay out of git.

**New: `_devSpace/`**, the git-ignored scratch pad for experiments, one-off scripts and test data. It's cleaned at
milestones, only with Aaron's yes.

**New: app families** (07): one product across several repos (MAWP PC / Android / TV). One `docs/CONTRACT.md` in the
lead repo; a chat reads the other members only when it touches the contract; one Claude project and one Morning
brief for the family.

**What an app must do** (in its next chat, as its own commit, with Aaron's go-ahead before deleting anything):
1. Add `_devSpace/` to `.gitignore`.
2. Move root clutter into `tools/` or `docs/`, keeping the `.cmd` files Aaron double-clicks working. The code goes
   into `src/` if it sits at the root.
3. Sort `docs/`: plans → VISION / NOTES; finished plans and `docs/history/` → delete (list them first).
4. Sort scripts: the ones people run again → `tools/`; one-offs → `_devSpace/`.
5. Big files out of git. Untracked code that matters → commit it, or put it on a `proto/` branch.
6. For a family member: create or point to the family's `CONTRACT.md`.
7. Bump `.catalyzer-principles` to `4.0.0`.

## 3.2.0 — 2026-11-23
**Wiring an app to Catalyzer** (07): the once-per-app recipe:
- a GitHub repo and folder;
- a `catalyzer.json`;
- `tools\` scripts, each with a double-click `.cmd`;
- the docs;
- LINK, then the first build through it, then a push.

Also in 07: how to retire an old `_tools` queue helper. **New templates:** `templates/catalyzer.json`,
`templates/tools/` (`build` and `install`, as `.ps1` + `.cmd`). Link requests now run at below-normal priority (add
`-n` for normal).

**What an app should do** (when next touched):
- add `tools\build.ps1` and `install.ps1` if it doesn't have them;
- run them through the link;
- retire its queue helper once the link has worked;
- bump `.catalyzer-principles` to `3.2.0`.

## 3.1.0 — 2026-11-23
**A standard *Project instructions* block** (PROMPTS) for each app's Claude project. It's a few lines that point
to the repo and these principles, and it says: read CLAUDE.md, check the link, follow the principles, push at the end.

**What an app should do:** replace its Claude project's instructions with the block, filled in. Bump
`.catalyzer-principles` to `3.1.0`.

## 3.0.0 — 2026-11-23
**Catalyzer Development Principles.** The rulebook moved into the hub it serves. It was *Nexus Development
Principles* in its own repo; it's now the `principles/` folder of the Catalyzer repo, with the full history kept.
- **New home:** `repos\Catalyzer\principles` on the PC, github.com/AaronPierdon/Catalyzer/tree/main/principles on GitHub. The old repo
  only points here. Don't change it.
- **New marker:** apps record their version in `.catalyzer-principles`; `.nexus-principles` is the old name.
- **The look is the Catalyzer look** (02 → *Where the look comes from*). It was born in Nexus, and the palette is
  still called Nexus. This page is the source of truth; Nexus.Kit is today's WPF implementation, and Nexus follows
  these principles like any other app.
- **Every chat's second repo is now Catalyzer**, which holds both the hub and these principles.

**What an app must do** (in its next chat):
1. Rename `.nexus-principles` to `.catalyzer-principles`, containing `3.0.0`.
2. CLAUDE.md header → the template's: *Follows Catalyzer Development Principles*, with the new path and link.
3. Point any other links to the old repo (README, project instructions in Claude, Kickoff text) at the new home.
4. If it's behind 2.0.0 or 2.1.0, do those entries first.

## 2.1.0 — 2026-11-23
**Projects start in Catalyzer and wake up briefed.** Each app has a Claude project per computer, made in that
computer's desktop app from the repo folder, so every chat starts linked. A scheduled **Morning brief** inside the
project opens a fresh chat each morning (or on demand from the phone with Run now) that reads only the handover
files and git, never the whole codebase, then waits. New apps start from Catalyzer's **Kickoff** prompt. (04 *Setting
up a project in Claude*, PROMPTS → *Kickoff*, *Morning brief*.)

**What an app should do** (when next touched):
- Make sure its Claude project was created from the repo folder on the computer where it's built.
- Add the Morning brief as a scheduled task in that project, with a lighter model.
- Start HANDOFF → *Next* with one first move.
- Bump `.nexus-principles` to `2.1.0`.

## 2.0.0 — 2026-11-22
The principles now cover **how apps are developed**, not only how they look. Every app is built with Catalyzer in
mind and explains itself in its repo.
- **New required docs** (07):
  - `docs/NOTES.md`: the shared notepad for Aaron, Claude and Catalyzer's notes panel, with sections *Inbox*,
    *Next up*, *Ideas*, *Bugs* and *Done*;
  - `docs/VISION.md`: purpose, scope now and later, what it won't do;
  - `docs/ARCHITECTURE.md`: a one-screen map of the parts, libraries, feature sets and data flow;
  - `docs/GUIDE.md`: the "for dummies" tour, with main classes, key methods and `file:line` pointers.
- **BACKLOG.md is merged into NOTES.md** and retired.
- **Starter files** are in `templates/`.
- **Every chat works with two repos**, the app and these principles. It runs a *sync check* at start (04).
- A change updates the doc that describes it in the same commit (04, 06).
- **New:** 08-ASSETS, a direction for reusable assets (nothing required yet).
- **New prompts:** *Note this* and *New app*.

**What an app must do:**
1. Move `docs/BACKLOG.md` into `docs/NOTES.md`, using the sections in 07, and delete BACKLOG.md. Keep every item.
2. Add VISION, ARCHITECTURE and GUIDE from `templates/`, filled in from the actual code. Leave no placeholders.
3. Update CLAUDE.md to the template: the new-chat reading order, and *Build / install / run* through the link.
4. Make sure it has a GitHub repo and a `catalyzer.json`.
5. Bump `.nexus-principles` to `2.0.0`.

## 1.1.0 — 2026-11-22
**The Catalyzer link** replaces per-repo `_tools` queue helpers. Aaron clicks LINK on a project's card, and that
repo gets a hidden Windows terminal that its chat drives with `bash .catalyzer/link/run.sh '<PowerShell>'`. There's
one terminal per project, no console window, and every command shows in Catalyzer's feed. A linked chat edits the
PC copy directly and runs git, builds and installs through the link. (04 *Running things on the PC*, 04 *Starting a
chat* step 0, 05 rule 10, 07.)

**What an app must do** (in its next chat):
- CLAUDE.md → *Build / install / run*: start from the link (template in 07).
- Put build / install / snap in the repo's own `tools\` scripts, so a linked chat runs them with
  `run.sh -f tools/<x>.ps1`.
- Keep an old `_tools` helper only as a fallback, and say so in CLAUDE.md.
- Bump `.nexus-principles` to `1.1.0`.

## 1.0.0 — 2026-11-22
First version. It distils Nexus's VISION, DESIGN_GUIDELINES, WORKFLOW and CLAUDE.md, plus what we learned building
Catalyzer, into rules for every app.

**What an app must do:** adopt the principles (PROMPTS → *Adopt*):
- add `.nexus-principles` containing `1.0.0`;
- add the CLAUDE.md header;
- add the docs set;
- add `catalyzer.json`.

**Already conforming:**
- Catalyzer 0.1;
- Nexus (docs live in its own repo; it is the source of these principles).
