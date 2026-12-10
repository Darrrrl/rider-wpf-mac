# rider-wpf-mac

A JetBrains Rider plugin for writing WPF apps on macOS (and, untested, Linux) without a VM:

- **Run and debug on Mac** through [LibreWPF](https://github.com/wieslawsoltes/librewpf), without changing your `.csproj`
- **Visual designer** next to the XAML: live preview, click to select, property editing, toolbox, drag and resize, Grid rows/columns, event handlers

Status: 0.1.1, all milestones of [PLAN.md](PLAN.md) built and tested headlessly on macOS 27 / Apple M4 Pro.
The parts only a person can judge are listed in [docs/playtest-checklist.md](docs/playtest-checklist.md).

## Requirements

- macOS on Apple Silicon, or Linux x64 (e.g. Linux Mint; **not yet tested**, needs a GPU with Vulkan drivers)
- JetBrains Rider 2025.2 or newer (built and verified against 2025.2.2, build 252.26199.154)
- .NET SDK 10 (`dotnet` as detected by Rider)
- Internet access on the first build: LibreWPF.Sdk **0.1.0-preview.69** and its packages come from NuGet.org (about 50 s once)

## Install

1. Get `rider-wpf-mac-0.1.1.zip`: build it with `./check.sh` (or `cd plugin && ./gradlew buildPlugin`); it lands in `plugin/build/distributions/`.
   For Linux build `rider-wpf-mac-0.1.1-linux-x64.zip` with `cd plugin && ./gradlew buildPlugin -PhostRid=linux-x64` (works from a Mac).
2. In Rider: **Settings → Plugins → ⚙ → Install Plugin from Disk…**, choose the zip, restart Rider.

The zip contains the plugin, the `wpfmac` build tool and the designer host (a LibreWPF app). Nothing else is installed.

## New WPF projects in Rider

Rider hides the SDK's WPF templates on macOS. Install the bundled template once:

```
dotnet new install templates/WpfMacApp
```

Restart Rider; **File → New Solution → Custom Templates → WPF App (Mac)** then creates a WPF app (`net10.0-windows`,
`EnableWindowsTargeting` so Rider's analysis works on the Mac). From the terminal: `dotnet new wpfmac -n MyApp`.
Remove it with `dotnet new uninstall templates/WpfMacApp` (absolute path).

## Use

**Run and debug.** Right-click a `.xaml` or `.cs` file of a WPF project → *Run 'WPF on Mac: <Project>'* (or create a *WPF on Mac*
run configuration whose working directory is the project folder). Before launch it builds the project through LibreWPF:
a temporary sibling project `.librewpf.<Name>.csproj` with only the SDK swapped is built into `bin/librewpf` and
`obj/librewpf`, then deleted. Your `.csproj` is never modified. Run and Debug use Rider's own .NET runner and debugger.
Build problems, Windows-only P/Invokes (`WPFMAC001`) and retargeted frameworks are reported as notifications.

**Designer.** Open a `.xaml` file and the **WPF Designer** tool window (right side). It shows the page as you type, with:

- zoom, fit, and design-time sizes; a red frame and the *Problems* tab when the XAML is broken (the last good image stays)
- click to select (Shift/Cmd-click for more), the caret follows; moving the caret selects in the preview
- *Properties*: layout, appearance, text and data properties; XAML values in bold (bindings as text), effective values in gray; clearing a value removes the attribute
- *Toolbox*: drag standard controls or the project's own controls onto the page
- drag to move (with snap lines), handles to resize, arrow keys to nudge, Delete, Cmd+C / Cmd+V
- *Outline*: the element tree, in sync with the selection
- right-click in a Grid: split or delete rows and columns
- double-click: adds the default event handler (Click, TextChanged, SelectionChanged, …) to the code-behind

Every designer change is a minimal text edit in the XAML editor (one undo step); untouched lines, comments, whitespace
and attribute order stay byte-identical.

## Known limits

- **LibreWPF preview.** Only `net10.0-windows`; other `netX-windows` targets are retargeted for the run, .NET Framework and
  non-SDK projects are rejected. `RenderTargetBitmap`, WIC encoders, HWND interop and Windows-only P/Invokes do not work on Mac
  ([docs/compat.md](docs/compat.md)).
- **Designer rendering** is at 1x and scaled, so it is slightly soft on Retina displays. Code-behind does not run (as in
  Visual Studio): data filled in code-behind is not shown. User controls show their last *built* state.
- **Window size** in the designer is the client area at `Width`×`Height`; the real window's title bar takes about 28 px of it.
- **Template content** (inside `ControlTemplate`/`DataTemplate`) renders but cannot be selected separately.
- **Gestures**: positions are whole pixels; deleting a Grid row/column does not adjust margins of elements moved into the
  merged track; StackPanel reordering is one element at a time.
- **Not verified by automation**: the Rider debugger session, the look and feel of the tool window and the interactive
  gestures in a running Rider. These are in [docs/playtest-checklist.md](docs/playtest-checklist.md).

## Development

```
samples/      WPF test apps (stock Microsoft.NET.Sdk projects)
host/         Host (designer host), WpfMac.Cli (wpfmac), WpfMac.Snap (screenshot startup hook), tests
xaml-edit/    format-preserving XAML edits, tests
plugin/       Rider plugin (Kotlin), tests
templates/    "WPF App (Mac)" project template for dotnet new / Rider's New Solution dialog
tools/        measure-samples.sh, sandbox-install.sh, windows.swift
```

`./check.sh` builds everything and runs all tests (.NET, plugin, Plugin Verifier); `RELEASE=1 ./check.sh` also installs the
zip into a clean Rider sandbox. Decisions are logged in [DECISIONS.md](DECISIONS.md), progress in [PROGRESS.md](PROGRESS.md),
measurements in [docs/compat.md](docs/compat.md) and [docs/designer-latency.md](docs/designer-latency.md).

## Third-party software

The plugin zip redistributes LibreWPF and ProGPU (MIT), Silk.NET (MIT), GLFW (Zlib), wgpu-native (MIT or Apache-2.0),
Dawn (BSD-3-Clause), WebGPUSharp, OpenFontSharp, StbImageSharp and .NET libraries in its `host/` and `wpfmac/` folders. Their
license texts are in [plugin/licenses](plugin/licenses/THIRD-PARTY-NOTICES.md), shipped as `licenses/` in the zip; `host/` also
keeps the notice files the LibreWPF packages ship (FreeType, HarfBuzz, Unicode).

The offscreen rendering path follows LibreWPF's own SDK smoke test, and the host protocol follows the shapes and method
names of OpenDevelop's Designer Out-of-Process Protocol (lextudio/OpenDevelop, MIT). Both were reimplemented; no code was copied.
