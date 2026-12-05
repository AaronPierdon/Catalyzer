# The Lab — spec (frozen 2026-11-30, Catalyzer 2.0.0; three homes 2.1.0)

The full spec, with Aaron's decisions and comments, is the Claude Doc **"Catalyzer spec: idea → project → product"**.
This file is the contract the code follows. New ideas go to its *Later* list (and ROADMAP), not into a build.

## What Catalyzer is
One app that takes Aaron's work from **idea to project to product**, across three homes (2.1.0), each a folder
chosen in Settings (stored OneDrive-relative, defaults next to The Lab):
- **The File Cabinet**: `Ideas\` (one .md per idea, flat), `Notes\` (one small .md per note), `Lists\` (shown, not
  edited yet).
- **The Lab**: every project of every type (below).
- **The Warehouse** (was the Media Cabinet): finished things, one folder per category (`Software\`, ...). Aaron's
  own names; Catalyzer shows it and never makes folders there.

The project folder in OneDrive is the source of truth; the local code folder is where work happens; GitHub is
optional, for publishing. Tabs: **FILE CABINET** [IDEAS NOTES LISTS] · **LAB** [ALL + a sub-tab per type; SOFTWARE
has EVERY REPO / IN THE LAB / NOT IN THE LAB] · **WAREHOUSE** [a sub-tab per folder].

## Layout
```text
<Lab>\Projects\<category>\<Project>\
      _Catalyzer\catalyzer.json      schema, id, name, type, description, created, git, repo (code)
      _Catalyzer\<Name>.bundle       the git history (code projects)
      _Catalyzer\docs\               read-only copies of the repo's docs
      _Catalyzer\backups\            zips (Break the GitHub link makes one first)
<Lab>\_Catalyzer        The Lab's own files
<Lab>\_Scrapped\<category>\   scrapped projects (same categories); clean-up suggested past 2% of the drive (min 1 GB)
source\repos\<repo>\     the code's working copy (never inside OneDrive)
```
Categories are flat, one folder each under Projects (and mirrored under `_Scrapped`): `Art Business Games Literature
Music Photography Software Video` (Aaron's list, 2.0.1), plus `Hardware Records Organization Life` when first used.
**Life** (2.9.0): your own life as one project (plans, journal, health, money), one per person: NEW PROJECT offers it
only while there's none. The three top folders may be marked by hand (`▤ Projects`, `⌬ Catalyzer`, `⌬ Scrapped`,
2.9.0): the marked one is used, and no plain one is made beside it (`LabV2.Top`).
Folders starting with `_`, `.` or a **folder mark** (principles 07: `⌬` app data, `↑` exports, `↓` imports,
`▤` drawer and library, `⧌` backups; Settings → FOLDER MARKS; a mark used before, and every earlier bracketed mark, stays skipped)
are never projects and never scanned (`Music\Bitwig\↓ Unsorted` is where
the DAWs drop new projects). Linking projects (a Business to its Hardware and Software) is metadata, never moves.

## Rules
1. Nothing enters The Lab on its own (Add to The Lab, New Lab project).
2. The project folder is the truth; its `_Catalyzer` folder holds marker, history, doc copies.
3. A `.git` folder is never inside OneDrive.
4. Never lose the other PC's work: a push or automatic save is refused while the bundle has commits this PC lacks.
5. Never merge or force on its own. 6. Never delete (scrapping moves a project to _Scrapped\<category>; only Aaron deletes). 7. One editable copy of every doc.
8. Nothing over 100 MB in git. 9. A summary first for anything that moves, renames or removes.

## Lab 1.0 = Catalyzer 2.0.0 (built)
Choosing the Lab folder makes only its top folders (2.1.0: Projects, _Catalyzer, _Scrapped) · CODE tab: every repo, filter ALL / IN THE LAB / NOT IN THE
LAB · Add to The Lab · sync for Lab repos (push = OneDrive then GitHub; check on open and every 15 min; automatic
push of commits and fast-forward pulls; 2.10.0: one SYNC, OneDrive the truth, GitHub folded in, clean merges) · Break the GitHub link + zip · New Lab project (not code) ·
LAB tab with plain cards.

## Ideas and notes (2.1.0)
Idea header: `schema, id, title, created, updated, category (exactly one, defined; unsorted until chosen), tags
(defined only), status (raw brewing project product retired), source (google-tasks catalyzer import), became`, and
`task` (the Google task id) when it came from Tasks. Note header: `schema, id, created, source, task`; the file is
named from its first line. Files are written atomically (`.part`, move, read back); a name clash adds the date and time
in square brackets (`Title [2026-12-01 1114].md`), never overwrites. Other files already in the folders are listed as they are. Categories and tags will live in
`<Lab>\_Catalyzer\taxonomy.json`.
**Scheduled backups** (2.6.0, Settings → Backups): writing (Ideas, Notes, Lists: weekly; 12 weeks, 3 years of months),
git history (each Lab code project's bundle: daily; 14 days, 8 weeks, 2 years), Lab projects (monthly; 6 months;
files over 100 MB left out, projects over 1 GB skipped and reported) and The Warehouse (off; monthly into a folder
Aaron picks). The first and last copy of every year are kept forever; unchanged sources get no new copy (except the
first of a year); empty ones none. Clean-up removes only Catalyzer's own copies by the rules, once CLEAN-UP is on.
**BACK UP** (Ideas, Notes, Lists): the whole folder, `⌬ Attachments` included, into one zip at
`<folder>\⧌ Backups\<Folder> yyyy-MM-dd HHmm.zip`, written as `.part`, opened again and checked (same files, same
sizes), then renamed; nothing is moved or deleted; archives never nest.
**Titles** (2.4.0): Aaron types into the Tasks widget's one box, so the task's title is the whole idea. Each imported
idea or note gets a short title (1–4 words, at most 30 characters, English, semi-formal, Title Case) from the **local
AI** (Ollama on this PC, 127.0.0.1, model in Settings → Local AI; header `title_by: ai`, `model:`), or a stand-in
from its first words when the AI is off (`title_by: auto`). The whole text is the body, word for word. **RETITLE**
(a checked backup first) does the same for earlier Tasks items, moving the old title into the body; ids never
change. Imports from Aaron's own files keep their titles.
**Google Tasks** is only an entry point: Aaron picks one list for ideas and one for notes (asked after sign-in, or on
the first FROM GOOGLE TASKS; locked in by the list's id; a rename in Tasks is announced and kept, a deleted list
stops the import and asks again; two different lists); FROM GOOGLE TASKS saves
each open task, reads the file back, then marks the task done. A task whose id is already in a file is only marked
done (no duplicates after a crash); anything that fails stays open in Tasks.

## Later
**The Unsorted sorter** (any `↓ Unsorted`: scan, a slide-out list with checkboxes, a category dropdown with Add
new, APPLY with a summary; year / album / own categories; removing a category asks twice; optional Windows
notification; a setting for other users) · Distinct animated cards per type · Make an idea a project · Release into The Warehouse · a git browser ·
the Inbox (Google Tasks triage to the downloader, ideas, notes) · My Media.xlsx retires into MAWP's database ·
Lists as .md / .csv with a viewer, and lists apps watch · List watchers (a Tasks list into one ListName.md / .csv, R62) · Windows indexing of the .md files · type templates · the phone app · agents · the story writer.
