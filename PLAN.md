# Plan

```
samples/      WPF test apps (small to complex)
host/         .NET designer host: loads XAML with LibreWPF, renders, reports element tree
xaml-edit/    .NET library: format-preserving XAML edits
plugin/       Rider plugin (Kotlin): tool window, toolbox, properties, run configuration
```
The designer host is a separate process, so a crashing control never takes Rider down, and everything except the Rider UI is testable headless.

## M0: Setup
- [x] Record macOS, chip, .NET SDK, JDK and Rider versions in `PROGRESS.md`; install what is missing (rule 5).
- [x] Skeleton for the four folders, plus `check.sh`.
- **Check:** `./check.sh` passes on a clean clone.

## M1: Feasibility (gate)
- [x] Sample apps: hello window; layouts (Grid, StackPanel, DockPanel); MVVM with bindings and commands; styles, templates, resources; DataGrid and a UserControl.
- [x] Run each with `LibreWPF.Sdk` (pinned version). Screenshot each; list every failure in `docs/compat.md`.
- [x] Measure startup time and memory per sample.
- [x] Evaluate OpenDevelop's WPF designer on macOS and its protocol (`doc/technotes/designer-common.md`). Decide: reuse, fork parts, or write our own host. Log it.
- **Check:** `docs/compat.md` exists with real results. If the simple samples do not run, stop, write why at the top of `PROGRESS.md`, and propose alternatives.

## M2: Run on Mac
- [x] Run configuration "WPF on Mac" that builds through LibreWPF **without permanently changing the user's .csproj**.
- [ ] Debugging with Rider's debugger (breakpoints, stepping). *Implemented via Rider's .NET Executable configuration; PDB paths are tested; the debugger session itself is in `docs/playtest-checklist.md`.*
- [x] Clear errors for unsupported things (P/Invoke into Windows DLLs, missing TFM).
- **Check:** an automated test builds and launches every sample and confirms the window opened.

## M3: Designer host (preview)
- [ ] Render a Window or UserControl from XAML to an image, with App.xaml resources and the project's own controls.
- [ ] Report the element tree with bounds and XAML line/column.
- [ ] Handle broken XAML, missing types and event handlers gracefully; restart after a crash.
- **Check:** headless golden-image and element-tree tests for all samples.

## M4: Preview in Rider (option A)
- [ ] Tool window beside the XAML editor, updating while typing (debounced), zoom, design-time size.
- [ ] Inline error list.
- **Check:** plugin tests; update latency measured and recorded (target under 500 ms).

## M5: Click to edit (option B)
- [ ] Click selects the element and jumps to its XAML, and the caret highlights it in the preview.
- [ ] Properties panel (layout, appearance, text, bindings shown as text), writing through `xaml-edit` into Rider's document so undo works.
- **Check:** round-trip tests: each edit changes only the intended bytes.

## M6: Like Visual Studio (option C)
- [ ] Toolbox with drag and drop of standard and project controls.
- [ ] Move and resize with handles, respecting the parent panel (Grid rows/columns and margins, Canvas, StackPanel order).
- [ ] Snap lines, multi-select, copy/paste, delete, element outline tree, Grid row/column editing.
- [ ] Double-click creates the event handler in code-behind.
- **Check:** scripted designer sessions produce the expected XAML exactly.

## M7: Release
- [ ] Installable plugin zip, README with install steps and known limits.
- [ ] `docs/playtest-checklist.md` for the human.
- **Check:** the zip installs into a clean Rider sandbox and the checklist is complete.
