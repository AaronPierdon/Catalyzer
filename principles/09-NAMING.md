# 09 — NAMING: files, folders and the symbol palette

How Aaron's files and folders are named, so every app, chat and script agrees. Folder marks themselves are in 07
(*Folder marks*); this file is the wider schema and the palette of symbols to pick new marks from. Aaron may change
the set; changes land here and in the CHANGELOG.

## The rules
1. **Marks are for a few places.** Top-level and key container folders only (a drawer, an inbox, exports, archives,
   app data). Most folders and almost all files get no mark.
2. **File names are plain words.** Readable English, spaces allowed, at most 80 characters (Catalyzer cuts longer
   ones at a word); dates as ISO 8601 (`2026-12-01`, `2026-12-01 0941`) so they sort. Titles are Title Case with
   articles, short conjunctions and prepositions lowercase (`Walk through the Forest`). **Two files may share a
   title:** the later one gets its date and time in square brackets, `Last Bird Song [2026-12-01 1114].md`.
3. **Links go by id, not by name.** Anything that points at a file's companions (an idea's attachments:
   `⌬ Attachments\<id>\`) uses the stable id from its header, so renaming the file never breaks a link and long
   names never pile up in paths.
4. **Never in a name:** what Windows refuses (`< > : " / \ | ? *`, control characters, a trailing dot or space);
   look-alikes of those (`∕ ⁄ ꞉ ＜ ＞ ？ ＊ ｜`); emoji (they sort after Z, show in colour, and some tools mangle
   them); invisible characters (zero-width, right-to-left marks).
5. **Scripts:** PowerShell `-LiteralPath` for any path with `[` `]`; UTF-8 **with a BOM** for scripts and configs
   that name a marked folder (Windows PowerShell 5 reads them as ANSI otherwise); `chcp 65001` first in `.cmd` files.
6. **Test a new symbol** by making a folder with it: an empty box □ in Explorer means the fonts lack it; skip it.

## How this sits with the standards (assessed 2026-12-01)
- Data-management guides (research libraries, archives, ISO 9660 for discs) recommend plain ASCII names with no
  spaces or symbols, for the widest portability. That's the right rule for **files you hand to other systems**
  (uploads, email, web, other people). Aaron's storage is his own and modern (NTFS, OneDrive, exFAT, UTF-8 zips),
  where Unicode names are fully supported; marks are kept to a few container folders, and file names stay plain
  words, so the portability cost is small. Export folders (`↑`) get ASCII names inside when they're for others.
- macOS and Linux handle these symbols too (none of them have composed forms that change under Unicode
  normalisation). Web links need percent-encoding (`%E2%8C%AC`), which browsers and Markdown viewers do themselves.
- The folder-mark idea itself is in line with known systems (Johnny.Decimal's numbered prefixes, PARA's Archives,
  "files over apps", one Markdown file per note with YAML front matter like Obsidian, Jekyll and Hugo).

## The palette (filename-safe, plain text, no emoji forms)
Aaron's set (2026-12-01, no brackets): `⌬` app data and attachments, `↑` exports, `↓` imports, `▤` drawer and
library folders, `⧌` backups. Left out on purpose because Windows 11 can draw them as colour emoji: `⚙ ⚡ ⚠ ☢ ☣ ⬆ ⬇ ⬅ ➡ ↔ ↕ ▶ ◀ ▪ ▫ ◻ ◼
✳ ✴ ❄ ❇ ✔ ✖ ✂ ✈ ✉ ⌚ ⌛ ⌨ ⏏ ⏩–⏳ ⏸ ⏹ ⏺ ☀ ☁ ☎ ☑ ☘ ☠ ☯ ☮ ♻ ♾ ⚛ ⚜ ⚔ ⚖ ⚗ ™ © ®`.

