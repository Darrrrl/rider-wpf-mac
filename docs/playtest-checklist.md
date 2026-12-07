# Playtest checklist

Things only a person at the Mac can confirm. Each item says what to do and what should happen.
Mark items `[x]` when done, and write problems underneath.

## Setup

- [ ] Install `plugin/build/distributions/rider-wpf-mac-0.1.0.zip` via Settings → Plugins → ⚙ → Install Plugin from Disk, restart Rider.
- [ ] Open `samples/` (or any folder with a WPF project) in Rider.

## M2: Run on Mac

- [ ] Right-click `samples/Hello/MainWindow.xaml` → **Run 'WPF on Mac: Hello'**. A run configuration of type *WPF on Mac* appears, the window "Hello" opens with "Hello, WPF on Mac".
- [ ] Open the configuration (Run → Edit Configurations). Before launch lists **Build with LibreWPF**; **Build Solution** is not there or not enabled.
- [ ] `samples/Hello/Hello.csproj` is unchanged afterwards (`git status` clean apart from `bin/` and `obj/`), and no `.librewpf.*.csproj` file is left behind.
- [ ] **Debugging:** set a breakpoint in `samples/Mvvm/CounterViewModel.cs` inside `IncrementCommand`'s lambda (`Count++`). Debug 'WPF on Mac: Mvvm', click **Increment**: Rider stops at the breakpoint. Step over (F8), inspect `Count`, continue (F9). The label shows "Clicked 1 times".
- [ ] Breakpoint in `MainWindow` constructor of Hello is hit on startup (before the window shows).
- [ ] Introduce a XAML error (e.g. `<Buton/>` in Hello's MainWindow.xaml) and run: a "LibreWPF build failed" notification shows the MC error with file and line. Undo the change.
- [ ] Add to any sample `[System.Runtime.InteropServices.DllImport("user32.dll")] static extern int MessageBoxW(nint h, string t, string c, uint f);` and run: a "LibreWPF build warnings" notification names `MessageBoxW` (WPFMAC001). Remove it again.

## M1: things the screenshots cannot show

- [ ] Layouts: click the buttons, type into the TextBox, resize the window: layout follows.
- [ ] Mvvm: typing in the TextBox updates "Hello, …!" live; Increment updates the count.
- [ ] Styles: the pill button and the list look the same as `docs/screenshots/Styles.png`; selecting a list item highlights it.
- [ ] DataGridUserControl: edit a cell, toggle a checkbox, sort by clicking a column header.
- [ ] Text looks sharp on a Retina display (no blur).

## M4: Preview in Rider

- [ ] Open `samples/Layouts/MainWindow.xaml`. View → Tool Windows → **WPF Designer** opens on the right and shows the layout (blue bar, three buttons, orange rectangle).
- [ ] Type in the XAML (e.g. change `Text="DockPanel top"`): the preview follows within about half a second, without saving.
- [ ] Break the XAML (`<Button` without `/>`): the preview keeps the last image with a red frame, the problem list shows the error with its line; clicking it jumps to that line. Fix it: the frame turns normal.
- [ ] Zoom in/out, Actual Size and Fit to Window behave as expected; the design-size dropdown (e.g. 390 × 844) changes the rendered size.
- [ ] Switch between `MainWindow.xaml` of two samples: each shows its own preview; `DataGridUserControl/MainWindow.xaml` shows the "People" header from the project's own UserControl.
- [ ] Edit `samples/Styles/App.xaml` (change the `Accent` color): the Styles preview updates.
- [ ] A sample never built before (delete its `bin/librewpf`): opening its XAML starts a background build ("Building … with LibreWPF for the designer"), then the preview shows the project's controls.
- [ ] The preview image looks sharp enough on a Retina display at 100% (it is rendered at 1x; see known limits).

## M5: Click to edit

- [ ] In the Layouts preview, click the "Two" button: a blue frame marks it, the editor caret jumps to its `<Button` line, the Properties tab lists Content = **Two** (bold, set in XAML) and Width = *Auto* (gray, effective value).
- [ ] Move the editor caret into the `<TextBox …/>` line: the preview selection follows to the TextBox.
- [ ] In Properties, change Content of that button to `Zwei`: only that attribute value changes in the editor, the preview updates. **Cmd+Z** in the editor undoes it in one step.
- [ ] Set Width to `80` on a button that has no Width: `Width="80"` is appended to that tag only; clearing the value removes it again, leaving the file as before.
- [ ] Pick HorizontalAlignment from its dropdown (e.g. Left): the attribute is written and the preview follows.
- [ ] Mvvm: select the "Hello, World!" TextBlock: Text shows `{Binding Greeting}` as text.
- [ ] Grid.Row/Grid.Column appear only for elements inside a Grid, DockPanel.Dock only inside a DockPanel.
- [ ] Type in the editor and immediately edit a property: the panel says the preview is still updating instead of writing to the wrong place.
