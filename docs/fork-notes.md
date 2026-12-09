# Fork Notes & Bug Log

This fork (`ealecho/windex`) builds on [joshgermon/windex](https://github.com/joshgermon/windex) with Zellij-style modal keybindings, an edge-to-edge Zen mode, and the Omarchy (`quattro`) color theme pack, along with fixes for layout and WinUI 3 input bugs discovered while using and extending Windex on Windows 11.

---

## Additions

### 1. Zellij-Style Modal Keybindings (`Ctrl+Space` Prefix)

Ported from a Zellij/tmux workflow while keeping all built-in Windex shortcuts intact. Toggleable anytime under **Settings → Shortcuts → Zellij keybindings (`Ctrl+Space` prefix)** (`zellij_keybinds` in `settings.json`, enabled by default).

* **Prefix-free (always active when not typing in a UI text box):**
  * `Alt + Left/Right/Up/Down` — Focus neighboring pane (upstream Windex)
  * `Shift + Left / Right` and `Alt + Shift + H / L` — Previous / next tab
* **`Ctrl + Space` prefix (`PREFIX` mode, bottom-left hint pill):**
  * `h / j / k / l` — Focus pane left / down / up / right
  * `"` / `%` — Split pane down / right
  * `t` — New tab · `n / p` — Next / previous tab · `1–9` — Go to tab · `< / >` — Move tab left / right · `,` — Rename tab
  * `x` — Close pane · `z` — Zoom / restore pane · `o` — Focus next pane
  * `r` — Enter **Resize mode** (`h/j/k/l` or arrows grow, `H/J/K/L` shrink, `=`/`+` balance panes, `Esc`/`Enter`/`Ctrl+C` exit)
  * `[` — Enter **Scroll mode** (`j/k` or arrows line, `d/u` half-page, `h/l` or `Ctrl+b/f` or `PgUp/PgDn` page, `g/G` top/bottom, `/` or `?` open find bar, `Ctrl+C` jump to bottom & exit, `Esc`/`q` exit)
  * `s` — Enter **Session mode** (`w` session switcher, `n` new session, `c` settings, `d` detach/close window, `Esc`/`Ctrl+C` exit)
  * `d` / `q` — Detach / close window · `Esc` or `Ctrl + Space` — Cancel

### 2. Zen Mode (`Ctrl+Alt+/`)

Inspired by [ealecho/little-arms](https://github.com/ealecho/little-arms) for distraction-free editing (e.g., Helix):

* **Access:** Command Palette (`Ctrl+Shift+P` → **Zen mode** / **Exit zen mode**), shortcut **`Ctrl+Alt+/`**, or **Settings → Appearance → Zen mode** (persisted as `zen_mode` in `settings.json`).
* **Behavior:**
  * Collapses the title bar, tab strip, and Windows caption buttons (`TitleBarHeightOption.Collapsed`) with no accidental top-edge popdown on pointer hover.
  * Hides the sidebar (`Ctrl+Shift+B` exits Zen mode and re-opens the sidebar) and pane headers.
  * Removes outer workspace padding (`0px`), card borders, drop shadows, and corner radius for a true edge-to-edge terminal with `1px` hairline split dividers.

### 3. Omarchy (`quattro`) + TokyOLED Color Themes

Ported all 24 themes from [omacom/omarchy (`quattro/themes`)](https://github.com/omacom/omarchy/tree/quattro/themes) plus [TokyOLED](https://github.com/Justin-De-Sio/omarchy-tokyoled-theme) using Omarchy's `colors.toml` + `ghostty.conf.tpl` mapping:

* **Dark (20):** Anduril Bluechip, Catppuccin, Ethereal, Everforest, Gruvbox, Hackerman, Jade Horse, Kanagawa, Last Horizon, Lumon, Matte Black, Miasma, Nord, Retro 82, Ristretto, Solitude, Starship, Tokyo Night, TokyOLED, Vantablack
* **Light (5):** Catppuccin Latte, Flexoki Light, Lupine, Rose Pine, White
* **Default:** Rex Default (follows System / Light / Dark)
* **Access:** Command Palette (`Ctrl+Shift+P` → **Color theme…**, with 3-color preview swatches and live filtering) or **Settings → Appearance → Color theme** (`color_theme` in `settings.json`).
* **Live application:** Sends `set_theme` to `rexcore.dll` to recolor live panes immediately, updates `TerminalView.Theme` (selection, cursor text, scrollbar), switches Light/Dark chrome to match the theme's `mode`, and tints `RexPaneCardBrush`, `RexPaneCardInactiveBrush`, `RexGroundBrush`, and `RexPaneFocusStrokeBrush`.

### 4. Focus Split on Mouse Hover & Copy on Select

* **Focus pane on mouse hover:** Moving the mouse pointer over another split focuses it automatically (guarded against active mouse button drags, dialogs, Command Palette, modal key modes, and inline text inputs). Toggleable under **Settings → Appearance → Panes → Focus pane on mouse hover** (`focus_follows_mouse` in `settings.json`, on by default) or from the Command Palette.
* **Copy on select:** Enabled by default (`copy_on_select` in `settings.json`), toggleable from both **Settings → Terminal → Clipboard** and the Command Palette, and fixed `TerminalView.EndPointerGesture()` so selections finished via pointer-capture loss also copy cleanly.

### 5. OpenMono Nerd for Terminal Icon Glyphs

* Uses **OpenMono Nerd** (`OpenMonoNerd-Regular.ttf`, checked via DirectWrite system fonts and `%LOCALAPPDATA%\Microsoft\Windows\Fonts`) as the primary font for Private Use Area Nerd Font icon glyphs in the terminal instead of `Symbols Nerd Font` (keeping `Cascadia Mono/Code NF` and the bundled `SymbolsNerdFont-Regular.ttf` as fallbacks if OpenMono Nerd is not installed).

---

## Bugs Found & Fixed

### 1. Terminal card overlapped the tab bar when exiting Zen mode (and in fullscreen title overlay)

* **Symptom:** Returning from Zen mode left the terminal `PaneCard` rendered at `Y = 0` directly over the restored tab bar (`TitleRow`), hiding the tabs and title controls. A related issue affected upstream `ShowTitleOverlay()` in fullscreen: because `TitleRow` precedes `Body` in `MainWindow.xaml` with no explicit Z-index, moving `TitleRow` into `Grid.Row="1"` drew it *behind* `Body`.
* **Root cause:**
  1. Mutating `TitleRowDefinition.Height` from `0` back to `48` in the same tick as switching `AppWindow.TitleBar.PreferredHeightOption` from `TitleBarHeightOption.Collapsed` back to `TitleBarHeightOption.Tall` hit a WinUI 3 layout/non-client frame desync: `Body` (`Grid.Row="1"`) stayed arranged at `Y = 0`, and `AppWindow.TitleBar.RightInset` remained `0` (dropping the system caption buttons).
  2. `TitleRow` had a lower Z-order than `Body` in `MainWindow.xaml`.
* **Fix:**
  * Changed `TitleRowDefinition` in `app/Windex/MainWindow.xaml` from `Height="48"` to `Height="Auto"` so `TitleRow.Visibility` drives Row 0's height natively.
  * Added `Canvas.ZIndex="2"` on `TitleRow` and `Canvas.ZIndex="3"` on `FullScreenHotZone`.
  * In `app/Windex/MainWindow.TitleBar.cs` (`ApplyChrome`) and `app/Windex/Services/Native.cs`, when transitioning back from `Collapsed` to `Tall`, re-applied `ExtendsContentIntoTitleBar = true`, `PreferredHeightOption = TitleBarHeightOption.Tall`, `SetTitleBar(TitleRow)`, called `SetWindowPos(..., SWP_FRAMECHANGED)` (`Native.RefreshWindowFrame`) to restore non-client frame metrics/caption buttons, and triggered measure + layout invalidation on `Root`, `Body`, and `PaneArea`.

### 2. WinUI 3 `WM_CHAR` leakage into `TerminalView` when consuming printable keys in `PreviewKeyDown`

* **Symptom:** Handling a printable key (such as `h`, `t`, `%`, `"`, `,`, `/`) in `MainWindow.Root_PreviewKeyDown` with `e.Handled = true` stops `TerminalView.OnPreviewKeyDown`, but WinUI 3 still delivers the translated `WM_CHAR` event to `TerminalView`'s hidden input `TextBox` (`OnInputBeforeTextChanging`), causing the key's character to leak into the PTY or into a newly focused inline rename / find box.
* **Fix:**
  * Added `TerminalView.SuppressTextInput` (set while any modal key mode is active) and `TerminalView.SwallowNextChar(DispatcherQueue)` (drops the immediate `WM_CHAR` after a one-shot modal key is consumed) in `app/Windex/Terminal/TerminalView.Keyboard.cs`.
  * Deferred UI focus transitions (inline tab rename on `,`, find bar on `/`/`?`, and session palette actions) via `DispatcherQueue.TryEnqueue` so `WM_CHAR` is already swallowed before the target `TextBox` takes focus.

### 3. Build & Environment Caveats Noted on Windows 11

These are environment pitfalls hit when building from source on a clean Windows 11 x64 machine (documented here for reproducibility):

* **`vcvars64.bat` / `vswhere.exe` in `scripts/env.ps1`:** `vswhere.exe` uses the Visual Studio Setup COM API, which fails with `E_ACCESSDENIED` inside restricted/sandboxed shells, and `vcvars64.bat` can fail with `\Microsoft was unexpected at this time` when invoked through nested PowerShell `cmd /c` quoting or with unquoted parentheses in `PATH`. Setting `VCToolsInstallDir`, `WindowsSdkDir`, `INCLUDE`, `LIB`, and `PATH` directly avoids this.
* **Fresh `.NET 10 SDK` via `dotnet-install.ps1`:** Zip-based installs do not create a default `NuGet.Config` source, causing `NU1100` on `dotnet restore` until `dotnet nuget add source https://api.nuget.org/v3/index.json --name nuget.org` is run.
* **`ghostty-vt-sys` + Zig 0.17.1 on Windows:** `zig fetch` against `deps.files.ghostty.org` can stall or fail on temporary directory renames under Windows NTFS/sandboxes. Pre-extracting the pinned Ghostty source (`GHOSTTY_SOURCE_DIR`) and its Zig dependencies (`uucode`, `highway`, `translate_c`, `arocc`, `wuffs`, `pixels`) into a local `--system` directory (`GHOSTTY_ZIG_SYSTEM_DIR`) makes `cargo build --release` fast and deterministic.
