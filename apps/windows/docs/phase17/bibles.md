# Phase 17: adding Bible translations from files

The app carries three public-domain English Bibles (KJV, WEB, ASV; HOW-IT-WORKS section 44). The
church also reads from the **Yoruba Bible**, and used the NIV, NKJV, NASB, Amplified and RSV in
OpenLP. Phase 17 lets the church add those from the files it already has.

## How to add a Bible

1. Open the Bible window (**Ctrl+B**) and press **+** beside the translation pickers (or open
   **ⓘ About these Bibles** and press **Add a Bible…**).
2. Pick the file:
   - an **OpenSong** Bible (`.xmm`, `.xml`, or a file with no extension),
   - a **Zefania** Bible (`.xml`),
   - or OpenLP's **CSV pair**: pick either `books.csv` or `verses.csv`; the other must be in the same folder.
3. The app reads it (a few seconds for a whole Bible, with a progress bar), says how many verses
   and books it found, and suggests a **name** ("Yoruba Bible") and a **short name** ("Yoruba",
   "NIV"). Change them if you like. The short name is what the slides show after the reference
   ("Johanu 3:16 Yoruba") and what you can type after a reference to use it once ("John 3:16 NIV").
   It must be 2–12 letters and not already used.
4. Press **Add**. The Bible is in both pickers (the main one and "Beside it") at once.

To remove one, open **About these Bibles** and press **Remove** under it. The file it came from is
left alone; you can add it again. The three built-in Bibles have no Remove button.

## The copyright rule, in plain words

Most modern translations (NIV, NKJV, NASB, Amplified, RSV, and most Yoruba editions) belong to
their publishers. The app must never carry them. So:

- **Nothing is shipped.** The app and its source code contain only the three public-domain Bibles.
  No real translation is ever put in the repository or the tests; the tests write tiny made-up
  Bibles while they run and delete them afterwards.
- **An added Bible stays on this PC.** It is kept in this PC's own local data folder,
  `%LOCALAPPDATA%\MxU Slides\Bibles` (`AppPaths.BiblesDirectory`), not in the library. The library
  is shared with the Mac and can be synced, backed up and exported; the Bibles folder is none of
  those. Each PC that needs a translation adds it from the church's file.
- Add only translations the church is allowed to use.

The added Bible's slides, if you **Save** or **Add to Service** a passage, are an ordinary
presentation with that passage's words in it, like a slide typed by hand.

## How it works

### Reading the three formats (`Core/Scripture/BibleImport.cs`)

`BibleImport.Detect` looks at what was picked: a folder or a `.csv` with `books.csv` and
`verses.csv` beside it is OpenLP's pair; otherwise it reads only the first XML element (`<bible>`
is OpenSong, `<XMLBIBLE>` is Zefania). `BibleImport.Read` then reads it into a list of verses:

- **OpenSong**: `<bible><b n="Genesis"><c n="1"><v n="1">text</v>…`. The XML reader honours the
  file's declared encoding, so an old ISO-8859-1 file's accents come through (older files that say
  "windows-1252" work too: the code-page encodings are registered once).
- **Zefania**: `<XMLBIBLE><BIBLEBOOK bnumber="1" bname="Genesis"><CHAPTER cnumber="1"><VERS vnumber="1">`.
  Footnotes inside a verse (`<NOTE>`) are left out; styled words (`<STYLE>`) are kept. A missing
  number means "the next one". A DTD named at the top is ignored, never fetched.
- **OpenLP CSV**: `books.csv` rows are `id, testament, "name", "abbreviation"`, and `verses.csv`
  rows are `"book", chapter, verse, "text"` (the book by its name or its id). `BibleImport.Csv`
  is a small CSV reader: commas inside quotes, `""` for a quote mark, line breaks inside quotes.
  A file that isn't valid UTF-8 is read as Windows-1252.

**Words are kept exactly.** The only changes: runs of spaces, tabs and line breaks become one space
(the stored form is one verse per line), and a verse that **starts with its own number** loses it.
OpenLP's Yoruba file writes `" 1 Ní atetekọṣe…"` for verse 1; a leading number that equals the verse
number is removed, any other number is kept. Tone marks and under-dots are never touched, whether
they are single letters (`ọ`) or a letter followed by a separate mark (`ọ` + ́).

### Mapping books to the 66

Every verse is filed under one of the 66 books (`BibleBooks`), so the rest of the app needs no
change: "John 3:16" means book 43, chapter 3, verse 16 in any translation.

