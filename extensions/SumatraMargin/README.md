# SumatraMargin for Windows

Each PDF opens its own Codex conversation. Select a passage to ask about it, then return to it from your reading notes. The companion also previews linked figures alongside the installed reader.

## Continue a reading thread

1. Open a PDF and press **Ctrl+J** for **Ask Codex**. Sending your first question creates the default thread. Reopen the PDF and press **Ctrl+J** to pick up the same chat.
2. Select text and press **Alt+Q** for **Add to chat**. You can add several passages before sending. Select **Show** on a sent quote to return to the source.
3. Open **Notes** for questions grouped by the first page of each quotation. Questions without a quote appear under **General**. Select a question to see the answer. Use the arrows below an answer to step through the discussion.
4. A teal dot on the left page scale opens the notes for that page. A speech bubble beside a matching passage opens its discussion. Turning a page normally leaves your chat position alone.
5. Use **Open in Codex** to continue in the desktop app. The panel refreshes when you return. Use **… → Refresh from Codex** to pick up edits made elsewhere.

**Save highlights and comments as usual.** Press **Ctrl+S** in SumatraPDF and keep asking questions in the same thread. Reopening, renaming or copying the annotated PDF preserves the selected chat, earlier chats and page notes. Saving the PDF alone sends nothing to Codex.

![Reading notes grouped by page in the companion](examples/Reading-notes.png)

