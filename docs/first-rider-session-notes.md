# Progress

## Environment (2026-12-07)

macOS 27.3 (26C5047e) · Apple M5 Pro, arm64, 24 GB · .NET SDK 10.0.401 · JDK 25 (Homebrew, installed this session) ·
Rider 2026.3 (RD-263.7307.258) · Gradle 9.9.3 (wrapper) · LibreWPF.Sdk 0.1.0-preview.69

## M0: Setup
- [x] Record versions; install what is missing.
- [x] Skeleton for the four folders, plus `check.sh`.
- **Check:** `./check.sh` passes on a clean clone. Passed 2026-12-07.

## M1: Feasibility (gate): passed
- [x] Sample apps (`samples/`).
- [x] Run each with LibreWPF; screenshots and failures in `docs/compat.md`.
- [x] Startup time and memory per sample (in `docs/compat.md`).
- [x] OpenDevelop evaluated (source review; it cannot be restored here). Decision: own host, see `DECISIONS.md`.

## M2: Run on Mac
- [x] Run configuration "WPF on Mac" that builds through LibreWPF without changing the .csproj. Builder covered by tests; the
      configuration compiles against Rider 2026.3 but has not been clicked in a running Rider (see below).
- [x] Debugging with Rider's debugger. Verified 2026-12-07 in Rider 2026.3.1: a breakpoint in
      `samples/Mvvm/MainViewModel.cs` is hit, variables show, step over works.
- [x] Clear errors for unsupported things (Windows P/Invoke as `WPFMAC001`, target framework, non-SDK and non-WPF projects).
- **Check:** an automated test builds and launches every sample and confirms the window opened. Passed 2026-12-07.

## M3: Designer host (preview)
- [x] Render a Window or UserControl from XAML, with App.xaml resources and the project's own controls.
- [x] Element tree with bounds and XAML line/column.
- [x] Broken XAML, missing types and event handlers handled; the plugin restarts the host after a crash (`aCrashedHostIsReplaced`).
- **Check:** golden-image and element-tree tests for all samples. Passed 2026-12-07.

## M4: Preview in Rider
- [x] Tool window beside the XAML editor, updating while typing (150 ms debounce), zoom, design-time size.
- [x] Inline error list.
- **Check:** plugin tests pass; update latency recorded below (target under 500 ms). Passed 2026-12-07.

Render time per edit at 2x scale, warm host, request to decoded image (add the 150 ms debounce):

    Hello: median 4 ms, worst 4 ms
    Layouts: median 13 ms, worst 18 ms
    Mvvm: median 7 ms, worst 8 ms
    Styles: median 6 ms, worst 7 ms
    DataGridApp: median 10 ms, worst 13 ms

The tests drive the real panel and host headless. The thin glue to Rider (`DesignerToolWindow.kt`: following the active
file, caret and document listeners, writing into the document, undo) compiles against Rider 2026.3 but **has not been
seen running**; it is on `docs/playtest-checklist.md`. The same holds for M5 and M6.

## M5: Click to edit
- [x] Click selects and reveals the XAML; the caret highlights in the preview.
- [x] Properties panel writing edits into the document (bindings shown as text).
- **Check:** round-trip tests, each edit changes only the intended bytes. Passed 2026-12-07.

## M6: Like Visual Studio
- [x] Toolbox with standard and project controls, dropped onto the preview.
- [x] Move and resize with handles, respecting Grid, Canvas and StackPanel.
- [x] Snap lines, multi-select, copy/paste, delete, outline tree, Grid row/column editing.
- [x] Double-click creates the event handler in code-behind.
- **Check:** scripted designer sessions produce the expected XAML exactly (`SessionTests.cs`, `DesignerTest.kt`).
      Passed 2026-12-07.

## M7: Release
- [x] Installable plugin zip, README with install steps and known limits.
- [x] `docs/playtest-checklist.md`.
- **Check:** `./install-check.sh`: the zip, unpacked into an empty Rider profile, is loaded by Rider. Passed 2026-12-07.

## Open
- Everything on the playtest checklist.

Final state (2026-12-07): `./check.sh` and `./install-check.sh` pass from a clean clone. The closing review was the
author's own, not a fresh reviewer's; it found and fixed three bugs in the designer panel (see git log).

## First session in a real Rider (2026-12-07, 2026.3.1)

Worked: the plugin loads; Run opens the Mvvm window; debugging; the designer renders, a click selects and moves the
XAML caret, Properties shows bindings as text, Delete removes exactly that line.

Found, not fixed:
- Rider's backend indexes the plugin's `dotnet/` folder and logs hundreds of "Cannot index assemblies" errors.
  The folder needs another name.
- The designer toolbar does not wrap: **Paste** and **Rebuild** are cut off in a narrow tool window.
- WPF code is full of red errors in the editor: on macOS the SDK refuses Windows targets without
  `EnableWindowsTargeting` (NETSDK1100). The builder is unaffected.

Not tried: dragging, typing, undo, the toolbox, the event handler, the **+** menu (a shared run file was used).
