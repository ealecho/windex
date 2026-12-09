// Keyboard shortcuts (design §11). The root's PreviewKeyDown sees keys before the focused pane,
// so app shortcuts are consumed here and never reach the terminal; other keys pass through.
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windex.Interop;
using Windex.Services;
using Windex.Surfaces;
using Windex.Terminal;
using Windows.System;
using Windows.UI.Core;

namespace Windex;

public sealed partial class MainWindow
{
    private enum KeyMode { Locked, Normal, Resize, Scroll, Session }

    private KeyMode _keyMode = KeyMode.Locked;

    private void SetKeyMode(KeyMode mode)
    {
        if (_keyMode == mode) return;
        _keyMode = mode;
        TerminalView.SuppressTextInput = mode != KeyMode.Locked;
        switch (mode)
        {
            case KeyMode.Locked:
                KeyModeBanner.Visibility = Visibility.Collapsed;
                break;
            case KeyMode.Normal:
                KeyModeTag.Text = "PREFIX";
                KeyModeHint.Text = "h/j/k/l focus · %/\" split · t/n/p/1-9 tab · </> move · , rename · x close · z zoom · o next · r resize · [ scroll · s session · Esc";
                KeyModeBanner.Visibility = Visibility.Visible;
                break;
            case KeyMode.Resize:
                KeyModeTag.Text = "RESIZE";
                KeyModeHint.Text = "h/j/k/l or arrows grow · H/J/K/L shrink · = balance · Esc / Enter done";
                KeyModeBanner.Visibility = Visibility.Visible;
                break;
            case KeyMode.Scroll:
                KeyModeTag.Text = "SCROLL";
                KeyModeHint.Text = "j/k line · d/u half · h/l or Ctrl+b/f page · g/G top/bottom · / find · Ctrl+c bottom · Esc done";
                KeyModeBanner.Visibility = Visibility.Visible;
                break;
            case KeyMode.Session:
                KeyModeTag.Text = "SESSION";
                KeyModeHint.Text = "w switcher · n new · c settings · d detach · Esc";
                KeyModeBanner.Visibility = Visibility.Visible;
                break;
        }
    }

    private void Root_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var modifiers = Modifiers();
        var key = e.Key == VirtualKey.Menu ? e.OriginalKey : e.Key;
        // AltGr (Right Alt) arrives as Ctrl+Alt: never treat it as a shortcut chord.
        bool altGr = IsDown(VirtualKey.RightMenu) && modifiers.HasFlag(VirtualKeyModifiers.Control);

        if (_settings.ZellijKeybinds && !altGr && !_dialogOpen && !PalettePopup.IsOpen && !IsUserTextInputFocused())
        {
            if (HandleZellijKey(modifiers, key))
            {
                TerminalView.SwallowNextChar(DispatcherQueue);
                e.Handled = true;
                return;
            }
        }
        else if (_keyMode != KeyMode.Locked)
        {
            SetKeyMode(KeyMode.Locked);
        }