**New chat** keeps previous threads and the unsent draft. Use **…** to switch back, **Link existing chat…** to paste a local Codex thread ID or a [desktop link](https://learn.chatgpt.com/docs/app/commands), and **Export Markdown…** to save the full current conversation with its quotations and a link to Codex. For sessions created before this feature, use **Link chat → Find earlier chats for this PDF**. This searches the companion's CLI working directory for the exact original file path. If the file has since moved, use the thread ID instead.

The left scale uses PDF page positions. A quote that spans pages links to its beginning. The reader can flash the first matching text on that page. If text is repeated, split by a complex layout or unavailable in a scan, the result may be approximate or limited to the page. Passage bubbles use the reader's visible text ranges and only appear where there is room. The page scale still works without them.

## Preview just the linked figure

![Figure 1.3 shown by itself in the companion](examples/Focused-figure.png)

After [installing the companion](#install-the-companion), open a PDF and use **Pages**, **Ask Codex** or **Add to chat** once to start it. You can also start the reader directly with the companion by opening a shortcut to `Margin.exe --reader`. No sign-in is needed for figure previews. The companion exits with its reader and does not install a startup service.

Open the [sample](examples/Figure-hover.pdf) in SumatraPDF. Pause over the blue **1.3** or **1.4** on the first page. The card appears above or below the link. Move onto the card to keep it open and use **Ctrl+wheel** over the card to change its size. Move away to dismiss it. Clicking the original link still jumps to its destination.

The companion checks a link only while the reader has focus. It requests page coordinates over local DDE and runs the installed SumatraPDF tool on the PDF. The renderer matches the reference to a numbered caption and looks for image, vector and label boundaries in the same column. It renders the crop directly to memory. It keeps one result for reuse. No screenshot, clipboard, AI request, or network connection is involved.

This works best on ordinary local PDFs with internal links, searchable figure numbers and distinct captions. The layout rules are approximate. Missing captions, encrypted files, scans, remote drives and some tightly packed layouts can fall back to the built-in preview, which can show nearby content. Other internal links retain their normal behavior.

The native citation setting must be enabled. When the companion is absent, SumatraPDF uses the built-in preview below.

## Try the built-in preview on its own

In SumatraPDF 3.7, press **Ctrl+K**, search for **Toggle Citation Hover Preview** and turn it on. Or run the following from this directory in PowerShell after opening the installed reader once.

```powershell
.\Set-CitationHover.ps1 -Delay 300
```

Open the [two-page example](examples/Figure-hover.pdf) in SumatraPDF. Hold the pointer over the blue **1.3** or **1.4** on page 1 for 300 ms. Both links go to page 2, at different positions. Click only if you want to follow a link.

![The native preview for Figure 1.4 showing two arches and the caption](examples/Figure-hover.png)

While pointing at a link, use **Ctrl+wheel** to zoom the preview and **Shift+wheel** to scroll it. An ordinary wheel movement over the popup scrolls its contents. The preview uses the destination defined by the PDF. Nearby text or part of another figure can appear. A printed figure number with no internal link may have no preview.

The [native setting](https://www.sumatrapdfreader.org/docs/Citation-hover-preview) also covers other internal links, including notes and references. It works without Codex, the companion or an internet connection. Use `-Delay -1` to disable it, `-IfDisabled` to preserve an existing positive delay, or `-WhatIf` to inspect a proposed change.

## Install the companion

The companion targets **SumatraPDF 3.7.0.26039 x64** in `%ProgramFiles%\SumatraPDF`. Window detection and native command IDs are specific to that build. Review them before using a different build.

You need Windows x64, PowerShell, the .NET Framework 4.x compiler, Windows `tar.exe` and the WebView2 runtime. For chat, sign in to a Codex CLI with paginated app-server history support (tested with 0.177.3) and make `codex.exe` available in `%USERPROFILE%\.codex\bin`, `%USERPROFILE%\.local\bin` or through the user variable `CODEX_CLI_PATH`.

Open SumatraPDF once so it creates its settings. In this directory, run the following commands.

```powershell
.\build.ps1
.\tests\Registration.ps1
.\tests\Figures.ps1
.\tests\Threads.ps1
.\Install.ps1
```

The build restores dependencies on first use, checks their SHA-256 hashes and compiles `Margin.exe`. The installer checks the signatures of the three Microsoft runtime files. It copies the companion into `%LOCALAPPDATA%\Programs\SumatraMargin\Current` and registers the PDF commands. It enables a 300 ms native hover delay if the feature was off. Use `.\Install.ps1 -KeepHoverSetting` to leave that setting alone.

The installer protects an existing installation from accidental overwrite. If this version of the companion is already installed, you can run `.\Set-CitationHover.ps1 -IfDisabled` from this checkout to enable previews alone.

## Read and ask

| Action | Control |
| --- | --- |
| Show or hide the page markers | **Pages** in the PDF toolbar |
| Preview or jump to a page | Hover a marker, scroll to adjust the target, then click |
| Open the Codex panel | **Ask Codex** or **Ctrl+J** in the reader |
| Attach selected text | **Add to chat** in the selection toolbar or **Alt+Q** |
| Review a quotation | Expand its page label, or remove it with × |
| Choose model and reasoning effort | Use the controls under the message field |
| Send or insert a line break | **Enter** or **Shift+Enter** |
| Switch chats or export all notes | **…** beside **Open in Codex** |
| Start a new conversation | **New chat** in the panel |
| Close the panel | **Esc** in the panel or the close button |

The left markers appear on first use of Pages or chat in each window. They use PDF page positions, which may differ from printed page numbers. The companion compresses the scale for long files. It uses SumatraPDF's local rendering tool for an on-demand page thumbnail. Pages works independently of the chat interface.

The built-in **View > AI Chat** is separate. An existing window may retain its previous menu language until the next time it opens. The companion defaults to English and includes light and dark themes.

## What goes to Codex

Adding a quotation never sends a question. On send, the companion supplies the question and quoted passages with their page numbers. The first turn includes an `@` reference to the original PDF path. The next message includes the reference again after a save, a move or the first link to an existing session. The CLI can inspect the original document as needed. This does not upload every page as an API file input.

Questions use [Codex CLI](https://learn.chatgpt.com/docs/non-interactive-mode) with a read-only sandbox and an explicit thread ID for follow-ups. No custom system prompt, document retrieval pipeline or replayed transcript is added. The CLI may send file paths, quotations and document content to the model provider.

The [Codex app server](https://learn.chatgpt.com/docs/app-server) reads saved history on demand through a short-lived local process. The panel opens the newest 16 turns first. Notes and export can read older turns. Only user messages and assistant replies are shown. Opening the panel, paging through history and exporting notes do not submit questions.

Links are stored in `%LOCALAPPDATA%\SumatraMargin\Current\Papers`, scoped to the local Codex home. The link files contain thread IDs, path hashes, timestamps and marked page numbers. The companion never writes annotations into the PDF.

The installed SumatraPDF tool computes a local page fingerprint with the companion. It streams the page contents, resources, dimensions and rotation in small batches for hashing. Ordinary PDF annotations and document metadata are excluded. Different annotated copies of the same pages share a conversation. Replacing the text or images, changing the page order, or flattening annotations into the page can create a separate identity. If the tool cannot read a PDF, for example because it needs a password, identity falls back to the exact file bytes. Use **… → Link existing chat…** to reconnect a revised copy.

On upgrade, an existing link for the exact file is carried over. For PDFs up to 32 MiB, the companion also checks up to four recent SumatraPDF incremental saves in the last MiB. It recovers a previous link only when the original bytes match the saved fingerprint and the pages match the open document. This recovery limit only applies to links created by the older, byte-based version.

Codex owns the conversation and its retention. Closing the viewer discards unsent drafts. Deleting a thread in Codex can make its notes unavailable, so export important conversations. If a linked thread cannot be opened, the panel offers a refresh, a different link or an explicit new chat. It never silently replaces the saved association.

## Customize and undo

Edit files in the installed directory to change a running instance.

- `ui/figures.json` changes the card on the next hover after a short reload. Set `display` to `label` for a small figure number, `image` for the image alone, or `caption` to include the original caption. Width, height and gap are logical pixels. Delay is in milliseconds. Set `enabled` to `false` to leave every link to SumatraPDF.
- `ui/figure-preview.js` contains the local layout and cropping rules. The reader loads the script on demand. Only run a copy you trust.

- `ui/rail.json` controls marker size, spacing, colors, hover delay and thumbnail visibility. This delay affects only the page markers.
- `ui/margin.css` reloads in place. Changes to `ui/index.html` or `ui/margin.js` reload when idle and preserve the draft and quotations.
- `reader.json` contains the native themes and toolbar layout. After editing, run `.\Integrate.ps1 -Mode ApplyStyle` from the **installed** directory.
- To change the companion's Windows integration, close the reader windows using it and rebuild the C# sources with `.\build.ps1`. Changes to the companion do not require recompiling SumatraPDF.

Run the relevant command from the installed directory.

```powershell
# Preview registration changes without applying them.
.\Integrate.ps1 -Mode Enable -Check

# Remove chat commands while retaining Pages.
.\Integrate.ps1 -Mode DisableAI

# Restore the original native appearance and language.
.\Integrate.ps1 -Mode RestoreStyle

# Remove all companion commands and restore the appearance.
.\Integrate.ps1 -Mode Disable

# Disable SumatraPDF's independent citation hover setting.
.\Set-CitationHover.ps1 -Delay -1
```

Settings updates create local backups under `%LOCALAPPDATA%\SumatraPDF-Backups`. Keep those private because they can contain document history. No background service or startup task is installed.

## Dependencies and checks

`Restore-Dependencies.ps1` downloads Microsoft.Web.WebView2 1.0.4402.50 from NuGet, plus markdown-it 14.1.1 and KaTeX 0.16.22 from npm. Licenses and notices are restored alongside the dependencies. To use a previously verified cache, run `.\Restore-Dependencies.ps1 -Offline -CacheDir .\out\packages`.

`tests/Registration.ps1` exercises a private settings file for each encoding. It checks the citation toggle, preservation of an existing delay, repeated registration, independent command removal, theme restoration and byte-for-byte recovery. The [sample PDF](examples/Figure-hover.pdf) contains synthetic diagrams and no external links.

`tests/Figures.ps1` checks the generated PNGs and crop boundaries against two synthetic documents, including side-by-side plots, stacked figures, several panels sharing one caption, raster images, vector art, labels, and negative controls.

`tests/Threads.ps1` runs offline checks for file identity, cross-window locking, quotation parsing and Markdown export. With the SumatraPDF tool installed, it also tests legacy links, saved highlights, comments, ink, removal of annotations and replacement of page contents. With Playwright installed, `node tests/Threads.cjs` checks the headless interface using synthetic messages. Set `CHROME_EXE` to use an existing Chromium executable.
