# catalyzer.json — a project describes itself

Put a `catalyzer.json` in a project's root folder. Every key is optional, and comments and trailing commas are allowed. To start one for you, right-click a card and choose **Create catalyzer.json**.

```jsonc
{
  "name": "Nexus",                          // card title (default: the folder name)
  "description": "Holographic Windows shell suite",
  "github": "https://github.com/AaronPierdon/Nexus",   // default: read from the git remote
  "accent": "#1BF28C",                      // card colour (default: the theme accent)
  "glyph": "",                        // Segoe Fluent Icons character for the badge (default: initials)
  "solution": "Nexus.sln",                  // what the VS button opens (default: the first .sln / .slnx)
  "helpers": [                              // scripts Catalyzer keeps running for you, hidden (Helpers plugin)
    { "name": "Build agent", "run": "_tools\\agent.ps1", "auto": true, "restart": true }
  ],
  "actions": [                              // the project's own buttons
    { "label": "Build",   "glyph": "", "run": "build.cmd" },
    { "label": "Install", "run": "powershell.exe", "args": "-File _tools\\scripts\\install.ps1", "tip": "Install to this PC" }
  ]
}
```

## The Lab — what it is and where it sits
```jsonc
"id": "moss-hw",        // stable, unique on the board: a-z 0-9 and hyphens (never changes once set)
"type": "hardware",     // software | hardware | literature | art | video | music | business | organization | collection
"parent": "moss",       // the id of the project it sits inside (none = top level)
"group": "year",        // only on a group repo: what kind (year, album, genre, series, universe, channel, area, misc)
"lab": "Hardware/MOSS-HW", // its Lab folder, relative to the Lab root (Settings → The Lab): <Type>/<name>
"code": false           // has code: src/, tools/, ARCHITECTURE and the build buttons
```
- The Lab writes these: NEW PROJECT, and the LAB chip / the card's menu (type, parent, Lab folder). Each change
  rewrites the file atomically, keeps every other key, commits `catalyzer.json` alone and pushes it.
- Hand-written comments (`//`, `/* */`) don't survive such an edit, so The Lab refuses to edit a file that has
  them and says so. A file it can't read is never overwritten.
- `parent` can't make a loop (a project inside its own descendant). An unknown `type`, a malformed `id` or `parent`,
  or a `lab` value with a path in it is ignored.
- The repo is tagged on GitHub with `lab-<type>` and `lab-in-<parent>`; other topics are left alone.
- New Lab folders go in their type's **home** (Settings → The Lab → per type; default the type's label, e.g. set Music
  to `Media/Music`). A single folder name (1.6.0) still works.
- **Folders and projects (1.12.0, Aaron 2026-11-30).** The Lab folder's tree is Aaron's: any folder is a container;
  a folder holding a **marker** is a project, and everything under it is its assets or subprojects. Markers:
  `project.lab` (a small JSON file: `id`, `name`, `type`, `repo`) in the Lab folder of a project with its own repo,
  written by The Lab once the folder exists; a member's `catalyzer.json` inside a group. Not `catalyzer.json` for
  own-repo Lab folders: a group treats any sub-folder with one as a member. The Lab's own folders (`_x`, `.x`,
  `[+] x`) are never projects and never searched.
  - Projects are found **by id, not path**: move a Lab folder anywhere inside the Lab and the card follows (its `lab`
    key is rewritten and committed). Not found: the LAB chip says LAB MISSING (LOCATE / FORGET).
  - **Nesting is parentage:** a Lab folder inside another project's Lab folder sets `parent` to that project (the
    folder wins). A `parent` between folders that live apart is just a link.
  - Two folders with one id (a copy): The Lab asks, then gives the copy its own id (its `project.lab` is rewritten).
  - A type or parent change offers to move the Lab folder (to the parent's Lab folder, else the type's home); moved
    by hand into another type's home, it asks whether the type changes. Moves are logged in
    `%LOCALAPPDATA%\Catalyzer\lab-moves.json` with an undo on the LAB chip; "leave it here" is remembered there too.
  - Groups and their members don't move this way (their git folder points at them by a relative path): Stage 2, R23.