        string? action = altGr ? null : Shortcuts.Match(modifiers, key, _settings.CtrlKSwitcher, _settings.ZellijKeybinds && !IsUserTextInputFocused());
        if (action is null)
        {
            // Typing into a pane is working in the session on screen.
            if (!IsModifierKey(key) && FocusIsIn(PaneArea)) AdoptCurrent();
            return;
        }
        // Text fields keep their own editing keys (F2 renames only from the tab strip or sidebar).
        if (action == "rename-tab" && !FocusIsIn(Tabs)) return;
        if (_dialogOpen || PalettePopup.IsOpen) return;
        e.Handled = Run(action);
    }

    private bool HandleZellijKey(VirtualKeyModifiers modifiers, VirtualKey key)
    {
        if (IsModifierKey(key)) return _keyMode != KeyMode.Locked;
        bool ctrl = modifiers.HasFlag(VirtualKeyModifiers.Control);
        bool shift = modifiers.HasFlag(VirtualKeyModifiers.Shift);
        bool alt = modifiers.HasFlag(VirtualKeyModifiers.Menu);
        bool noMods = !ctrl && !shift && !alt;

        // Prefix trigger: Ctrl+Space toggles between Locked and Normal.
        if (ctrl && !shift && !alt && key == VirtualKey.Space)
        {
            SetKeyMode(_keyMode == KeyMode.Locked ? KeyMode.Normal : KeyMode.Locked);
            return true;
        }

        if (_keyMode == KeyMode.Locked) return false;

        switch (_keyMode)
        {
            case KeyMode.Normal:
                return HandleNormalMode(key, ctrl, shift, alt, noMods);
            case KeyMode.Resize:
                return HandleResizeMode(key, ctrl, shift, alt, noMods);
            case KeyMode.Scroll:
                return HandleScrollMode(key, ctrl, shift, alt, noMods);
            case KeyMode.Session:
                return HandleSessionMode(key, ctrl, shift, alt, noMods);
            default:
                SetKeyMode(KeyMode.Locked);
                return false;
        }
    }

    private bool HandleNormalMode(VirtualKey key, bool ctrl, bool shift, bool alt, bool noMods)
    {
        if (key == VirtualKey.Escape || (ctrl && !shift && !alt && key == VirtualKey.C))
        {
            SetKeyMode(KeyMode.Locked);
            return true;
        }

        // Sub-modes
        if (noMods && key == VirtualKey.R) { SetKeyMode(KeyMode.Resize); return true; }
        if (noMods && key == (VirtualKey)219) { SetKeyMode(KeyMode.Scroll); return true; } // '['
        if (noMods && key == VirtualKey.S) { SetKeyMode(KeyMode.Session); return true; }

        // Everything else in Normal mode runs once and returns to Locked.
        SetKeyMode(KeyMode.Locked);

        if (noMods)
        {
            switch (key)
            {
                case VirtualKey.H: Run("focus-left"); return true;
                case VirtualKey.J: Run("focus-down"); return true;
                case VirtualKey.K: Run("focus-up"); return true;
                case VirtualKey.L: Run("focus-right"); return true;
                case VirtualKey.T: Run("new-tab"); return true;
                case VirtualKey.N: Run("next-tab"); return true;
                case VirtualKey.P: Run("prev-tab"); return true;
                case VirtualKey.X: Run("close-pane"); return true;
                case VirtualKey.Z: Run("zoom-pane"); return true;
                case VirtualKey.O: Run("focus-next-pane"); return true;
                case VirtualKey.D or VirtualKey.Q: Close(); return true;
                case (VirtualKey)188: // ',' rename tab (defer so WM_CHAR does not enter rename box)
                    DispatcherQueue.TryEnqueue(() => BeginRenameTab());
                    return true;
                case >= VirtualKey.Number1 and <= VirtualKey.Number9:
                    Run($"tab-{(int)key - (int)VirtualKey.Number0}");
                    return true;
            }
        }
        else if (shift && !ctrl && !alt)
        {
            switch (key)
            {
                case (VirtualKey)222: Run("split-down"); return true;    // '"'
                case VirtualKey.Number5: Run("split-right"); return true; // '%'
                case (VirtualKey)188: Run("move-tab-left"); return true;  // '<'
                case (VirtualKey)190: Run("move-tab-right"); return true; // '>'
            }
        }

        // Unbound key in Normal mode: cancel prefix cleanly without leaking into the terminal.
        return true;
    }

    private bool HandleResizeMode(VirtualKey key, bool ctrl, bool shift, bool alt, bool noMods)
    {
        if (key is VirtualKey.Escape or VirtualKey.Enter || (ctrl && !shift && !alt && key == VirtualKey.C))
        {
            SetKeyMode(KeyMode.Locked);
            return true;
        }
        if (noMods)
        {
            switch (key)
            {
                case VirtualKey.H or VirtualKey.Left: Run("resize-left"); return true;
                case VirtualKey.J or VirtualKey.Down: Run("resize-down"); return true;
                case VirtualKey.K or VirtualKey.Up: Run("resize-up"); return true;
                case VirtualKey.L or VirtualKey.Right: Run("resize-right"); return true;
                case (VirtualKey)187 or VirtualKey.Add: Run("balance-panes"); return true; // '='
            }
        }
        else if (shift && !ctrl && !alt)
        {
            switch (key)
            {
                case VirtualKey.H: Run("resize-right"); return true;
                case VirtualKey.J: Run("resize-up"); return true;
                case VirtualKey.K: Run("resize-down"); return true;
                case VirtualKey.L: Run("resize-left"); return true;
                case (VirtualKey)187: Run("balance-panes"); return true; // '+'
            }
        }
        return true;
    }

    private bool HandleScrollMode(VirtualKey key, bool ctrl, bool shift, bool alt, bool noMods)
    {
        if (key == VirtualKey.Escape || (noMods && key == VirtualKey.Q))
        {
            SetKeyMode(KeyMode.Locked);
            return true;
        }
        if (ctrl && !shift && !alt && key == VirtualKey.C)
        {
            ScrollFocused(RexScrollOp.Bottom);
            SetKeyMode(KeyMode.Locked);
            return true;
        }
        if (ctrl && !shift && !alt)
        {
            if (key == VirtualKey.F) { ScrollFocused(RexScrollOp.Delta, +1, pages: true); return true; }
            if (key == VirtualKey.B) { ScrollFocused(RexScrollOp.Delta, -1, pages: true); return true; }
            return true;
        }
        if (noMods)
        {
            switch (key)
            {
                case VirtualKey.J or VirtualKey.Down: ScrollFocused(RexScrollOp.Delta, +1); return true;
                case VirtualKey.K or VirtualKey.Up: ScrollFocused(RexScrollOp.Delta, -1); return true;
                case VirtualKey.D: ScrollFocused(RexScrollOp.Delta, +1, halfPage: true); return true;
                case VirtualKey.U: ScrollFocused(RexScrollOp.Delta, -1, halfPage: true); return true;
                case VirtualKey.H or VirtualKey.PageUp: ScrollFocused(RexScrollOp.Delta, -1, pages: true); return true;
                case VirtualKey.L or VirtualKey.PageDown: ScrollFocused(RexScrollOp.Delta, +1, pages: true); return true;
                case VirtualKey.G: ScrollFocused(RexScrollOp.Top); return true;
                case (VirtualKey)191: // '/'
                    SetKeyMode(KeyMode.Locked);
                    DispatcherQueue.TryEnqueue(() => OpenFind(FocusedPane));
                    return true;
            }
        }
        else if (shift && !ctrl && !alt)
        {
            switch (key)
            {
                case VirtualKey.G: ScrollFocused(RexScrollOp.Bottom); return true;
                case (VirtualKey)191: // '?'
                    SetKeyMode(KeyMode.Locked);
                    DispatcherQueue.TryEnqueue(() => OpenFind(FocusedPane));
                    return true;
            }
        }
        return true;
    }

    private bool HandleSessionMode(VirtualKey key, bool ctrl, bool shift, bool alt, bool noMods)
    {
        SetKeyMode(KeyMode.Locked);
        if (key == VirtualKey.Escape || (ctrl && !shift && !alt && key == VirtualKey.C)) return true;
        if (noMods)
        {
            switch (key)
            {
                case VirtualKey.W: DispatcherQueue.TryEnqueue(() => Run("switch-session")); return true;
                case VirtualKey.N: DispatcherQueue.TryEnqueue(() => Run("new-session")); return true;
                case VirtualKey.C: DispatcherQueue.TryEnqueue(() => Run("settings")); return true;
                case VirtualKey.D: Close(); return true;
            }
        }
        return true;
    }

    /// <summary>True when a real UI text input (find bar, inline rename, search box) has focus — not the terminal sink.</summary>
    private bool IsUserTextInputFocused()
    {
        if (Content.XamlRoot is null) return false;
        if (FocusManager.GetFocusedElement(Content.XamlRoot) is not DependencyObject focused) return false;
        if (focused is TextBox tb)
            return !string.Equals(AutomationProperties.GetName(tb), "Terminal input", StringComparison.Ordinal);
        return focused is PasswordBox or RichEditBox or AutoSuggestBox;
    }

    private static VirtualKeyModifiers Modifiers()
    {
        var m = VirtualKeyModifiers.None;
        if (IsDown(VirtualKey.Control)) m |= VirtualKeyModifiers.Control;
        if (IsDown(VirtualKey.Shift)) m |= VirtualKeyModifiers.Shift;
        if (IsDown(VirtualKey.Menu)) m |= VirtualKeyModifiers.Menu;
        return m;
    }

    private static bool IsModifierKey(VirtualKey key) => key is VirtualKey.Control or VirtualKey.LeftControl or VirtualKey.RightControl
        or VirtualKey.Shift or VirtualKey.LeftShift or VirtualKey.RightShift or VirtualKey.Menu or VirtualKey.LeftMenu
        or VirtualKey.RightMenu or VirtualKey.LeftWindows or VirtualKey.RightWindows;

    private static bool IsDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    private bool FocusIsIn(DependencyObject container)
    {
        if (Content.XamlRoot is null) return false;
        for (var n = FocusManager.GetFocusedElement(Content.XamlRoot) as DependencyObject; n is not null; n = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(n))
            if (n == container) return true;
        return false;
    }

    /// <summary>Run a named action; false when it does not apply right now (the key then passes through).</summary>
    public bool Run(string action)
    {
        switch (action)
        {
            case "new-tab": if (CurrentSession is null) return false; _ = NewTabAsync(); return true;
            case "close-tab":
                if (CurrentHost is not { } h || CurrentSession is not { } s || CurrentWindow is not { } w) return false;
                _ = CloseTabAsync(h.Id, s.Id, w.Id); return true;
            case "next-tab": CycleTab(+1); return CurrentSession is not null;
            case "prev-tab": CycleTab(-1); return CurrentSession is not null;
            case "move-tab-left": return MoveCurrentTab(-1);
            case "move-tab-right": return MoveCurrentTab(+1);
            case "rename-tab": BeginRenameTab(); return true;
            case "split-right": if (FocusedPane is null) return false; SplitFocused("right"); return true;
            case "split-down": if (FocusedPane is null) return false; SplitFocused("down"); return true;
            case "close-pane": if (FocusedPane is not { } p) return false; ClosePane(p); return true;
            case "zoom-pane": if (FocusedPane is not { } z) return false; ToggleZoom(z); return true;
            case "find": return OpenFind(FocusedPane);
            case "focus-left" or "focus-right" or "focus-up" or "focus-down": return FocusDirection(action["focus-".Length..]);
            case "focus-next-pane": return FocusNextPane();
            case "resize-left" or "resize-right" or "resize-up" or "resize-down": return ResizeFocused(action["resize-".Length..]);
            case "switch-session": ShowPalette(PaletteMode.Switcher, anchored: false); return true;
            case "new-session": _ = NewSessionAsync(null); return true;
            case "next-session": CycleSession(+1); return true;
            case "prev-session": CycleSession(-1); return true;
            case "palette": ShowPalette(PaletteMode.Commands, anchored: false); return true;
            case "toggle-sidebar": ToggleSidebar(); return true;
            case "zen-mode": ToggleZenMode(); return true;
            case "color-theme": ShowPalette(PaletteMode.Themes, anchored: false); return true;
            case "activity": ShowActivity(ActivityButton.Visibility == Visibility.Visible ? ActivityButton : MoreActionsButton); return true;
            case "fullscreen": ToggleFullScreen(); return true;
            case "settings": OpenSettings(null); return true;
            case "font-bigger": AdjustFontSize(+1); return true;
            case "font-smaller": AdjustFontSize(-1); return true;
            case "font-reset": AdjustFontSize(0); return true;
            case "cycle-focus": CycleFocus(+1); return true;
            case "cycle-focus-back": CycleFocus(-1); return true;
            case "rename-pane": BeginRenamePane(); return true;
            case "toggle-focus-hover": _settings.Update("panes", s => s.FocusFollowsMouse = !s.FocusFollowsMouse); return true;
            case "toggle-copy-on-select": _settings.Update("terminal", s => s.CopyOnSelect = !s.CopyOnSelect); return true;
            case "rename-session": _ = BeginRenameSessionAsync(); return true;
            case "close-session":
                if (CurrentHost is not { } kh || CurrentSession is not { } ks) return false;
                _ = KillSessionAsync(kh.Id, ks.Id); return true;
            case "add-host": ShowAddHost(null); return true;
            case "balance-panes":
                if (CurrentHost is not { } bh || CurrentSession is not { } bs || CurrentWindow is not { } bw) return false;
                _ = Command("balance", new { host = bh.Id, session = bs.Id, window = bw.Id }); return true;
            case "reconnect-host": if (CurrentHost is not { } rh) return false; RetryHost(rh.Id); return true;
            case "refresh-hosts": RefreshHosts(); return true;
        }
        if (action.StartsWith("tab-") && int.TryParse(action[4..], out int n)) { GoToTab(n); return CurrentSession is not null; }
        return false;
    }

    /// <summary>Opens a pane's find bar (Ctrl+Shift+F, the pane menu, the palette); false when the pane is not on screen.</summary>
    private bool OpenFind(ulong? pane)
    {
        if (pane is not { } p || !PaneArea.IsShown(p) || PaneArea.Card(p)?.PaneContent is not TerminalView view) return false;
        view.OpenFind();
        return true;
    }

    /// <summary>Ctrl+F6: tab strip → sidebar → panes (the accessibility path into the chrome).</summary>
    private void CycleFocus(int direction)
    {
        var stops = new Action?[]
        {
            Tabs.SelectedItem is TabViewItem tab ? () => tab.Focus(FocusState.Keyboard) : null,
            SidebarHost.Visibility == Visibility.Visible ? SidebarView.FocusList : null,
            FocusedPane is { } pane ? () => PaneArea.FocusContent(pane) : null,
        };
        int current = FocusIsIn(Tabs) ? 0 : FocusIsIn(SidebarHost) ? 1 : 2;
        for (int step = 1; step <= stops.Length; step++)
        {
            int i = ((current + direction * step) % stops.Length + stops.Length) % stops.Length;
            if (stops[i] is { } go) { go(); return; }
        }
    }
}