**Sci-fi and technical**
`⌀ ⌁ ⌂ ⌐ ⌖ ⌗ ⌘ ⌬ ⌭ ⌮ ⌯ ⌰ ⌱ ⌲ ⌳ ⌴ ⌵ ⌶ ⌸ ⌹ ⌺ ⌻ ⌼ ⌽ ⌾ ⌿ ⍉ ⍊ ⍋ ⍌ ⍍ ⍎ ⍏ ⍐ ⍑ ⍒ ⍓ ⍔ ⍕ ⍖ ⍗ ⍘ ⍙ ⍚ ⍛ ⍜ ⍝ ⍞ ⍟ ⍠ ⍡ ⍢ ⍣ ⍤ ⍥ ⍦ ⍧ ⍨ ⍩ ⍪ ⍫ ⍬ ⍭ ⍮ ⍯ ⍰ ⍱ ⍲ ⍳ ⍴ ⍵ ⍶ ⍷ ⍸ ⍹ ⍺ ⎈ ⎉ ⎊ ⎋ ⎌ ⎍ ⎎ ⎏ ⎐ ⎑ ⎒ ⎓ ⎔ ⎕ ⎖ ⎗ ⎘ ⎙ ⎚ ⏁ ⏂ ⏃ ⏄ ⏅ ⏆ ⏇ ⏈ ⏉ ⏊ ⏋ ⏌ ⏍ ⏎ ⏐ ⏑ ⏒ ⏓ ⏔ ⏕ ⏖ ⏗ ⏘ ⏙ ⏚ ⏛ ⏢ ⏣ ⏤ ⏥ ⏦ ⏧`

**Shapes**
`■ □ ▢ ▣ ▤ ▥ ▦ ▧ ▨ ▩ ▬ ▭ ▮ ▯ ▰ ▱ ▲ △ ▴ ▵ ▷ ▸ ▹ ► ▻ ▼ ▽ ▾ ▿ ◁ ◂ ◃ ◄ ◅ ◆ ◇ ◈ ◉ ◊ ○ ◌ ◍ ◎ ● ◐ ◑ ◒ ◓ ◔ ◕ ◖ ◗ ◘ ◙ ◚ ◛ ◜ ◝ ◞ ◟ ◠ ◡ ◢ ◣ ◤ ◥ ◦ ◧ ◨ ◩ ◪ ◫ ◬ ◭ ◮ ◯ ◰ ◱ ◲ ◳ ◴ ◵ ◶ ◷ ◸ ◹ ◺ ◿`

**Arrows**
`← ↑ → ↓ ↚ ↛ ↜ ↝ ↞ ↟ ↠ ↡ ↢ ↣ ↤ ↥ ↦ ↧ ↨ ↫ ↬ ↭ ↮ ↯ ↰ ↱ ↲ ↳ ↴ ↵ ↶ ↷ ↸ ↹ ↺ ↻ ⇄ ⇅ ⇆ ⇇ ⇈ ⇉ ⇊ ⇋ ⇌ ⇍ ⇎ ⇏ ⇐ ⇑ ⇒ ⇓ ⇔ ⇕ ⇖ ⇗ ⇘ ⇙ ⇚ ⇛ ⇜ ⇝ ⇞ ⇟ ⇠ ⇡ ⇢ ⇣ ⇤ ⇥ ⇦ ⇧ ⇨ ⇩ ⇪ ⇵ ⇶ ⇷ ⇸ ⇹ ⇺ ⇻ ⇼ ⇽ ⇾ ⇿ ⟰ ⟱ ⟲ ⟳ ⟴ ⟵ ⟶ ⟷ ⟸ ⟹ ⟺ ⟻ ⟼ ⟽ ⟾ ⟿ ➔ ➘ ➙ ➚ ➛ ➜ ➝ ➞ ➟ ➠ ➢ ➣ ➤ ➥ ➦ ➧ ➨ ➩ ➪ ➫ ➬ ➭ ➮ ➯ ➱ ➲ ➳ ➴ ➵ ➶ ➷ ➸ ➹ ➺ ➻ ➼ ➽ ➾`

**Math and logic**
`∀ ∂ ∃ ∅ ∆ ∇ ∈ ∋ ∎ ∏ ∑ ∞ ∟ ∠ ∡ ∢ ∧ ∨ ∩ ∪ ∫ ∮ ∴ ∵ ∷ ∺ ∻ ∼ ∽ ≈ ≋ ≍ ≎ ≏ ≐ ≑ ≒ ≓ ≖ ≗ ≘ ≙ ≚ ≛ ≜ ≝ ≞ ≟ ≠ ≡ ≢ ≣ ≤ ≥ ⊂ ⊃ ⊕ ⊖ ⊗ ⊘ ⊙ ⊚ ⊛ ⊜ ⊝ ⊞ ⊟ ⊠ ⊡ ⊢ ⊣ ⊤ ⊥ ⊨ ⊩ ⊪ ⊫ ⊹ ⊺ ⋄ ⋆ ⋇ ⋈ ⋉ ⋊ ⋋ ⋌ ⋒ ⋓ ⋔ ⋮ ⋯ ⋰ ⋱ ⟁ ⟐ ⟑ ⟒ ⟓ ⟔ ⟠ ⟡ ⟢ ⟣ ⟤ ⟥ ⦀ ⦁ ⦵ ⦶ ⦷ ⦸ ⦹ ⦺ ⦻ ⦼ ⦽ ⦾ ⦿ ⧀ ⧁ ⧂ ⧃ ⧄ ⧅ ⧆ ⧇ ⧈ ⧉ ⧊ ⧋ ⧌ ⧍ ⧖ ⧗ ⧫ ⧬ ⧭ ⧮ ⧯ ⧰ ⧱ ⧲ ⧳`

