# HANDOFF — Catalyzer

The baton between chats, and Claude's working list. Short and current: each chat rewrites *Last session* and keeps
the lists true. History is in git, not here.

## Last session — 2026-11-30 (5): the 1.x Lab removed (Catalyzer 2.0.3)
- **Aaron asked:** quality checks and clean-up of everything left over from the day's design back-and-forth.
- **Removed** (the spec's sanity check said *remove*; ROADMAP → Decided against has the why): `HubWindow.Groups.cs`,
  `HubWindow.LabFind.cs`, `HubWindow.Import.cs`, `Lab/GroupRepo.cs`, `Lab/LabRepo.cs`, `Lab/LabIndex.cs`,
  `Lab/LabRemove.cs`; the old LAB chip, type / parent pickers, move offers and per-type settings (`HubWindow.Lab.cs`);
  `LabFolder` and the parent / Lab-folder / topics parts of `LabCreate`; `LabSettings` down to one setting; group,
  home, allowlist, guardrail and topic helpers in `LabTypes`; the Collection type; `LabManifest.Facts` and the
  `parent` / `lab` / `group` keys; unused OneDrive write calls; `Vault`'s `_Vault`-style wrappers (`Root`, `Backup`,
  `BundleOf`, `Attach`, `Adopt`, `List`); prefs `ScanRoots`, `BoardImportDone`; the card menu's *Retire or remove*
  (it deleted clones and Lab folders; Scrap, R53, replaces it).
- **Changed:** New code project is just a repo (name, one line, GitHub, *Add to The Lab*); "+ → Add an existing
  folder" on a folder of repos makes it a source folder; the no-remote git message points to Add to The Lab; the
  welcome's line; SUMMARY, ARCHITECTURE, MANIFEST and ROADMAP describe only what exists (new chunk O = the spec's
  Later list, R52 Unsorted sorter first).
- **Verified:** the whole solution builds; 54 tests (the old-model tests went with their code; 10 Lab and 6 sync tests
  cover what's left); snapshots looked at.
- **Kept on purpose:** the link, notes, helpers, git chip and window, UPDATE / INSTALL, GitHub panel (clone, push,
  publish), visuals, plugins, SDK (add-only: API 6 unchanged).

## Earlier — 2026-11-30: The Lab 1.0 (2.0.0 – 2.0.2, principles 9.0.0 – 9.0.2)
- Spec frozen with Aaron (Claude Doc "Catalyzer spec: idea → project → product"; contract `docs/design/LAB.md`).
- Built: the LAB / CODE tabs, Add to The Lab (history bundle in `_Catalyzer`, `vault` upstream, GitHub kept), the
  stale-PC guard, AutoSync, Break the GitHub link + zip, GET, New Lab project, flat categories mirrored into
  Products and `_Scrapped`, `[+]` folders skipped, `_Scrapped` size and clean-up hint. Chats push a Lab repo with
  `git push origin HEAD` (9.0.2).
- **Aaron's test so far:** MAWP added to The Lab (ONEDRIVE + GITHUB, IN STEP), his old files copied in.

## Next
1. Aaron finishes migrating and cleaning his folders; he jots friction in NOTES instead of solving it.
2. The rest of the acceptance test when he's ready: a laptop GET → commit → push → the PC pulls; Break the GitHub
   link on a small repo; New Lab project MOSS.
3. ROADMAP → *Now* → chunk O: R52 the Unsorted sorter first, then what Aaron picks.
4. Before Catalyzer goes public: scan its whole git history for rule 12 (IPs, emails, user paths, keys).

## Bugs

## Known gaps
- A Lab code project's folder moved or renamed by hand breaks its `vault` remote (the URL is this PC's path): add it
  to The Lab again, or wait for R54.
- A branch deleted on purpose still sits in the bundle, so the stale-PC guard refuses later pushes ("pull first").
  Re-bundle by hand for now (a FORGET BRANCH button is a small follow-up).
- OneDrive may still be downloading the other PC's newest bundle when you push: the push is refused until it lands
  (never lost), and CHECK ONEDRIVE a minute later shows PULL.
- A plain `git push` (a chat, Visual Studio) fails on a Lab repo: its upstream is the bundle. Chats push with
  `git push origin HEAD`; Catalyzer saves to OneDrive (principles 05 rule 11). Aaron pushes only from Catalyzer.
- Old 1.x keys in repos' `catalyzer.json` (`parent`, `lab`, `group`) and old Lab settings in prefs are ignored.
  Aaron's old Lab folders (`The Lab (Old)`, `The New Lab\_LabTest`, `Development\`) are his to clean up.
- Deleting a GitHub repo needs `delete_repo`, which git's sign-in lacks; retire or delete it on GitHub.
- Editing a `catalyzer.json` that has `//` comments is refused (System.Text.Json would drop them); remove them first.
- New code project's GitHub check uses the PC's git sign-in account; a repo under another account isn't seen.
- A helper's (or link request's) grandchildren started in its first milliseconds could escape the job (it's
  assigned right after start); in practice PowerShell takes far longer to start.
- The GitHub panel lists the repos the PC's git sign-in can see. A second account (StackView is under `Aetrocles`)
  shows only if that sign-in has access.
- The Nexus helper must not be a Catalyzer helper: installing Catalyzer would kill it mid-install. Through the link,
  install Catalyzer with `run.sh -s` (survive).
- The link runs whatever it's sent, as Aaron: the chat's rules are the guard, and the feed is the record.
- Plugin on/off and import need a restart (assemblies can't unload from the default context).
- Notes backups are read by a chat through the link only (`%LOCALAPPDATA%` isn't in the repo folder).