- Zefania numbers its books (`bnumber` 1–66) and OpenLP's books.csv does too (its `id`).
- OpenSong only names them. A file with all 66 books is read **in order** (so a Yoruba file's
  "Genesisi" is Genesis whatever it's called); a file with fewer books is matched by English name.
- Books outside the 66 (the Apocrypha: ids or numbers above 66) are left out, and the Add window
  lists them.

The file's own name for each book is kept (`BibleTranslation.BookNames`), unless it is just the
English name. `BibleTranslation.BookName(book)` gives it, and the slides, the verse list's chapter
headings, the status line and the presentation's name use it: **"Johanu 3:16 Yoruba"**.

**Typing.** `AddedBibles` hands every added Bible's book names and short forms to
`BibleBooks.UseAddedNames`, so "Johanu 3:16" works as well as "John 3:16". Names are compared
without accents and under-dots (`BibleBooks.WithoutMarks`), so "Jòhánù", "Johanu" and "johanu" all
work on an English keyboard. English names always win: an added name that is already an English
name or short form is ignored, so adding a Bible can never change what "John" or "Jn" means.
The short names of added Bibles are passed to `PassageReference.AddedAbbreviations`, so
"John 3:16 Yoruba" uses the Yoruba Bible once.

**Search** compares words without their marks as well (`BibleSearch.Words`), so typing "olorun"
finds "Ọlọ́run", and the bold highlight covers the word as written.

### Keeping it (`Core/Scripture/AddedBibles.cs`)

`AddedBibles.Save` writes the verses in **exactly the form of the built-in Bibles**: one gzip'd
file of `BOOK<TAB>chapter<TAB>verse<TAB>text` lines (`<id>.tsv.gz`), and a list,
`bibles.json`, in the same form as the built-in manifest (with `added: true`, the book names and the
short forms). Because the form is the same, loading an added Bible is the same code and the same
speed as a built-in one (about a tenth of a second), and its references, search, next-verse and
slides behave the same. Converting happens only once, when it is added.

Each file is written next to its final name (`… .writing`) and then moved into place, so a crash
part-way never leaves half a Bible. Each added Bible gets a fresh id (`added-1a2b3c4d`), so one
removed and added again never meets a stale copy in memory.

`BibleCatalog` (the list the pickers show) now takes added translations after the built-in ones
(`Add`, `Remove`, `IsBuiltIn`) and raises `Changed`. The Bible window refills both pickers when it
fires; if the chosen translation was removed, the window goes back to the KJV.

### Threads

Reading and saving run on a thread of their own, "Bible import", at below-normal priority
(`MainViewModel.Bibles.cs`): never the UI thread, never the Bible thread (so a search isn't held up
behind a conversion) and never .NET's shared pool. The progress bar is updated through
`Progress<double>`, which hands each report back to the UI thread. The Bible window's
"Add a Bible…" button, the About window's Remove and the self-test all call the same three
methods: `ReadBibleAsync`, `SaveBibleAsync`, `RemoveBibleAsync`.

### Yoruba on screen

The Covenant house look sets scripture in Montserrat, which has every Yoruba letter (section 65).
The self-test shows a made-up Yoruba verse in Covenant beside the KJV and checks the words reach the
screen exactly.

## Tests

- **Unit tests** (`tests/MxU.Slides.Core.Tests/Scripture/AddedBiblesTests.cs`), all with tiny
  made-up Bibles written at run time: the CSV reader; detecting each format; a Yoruba-style CSV pair
  (Yoruba names, leading verse numbers, a book outside the 66); an ISO-8859-1 OpenSong file; an
  OpenSong file with 66 non-English book names (read in order); a Zefania file (book numbers, a
  note, a missing verse number, an Apocrypha book). An added Bible: English and Yoruba references
  (with and without marks), the slides' reference line and chapter sections, next and previous
  verse across a chapter and a book, search with and without marks, keeping it only in its folder,
  reading it back next time, removing it, and the short-name rules.
- **Self-test section `Bibles`** (`Infrastructure/SelfTest.Bibles.cs`), pictures 170–173: the Add
  window reading a made-up Yoruba CSV pair (`170-bibles-add-a-bible`), John 3:16 in it beside the
  KJV in Covenant (`171-bibles-yoruba-beside-kjv`), live (`172-bibles-yoruba-beside-kjv-live`), the
  About window listing it with Remove (`173-bibles-about-added`); then Remove.

## For PORTING.md

**Windows-only** (the Mac has no Bible yet):
- Phase 17, adding Bibles from files (section 67). `Core/Scripture/BibleImport.cs` (OpenSong,
  Zefania and OpenLP CSV readers), `Core/Scripture/AddedBibles.cs` (the PC's own Bibles folder),
  `Core/Scripture/BibleCatalog.cs` (`Add`, `Remove`, `IsBuiltIn`, `Changed`),
  `Core/Scripture/BibleBooks.cs` (`UseAddedNames`, `WithoutMarks`), `BibleTranslation.BookNames`,
  `PassageText.Display`; `ViewModels/MainViewModel.Bibles.cs`, `Views/AddBibleWindow.cs`, the
  About window's Remove, `Infrastructure/AppPaths.cs` (`BiblesDirectory`),
  `Infrastructure/SelfTest.Bibles.cs`. Nothing is stored in shared documents or Windows extras; an
  added Bible's text never leaves `%LOCALAPPDATA%\MxU Slides\Bibles`.

**Not ported yet, not done, not verified:**
- Never tried on the church's real files (the Yoruba CSV, the NIV and the others): every test uses
  made-up Bibles. The formats were written from their published shapes and the brief's description.
- The file picker picks a file; for OpenLP's pair you pick either CSV (there is no folder picker).
- OpenSong files with fewer than 66 books and non-English names can't be mapped (the Add window
  lists the books it left out). Zefania's `bsname` and OpenLP's abbreviations are accepted as typed
  book names; there is no screen to edit a translation's book names after it is added.
- An added translation that is the usual one on one PC falls back to the KJV on a PC that hasn't added it.
