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