- **The Lab's settings** live in TheLab's `lab.json` → `settings`: `types.<type>` (`storage` group|repo, `kind`,
  `folders`, `tracked`), `homes.<type>` (a Lab path such as `Media/Music`) and `sync` (`minutes`, `atStart`, `apps`). A group's `.gitignore` has The Lab's part above
  the marker line and yours below it.
- **Kinds:** `year`, `album`, `genre`, `series`, `universe`, `channel`, `area`, `misc`, and `all` (one group for the
  whole type: Business, Hardware, Records). Paths: `Music/Years/2026`, `Music/Albums/<name>`, `Music/Misc`,
  `Business`. Repo names: `Music-2026`, `Music-Album-<name>`, `Music-Misc`, `Business`.
- **Group repos:** the group's own catalyzer.json (at its OneDrive folder's root) has `group`; each member is a
  sub-folder with its own catalyzer.json (`id`, `type`, `parent` = the group's id) and `notes.md`. The group's
  `.gitignore` is The Lab's allowlist (R30): add lines with the group chip's *Track files…*, or by hand.

## `app` — where an installable app lives (the UPDATE chip)
```jsonc
"app": {
  "exe": "%LOCALAPPDATA%\\Programs\\Nexus\\Nexus.exe",   // the installed exe (environment variables expand)
  "version": "src\\Nexus.App\\Nexus.App.csproj",           // the file whose <Version> is the repo's version
  "install": "tools\\install.ps1"                           // the script UPDATE runs hidden with -Log
}
```
Every key is optional; without them Catalyzer assumes the template layout: `%LOCALAPPDATA%\Programs\<folder>\<folder>.exe`,
`src\<folder>\<folder>.csproj` and `tools\install.ps1`. The card shows **UPDATE a → b** when the repo is newer than the
exe, **INSTALL** when the exe isn't there, and nothing when they match. The script should follow the install contract
(principles 07); one without `-Log` still runs, with its output captured to `%LOCALAPPDATA%\Catalyzer\installs\`.

How `actions` run:
- `run` is relative to the project folder when that file exists. Otherwise Catalyzer starts it as a command: an exe on PATH, a URL, or a document.
- The project folder is always the working directory.

Plugins can read any other key you add: `Project.Extra["yourKey"]` holds its raw text.

## `helpers` — scripts that run hidden (Helpers plugin)
Each helper is a long-running script the project wants alive while you work: a build agent, a watcher, a local
server. Its card shows a chip (**HELPERS 1/2**). Click the chip to start or stop each helper, or to open its log.

| key | | |
|---|---|---|
| `name` | required in practice | what the card and menus call it; unique within the project |
| `run` | required | a file in the project (`.ps1`, `.cmd` / `.bat`, `.py`, `.js`, `.exe`) or a command on PATH |
| `args` | optional | added after the script |
| `auto` | default `false` | start it when Catalyzer starts (once a session: if you stop it, it stays stopped) |
| `restart` | default `false` | if it fails (non-zero exit), start it again after 2 s; it gives up after 3 failures in a minute |

How they run:
- **Never a console window.** `.ps1` runs through `powershell -NoProfile -NonInteractive -ExecutionPolicy Bypass -File`,
  `.cmd` / `.bat` through `cmd /d /c`, `.py` through `python -u`, and `.js` through `node`. Everything starts hidden,
  with the project folder as the working directory. Input is closed, so a script that asks a question gets
  end-of-input instead of hanging.
- **Contained.** Every helper is in a Windows job object that kills its members when Catalyzer goes, whether it
  closes, crashes or is killed. Stopping a helper kills its whole process tree.
- **Logged.** Output goes to `%APPDATA%\Catalyzer\plugin-data\helpers\logs\<project>--<name>.log`, which rolls over at
  1 MB. Errors are marked `!`.
- The environment has `CATALYZER_HELPER=<name>` set, so a script can tell it's running under Catalyzer.
- **Closing Catalyzer while helpers run** asks: *Stop all & exit* or *Keep in tray*, with an option to remember the
  answer. You can change it later in Settings → General. From the tray you can open Catalyzer, stop one helper, stop
  them all, or exit, each in one click.
- **Not for the Nexus helper** (`Start Nexus helper.cmd`). It installs Catalyzer, and an install closes Catalyzer,
  which would take the helper down mid-install. Keep starting it from Windows Explorer.