**Stars, crosses, sparks**
`★ ☆ ✦ ✧ ✩ ✪ ✫ ✬ ✭ ✮ ✯ ✰ ✱ ✲ ✵ ✶ ✷ ✸ ✹ ✺ ✻ ✼ ✽ ✾ ✿ ❀ ❁ ❂ ❃ ❅ ❆ ❈ ❉ ❊ ❋ ✙ ✚ ✛ ✜ ✢ ✣ ✤ ✥ ✞ ✟ ✠ ❖ ❍ ❏ ❐ ❑ ❒ ❘ ❙ ❚`

**Space, music, dice, I Ching, old marks**
`☉ ☊ ☋ ☌ ☍ ☼ ☽ ☾ ♁ ♃ ♄ ♅ ♆ ♇ ☰ ☱ ☲ ☳ ☴ ☵ ☶ ☷ ⚊ ⚋ ⚌ ⚍ ⚎ ⚏ ♩ ♪ ♫ ♬ ♭ ♮ ♯ ⚀ ⚁ ⚂ ⚃ ⚄ ⚅ ⚆ ⚇ ⚈ ⚉ ☖ ☗ ⛀ ⛁ ⛂ ⛃ ☤ ☥ ☧ ☨ ☩ ☫ ☬ ⚘ ⚚ ⚝ ⚬ ⚭ ⚮ ⚯ ⚲ ⛋ ⛌ ⛍ ⛒ ⛛ ⛬ ⛶ ⛻ ⛼ § ¶ † ‡ • ※ ⁂ ⁑ ⁕ ⁘ ⁙ ⁚ ⁛ ⁜ ⁝ ⁞ ‽ ⸸ ¤`

**Blocks and box drawing**
`─ │ ┌ ┐ └ ┘ ├ ┤ ┬ ┴ ┼ ═ ║ ╔ ╗ ╚ ╝ ╠ ╣ ╦ ╩ ╬ ╭ ╮ ╯ ╰ ╱ ╲ ╳ ▀ ▄ █ ▌ ▐ ░ ▒ ▓ ▖ ▗ ▘ ▙ ▚ ▛ ▜ ▝ ▞ ▟ ⠿ ⣿ ⡇ ⢸`

**Runes and Greek**
`ᚠ ᚢ ᚦ ᚨ ᚱ ᚲ ᚷ ᚹ ᚺ ᚾ ᛁ ᛃ ᛇ ᛈ ᛉ ᛊ ᛏ ᛒ ᛖ ᛗ ᛚ ᛜ ᛞ ᛟ Δ Θ Λ Ξ Π Σ Φ Ψ Ω α β γ δ ε ζ η θ λ μ ξ π σ φ ψ ω`

**Brackets** (if a mark ever needs them; Explorer sorts a leading symbol above the letters with or without)
`【 】 〔 〕 〖 〗 〘 〙 〚 〛 ⟦ ⟧ ⟨ ⟩ ⟪ ⟫ ⦃ ⦄ ⦅ ⦆ ⦇ ⦈ ⦉ ⦊ ⦋ ⦌ ⦗ ⦘ ⁅ ⁆ ❨ ❩ ❪ ❫ ❬ ❭ ❮ ❯ ❰ ❱ ❲ ❳ ❴ ❵ ⸢ ⸣ ⸤ ⸥`

**Plain keyboard, legal:** `! # $ % & ' ( ) + , - . ; = @ [ ] ^ _ ` { } ~` and space (`^` trips `.cmd` files, `&` and
`'` some shells, `[ ]` PowerShell without `-LiteralPath`).
