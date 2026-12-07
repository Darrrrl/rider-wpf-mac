# LibreWPF compatibility on macOS

Measured 2026-12-07 on macOS 27.0, Apple M4 Pro, .NET SDK 10.0.401, **LibreWPF.Sdk 0.1.0-preview.69**.
Reproduce with `tools/measure-samples.sh`.

## How the samples were run

The samples in `samples/` are ordinary WPF projects (`Microsoft.NET.Sdk`, `net10.0-windows`, `UseWPF`).
`wpfmac run` (`host/WpfMac.Cli`) writes a temporary sibling project that differs only in the SDK
(LibreWPF.Sdk) and its `obj/librewpf`, `bin/librewpf` folders, builds it, deletes it, and starts the app.
The sample's own `.csproj` is never modified.

Screenshots are taken from inside the app by a startup hook (`host/WpfMac.Snap`, via `DOTNET_STARTUP_HOOKS`)
because this machine grants no screen-recording permission. It renders the first window's client area
offscreen through LibreWPF's ProGPU pipeline, the same path LibreWPF's own SDK smoke test uses. The real
window also opened on screen (checked for `Hello` with `CGWindowListCopyWindowInfo`, `tools/windows.swift`).

## Results

| Sample | What it covers | Result | Startup to first frame (median of 3, ms) | Working set (MB) | Managed heap (MB) |
| --- | --- | --- | --- | --- | --- |
| [Hello](screenshots/Hello.png) | Window, TextBlock | renders correctly | 832 | 225 | 37 |
| [Layouts](screenshots/Layouts.png) | DockPanel, StackPanel, Grid rows/columns/span, TextBox, Button | renders correctly | 940 | 231 | 39 |
| [Mvvm](screenshots/Mvvm.png) | DataContext in XAML, INotifyPropertyChanged, StringFormat binding, ICommand | renders correctly (initial binding values shown) | 956 | 231 | 38 |
| [Styles](screenshots/Styles.png) | App.xaml resources, implicit style, BasedOn, ControlTemplate + TemplateBinding, DataTemplate, x:Array | renders correctly | 949 | 232 | 39 |
| [DataGridUserControl](screenshots/DataGridUserControl.png) | DataGrid (text + checkbox columns), UserControl with a DependencyProperty and ElementName binding | renders correctly | 1012 | 238 | 44 |

Startup is measured from process start to the first `ContentRendered` + idle, with warm build and
NuGet caches. The first ever restore of LibreWPF.Sdk took about 50 s (one time download).

## Failures and gaps found

| # | Area | Finding | Impact on this project |
| --- | --- | --- | --- |
| 1 | `RenderTargetBitmap` | Throws `DllNotFoundException: wpfgfx_cor3.dll` (still calls the Windows MIL). | The designer host cannot use it. Workaround: `ProGpuWpfCompositionTarget.CreateHeadless` + `ReplayVisualSubtree` + `GpuTexture.ReadPixels` (`host/WpfMac.Snap/Renderer.cs`). Apps that use `RenderTargetBitmap` will crash on Mac. |
| 2 | `PngBitmapEncoder` | Not usable (WIC). | Own minimal PNG writer (`host/WpfMac.Snap/Png.cs`). |
| 3 | `Window.ActualHeight` | Includes the macOS title bar (200 → 172 px client). Same as WPF on Windows, but worth knowing for design-time size. | Snapshots use the window's root visual size. |
| 4 | TFM | Only `net10.0-windows` is supported by this preview. | `wpfmac` retargets other `netX-windows` projects for the run and warns; .NET Framework / non-SDK projects get a clear error. |

Not tested here (needs a human, see `docs/playtest-checklist.md`): mouse and keyboard input, typing into
the TextBox, clicking the command button, DataGrid editing, window resize, HiDPI sharpness.

## Not a LibreWPF problem

Two first attempts at the `Styles` sample failed because of mistakes in the sample (`x:String` is XAML 2009 and
not supported by compiled WPF XAML; an `x:Array` as ListBox content is one item). Both fail the same way on
Windows WPF and were fixed in the sample.

## Designer host limits (M3)

| Area | Behaviour |
| --- | --- |
| Code-behind | Not run; the root is created from XAML as its base type (`Window`, `UserControl`). Data set in code-behind (e.g. `DataGrid.ItemsSource` in `DataGridUserControl`) is not shown, as in Visual Studio's designer. |
| Window size | The surface is the client area at the window's `Width`×`Height`; on the real Mac the title bar takes about 28 px of that height. |
| Template content | Elements inside `ControlTemplate`/`DataTemplate` render but are not separate nodes in the element tree; a click selects the templated control. |
| User controls | Rendered from the project's compiled assembly, so they show the last *built* state; their inner elements are not editable from the page. |

## Designer gesture limits (M6)

| Gesture | Behaviour |
| --- | --- |
| Move in a Grid | Converts the element to `HorizontalAlignment="Left"`/`VerticalAlignment="Top"` with a Margin relative to the cell under its new top-left corner (as Visual Studio does); a stretched element gets an explicit Width/Height so it keeps its size. |
| Delete row/column | Renumbers `Grid.Row/Column/RowSpan/ColumnSpan`, but does not adjust the Margins of elements that move into the merged track. |
| Reorder | Dragging inside a StackPanel reorders one element at a time; multi-selection moves only change positions. |
| Drop target | The deepest Panel, empty ContentControl or empty Decorator under the pointer; template content is not a target. |
| Values | Positions and sizes are written as whole pixels. |
