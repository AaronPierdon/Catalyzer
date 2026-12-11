# The link — a hidden Windows terminal per project

**For Aaron:** click **LINK** on a project's card. That project now has a terminal on this PC that a chat (Claude)
can use: builds, git, installs, anything. There's no window: the terminal is hidden inside Atlas.
- **It stays linked** across restarts until you click again to unlink. Atlas starts with Windows, and linked
  cards relink by themselves.
- **Right-click the chip → Show the feed** to see every command and its output, live, with Cancel and Unlink.
- **Unlink, close Atlas, or a crash** stops everything the link started. The one exception is a *survive*
  request, used only to install Atlas itself.
- The chip reads **LINK** (off), **LINKED** (on) or **LINKED · RUNNING** (a command is running).

**For a chat:** read `.catalyzer/link/README.md` in the repo. Atlas writes it there. In short:
```bash
bash .catalyzer/link/run.sh --status
bash .catalyzer/link/run.sh 'dotnet build'
```

## How it works
- There's no network and no port. The channel is a mailbox folder inside the repo, `.catalyzer\link\`. Atlas makes
  it git-ignored by writing `.catalyzer\.gitignore` (`*`).
- A chat only reaches repos linked to it, so each chat reaches only its own project's terminal.
- A request is a PowerShell script dropped into `in\`. Atlas then:
  - moves it to `out\` and runs it hidden (`CreateNoWindow`) in the repo root, inside a kill-on-close job;
  - streams the output to `out\<id>.log` and writes the exit code to `out\<id>.done`;
  - runs requests one at a time. *Background* ones (`-b`) run beside the queue.
- **Guards:**
  - the default timeout is 15 min;
  - requests that were already waiting when the link came on are set aside, never run (so a repo can't arrive
    with a command in it);
  - `out\` keeps 3 days.
- `STATUS` says `ACTIVE`, refreshed every 15 s. When the link is off, it says `OFF`. A stale `ACTIVE` means
  Atlas isn't running.
- **Installing Atlas through its own link:** use `run.sh -s`. The request survives Atlas closing and keeps
  logging. The new Atlas relinks and `run.sh` sees the exit code.

## What it is not
- **Not a permission system.** The link runs what it's sent, as Aaron. The chat's own rules still decide what's
  allowed: the CLAUDE.md, the Atlas Development Principles, and asking before installs, deletes and force-pushes.
  The feed is how Aaron sees what happened.
- **Not for the Nexus helper.** Nexus keeps its own `_tools` helper until it adopts the link.
