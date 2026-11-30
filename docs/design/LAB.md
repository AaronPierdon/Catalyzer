# The Lab — spec (frozen 2026-11-30, Catalyzer 2.0.0)

The full spec, with Aaron's decisions and comments, is the Claude Doc **"Catalyzer spec: idea → project → product"**.
This file is the contract the code follows. New ideas go to its *Later* list (and ROADMAP), not into a build.

## What Catalyzer is
One app that takes Aaron's work from **idea to project to product**. **Catalyzer Lab** is the home (ideas, every
project of every type, products). **Catalyzer Code** is the code toolkit (repo cards, git, the link, notes, helpers,
installs). The project folder in OneDrive is the source of truth; the local code folder is where work happens;
GitHub is optional, for publishing. The File Cabinet and the Media Cabinet are Aaron's own storage, not managed.

## Layout
```text
<Lab>\Ideas\            one .md per idea, one flat folder (year folders offered past ~1,000 over several years)
<Lab>\Projects\<category>\<Project>\
      _Catalyzer\catalyzer.json      schema, id, name, type, description, created, git, repo (code)
      _Catalyzer\<Name>.bundle       the git history (code projects)
      _Catalyzer\docs\               read-only copies of the repo's docs
      _Catalyzer\backups\            zips (Break the GitHub link makes one first)
<Lab>\Products\<category>\   releases (later); the same category folders as Projects
<Lab>\_Catalyzer        The Lab's own files
<Lab>\_Scrapped\<category>\   scrapped projects (same categories); clean-up suggested past 2% of the drive (min 1 GB)
source\repos\<repo>\     the code's working copy (never inside OneDrive)
```
Categories are flat, one folder each under Projects (and mirrored under Products): `Art Business Games Literature
Music Photography Software Video` (Aaron's list, 2.0.1), plus `Hardware Records Organization` when first used.
Folders starting with `_`, `.` or `[+]` are never projects and never scanned (`Music\Bitwig\[+] Unsorted` is where
the DAWs drop new projects). Linking projects (a Business to its Hardware and Software) is metadata, never moves.

## Rules
1. Nothing enters The Lab on its own (Add to The Lab, New Lab project).
2. The project folder is the truth; its `_Catalyzer` folder holds marker, history, doc copies.
3. A `.git` folder is never inside OneDrive.
4. Never lose the other PC's work: a push or automatic save is refused while the bundle has commits this PC lacks.
5. Never merge or force on its own. 6. Never delete (scrapping moves a project to _Scrapped\<category>; only Aaron deletes). 7. One editable copy of every doc.
8. Nothing over 100 MB in git. 9. A summary first for anything that moves, renames or removes.

## Lab 1.0 = Catalyzer 2.0.0 (built)
Choosing the Lab folder makes only the six top folders · CODE tab: every repo, filter ALL / IN THE LAB / NOT IN THE
LAB · Add to The Lab · sync for Lab repos (push = OneDrive then GitHub; check on open and every 15 min; automatic
push of commits and fast-forward pulls, never a merge) · Break the GitHub link + zip · New Lab project (not code) ·
LAB tab with plain cards.

## Ideas (after 2.0.0)
YAML header: `schema, id, title, created, updated, category (exactly one, defined; unsorted until chosen), tags
(defined only), status (raw brewing project product retired), source (google-tasks catalyzer import), became`.
Categories and tags in `<Lab>\_Catalyzer\taxonomy.json`. Google Tasks is only an entry point: an item is saved,
read back, then marked done there.

## Later
**The Unsorted sorter** (any `[+] Unsorted`: scan, a slide-out list with checkboxes, a category dropdown with Add
new, APPLY with a summary; year / album / own categories; removing a category asks twice; optional Windows
notification; a setting for other users) · Distinct animated cards per type · the idea library and Make it a project · Products and Release · a git browser ·
the Inbox (Google Tasks triage to the downloader, ideas, notes) · My Media.xlsx retires into MAWP's database ·
lists to a standard data format · type templates · the phone app · agents · the story writer.
