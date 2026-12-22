# SumatraMargin for Windows

Read a PDF in SumatraPDF, preview linked figures in place and add selected passages to a Codex conversation. The companion runs alongside the installed reader. SumatraPDF itself handles figure previews.

## Try the figure preview on its own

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

You need Windows x64, PowerShell, the .NET Framework 4.x compiler, Windows `tar.exe` and the WebView2 runtime. For chat, sign in to the Codex CLI and make `codex.exe` available in `%USERPROFILE%\.codex\bin`, `%USERPROFILE%\.local\bin` or through the user variable `CODEX_CLI_PATH`.

Open SumatraPDF once so it creates its settings. In this directory, run the following commands.

```powershell
.\build.ps1
.\tests\Registration.ps1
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
| Start a new conversation | **New chat** in the panel |
| Close the panel | **Esc** in the panel or the close button |

The left markers appear on first use of Pages or chat in each window. They use PDF page positions, which may differ from printed page numbers. The companion compresses the scale for long files. It uses SumatraPDF's local rendering tool for an on-demand page thumbnail. Pages works independently of the chat interface.

The built-in **View > AI Chat** is separate. An existing window may retain its previous menu language until the next time it opens. The companion defaults to English and includes light and dark themes.

## What goes to Codex

Adding a quotation never sends a question. On send, the companion supplies the question and quoted passages with their page numbers. The first turn includes an `@` reference to the original PDF path. The CLI can inspect the original document as needed. This does not upload every page as an API file input.

The CLI runs in read-only mode. [Codex handles conversation history](https://developers.openai.com/codex/noninteractive/) through `codex exec resume`. The companion keeps a session ID for each PDF in the reader window. It does not extract PDF text for the model, index the document or add a custom system prompt. The CLI may send file paths, quotations and document content to the model provider. Closing the panel or starting a new chat does not delete CLI session records.

## Customize and undo

Edit files in the installed directory to change a running instance.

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
