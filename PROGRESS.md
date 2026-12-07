# Progress log

**Status 2026-12-07:** M0–M7 done and green on macOS 27 / Apple M4 Pro (`RELEASE=1 ./check.sh`: 75 .NET tests, 29 plugin
tests, Plugin Verifier, clean-sandbox install). One task stays open on purpose: **M2 debugging** is wired to Rider's
debugger but a debugger session could not be driven from here; it and all look-and-feel items are in
`docs/playtest-checklist.md` for a human.

## Environment (recorded 2026-12-07)

| What | Version |
| --- | --- |
| macOS | 27.0 (26A428), Darwin 27.0.0 |
| Chip | Apple M4 Pro (arm64) |
| .NET SDK | 10.0.401 (also 9.0.305); runtimes 8.0.28, 9.0.9, 10.0.12 |
| JDK | Amazon Corretto 21.0.7 (used for the plugin build); OpenJDK 24 is the system default |
| Rider | 2025.2.2 (build 252.26199.154) at `/Applications/Rider.app` |
| Xcode CLT | `/Applications/Xcode.app` |
| LibreWPF.Sdk | 0.1.0-preview.69 (latest on NuGet.org on this date; the upstream README already mentions .70, which is not published) |

Nothing had to be installed. Gradle comes from the wrapper in `plugin/`.

## Log

### 2026-12-07
- M0: recorded environment.
- M0: skeleton for `samples/`, `host/`, `xaml-edit/`, `plugin/` and `check.sh`. `./check.sh` passes on a clean copy of the tracked files. **M0 done.**
- M1: five sample apps in `samples/` (stock WPF projects). All five build and render on macOS with LibreWPF.Sdk 0.1.0-preview.69 through `wpfmac run` (no `.csproj` change). Startup ≈ 0.8–1.0 s, working set ≈ 225–240 MB. Results and gaps in `docs/compat.md`.
- M1: `RenderTargetBitmap` does not work in preview.69; found LibreWPF's own headless path (`ProGpuWpfCompositionTarget.CreateHeadless` + `GpuTexture.ReadPixels`) and verified it on this Mac. This is the basis for the M3 designer host.
- M1: OpenDevelop evaluated (lextudio/OpenDevelop @ 14708d9). Cannot be built here (needs .NET 11 SDK and GitHub Packages access with `read:packages`). Decision: own host speaking a DDP-shaped protocol (see `DECISIONS.md`). **M1 gate passed.**
- M2: plugin has a "WPF on Mac" run configuration (Rider's .NET Executable configuration + "Build with LibreWPF" before-launch task + producer for files inside WPF projects). `wpfmac` is bundled in the plugin zip.
- M2: clear errors: .NET Framework / non-SDK / non-WPF projects are rejected with a message; other TFMs are retargeted with a warning; P/Invokes into Windows DLLs that LibreWPF's Win32 shim does not export are reported (WPFMAC001), checked against the real shim.
- M2 check passes: `SampleRunTests` builds and launches every sample through LibreWPF and confirms the window rendered (non-blank pixels), the `.csproj` is byte-identical and no generated file is left.
- M2: debugging is wired to Rider's own debugger and the PDBs point at the original sources (tested), but a debugger session cannot be driven from here (no accessibility/screen permission, Rider services need the backend). That task stays unticked and is in `docs/playtest-checklist.md`.
- M3: designer host (`host/Host`, LibreWPF process, JSON-RPC over stdio, DDP-shaped). Renders Windows (template root, no native window) and UserControls from the editor text with App.xaml resources and the project's own assembly; reports the element tree with bounds, line and column; keeps the last good frame on errors.
- M3: broken XML, unknown types (placeholder), event handlers, missing resources and invalid values are tested; the host survives them. Crash/hang/rebuild recovery lives in the plugin's `DesignerHost` client and is tested against the real host (kill → restart + replay; two crashes → disabled).
- M3 check passes: golden images and element trees for all six XAML files of the samples (`host/Host.Tests/golden`), plus 8 error-handling tests. **M3 done.** Plugin zip now bundles the host (49 MB).
- M3: fixed a real race: two `wpfmac build`s of one project now take a per-project lock; `check.sh` runs test projects one after another because they share sample outputs.
- M4: "WPF Designer" tool window (preview with zoom/fit, design-size presets, refresh/restart, problem list with navigation), project service with one host per WPF project, background build of never-built projects.
- M4 check passes: plugin tests (preview pipeline against the real host: debounce, last-good frame, design size; zoom maths) and Plugin Verifier "Compatible" with no warnings. Update latency (edit → decoded image, debounce included): median 180–187 ms, p90 ≤ 197 ms for all samples (`docs/designer-latency.md`). Target < 500 ms met. The look of the tool window is in the playtest checklist. **M4 done.**
- M5: `xaml-edit` library (span-exact scanner, SetAttribute/RemoveAttribute with layout-aware insertion and escaping). Host: element end positions, `design/properties`, `edit/set-attribute`. Plugin: click → select + caret jump, caret → selection, Properties tab with dropdowns for enums/booleans; edits go into the editor document as one undoable command.
- M5 check passes: round-trip tests — for every element of every sample file, setting/adding/removing attributes changes only bytes inside that start tag and set→reset restores the file byte for byte (23 xaml-edit tests); host edit test (only the one line changes, re-render shows it); plugin edit-flow test (hit test → properties → edit → re-render → revert = original bytes). The Rider UI part (undo in the editor, panel look) is in the playtest checklist. **M5 done.**
- M6: designer gestures. `xaml-edit`: insert/remove/move elements with the document's indentation, Grid row/column definitions, code-behind handler insertion. Host: toolbox (standard + project controls), drop, move, resize, delete, copy, paste, grid split/delete, default event. Plugin: design surface with selection/multi-select, drag with snap lines, resize handles, nudge, keyboard copy/paste/delete, context menu with Grid commands, Toolbox and Outline tabs, double-click → handler in code-behind.
- M6 check passes: scripted designer sessions produce exactly the expected XAML (`DesignerSessionTests`: Grid drop/move/resize/split/delete/copy/paste/delete; StackPanel reorder, project control with xmlns, Canvas drop/move/resize, multi-move; default event with code-behind) plus the plugin's gesture contract test against the real host. The interactive feel is in the playtest checklist. **M6 done.**
- M7: README with requirements, install steps, usage and known limits; third-party license texts for everything the zip redistributes (`plugin/licenses`, shipped as `licenses/`); playtest checklist completed (setup, M1–M7, notes).
- M7 check passes: `tools/sandbox-install.sh` (part of `RELEASE=1 ./check.sh`) unzips the release zip into a clean Rider sandbox, starts Rider 2025.2.2, sees "Loaded custom plugins: WPF on Mac (0.1.0)" with no plugin errors, and runs the bundled `wpfmac` (builds Hello) and designer host (renders Hello) from the installed location. **M7 done.**
- After M7: added the "WPF App (Mac)" project template (installed on this Mac with `dotnet new install templates/WpfMacApp`); a project created from it builds and runs through `wpfmac`.
- 0.1.1: WPF Designer also as an editor tab next to Rider's XAML editor; listeners moved into the project service. `RELEASE=1 ./check.sh` green, sandbox loads "WPF on Mac (0.1.1)".
