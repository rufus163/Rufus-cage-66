// The page with the shield: starting, checking, a question, locked, or ready.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Row = System.Collections.Generic.Dictionary<string, object>;

class Home : Grid {
    public Action<string> Act; public string[][] Tiles = new string[0][]; public bool Ready;      // a tile: name, title, picture
    readonly Border shield = new Border { HorizontalAlignment = HorizontalAlignment.Center };
    readonly TextBlock title = Look.Text("", 26, "Text", true), info = Look.Text("", 13.5, "Dim");
    readonly FrameworkElement spin = Look.Spinner(22);
    readonly Button first = new Button { MinWidth = 120, IsDefault = true }, second = new Button { MinWidth = 90 }, more;
    readonly StackPanel buttons, rows = new StackPanel(), column = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(24, 16, 24, 16) };
    readonly WrapPanel grid = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center }; readonly ScrollViewer scroll;
    readonly StackPanel moreInside; string actFirst, actSecond; int count; bool open;

    public Home() {
        Look.Paint(this, BackgroundProperty, "Page"); title.TextAlignment = info.TextAlignment = TextAlignment.Center; info.MaxWidth = 540; info.LineHeight = 20; title.MaxWidth = 600; title.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
        first.Style = Look.Style("Main"); first.Click += (s, e) => Do(actFirst); second.Click += (s, e) => Do(actSecond);
        buttons = Look.Stack(true, 10, second, first); buttons.HorizontalAlignment = HorizontalAlignment.Center;
        moreInside = Look.Stack(true, 6, Look.Text("", 12.5, "Dim"), Look.Icon("down", 9, "Dim")); more = Look.Press(moreInside, () => { open = !open; List(); }, "Flat"); more.HorizontalAlignment = HorizontalAlignment.Center;
        scroll = new ScrollViewer { Content = rows, Width = 600, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        Action<FrameworkElement, double> add = (e, gap) => { e.Margin = new Thickness(0, column.Children.Count == 0 ? 0 : gap, 0, 0); column.Children.Add(e); };
        add(shield, 0); add(title, 14); add(info, 6); add(spin, 20); add(buttons, 22); add(grid, 24); add(more, 20); add(scroll, 8);
        Children.Add(new ScrollViewer { Content = column, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); Working("");
    }
    void Do(string what) { if (what != null && Act != null) Act(what); }
    static void Show(UIElement e, bool on) { e.Visibility = on ? Visibility.Visible : Visibility.Collapsed; }
    void Set(string on, string colour, string t, string i) {
        Ready = false; shield.Child = Look.Shield(on, colour, 84); title.Text = t; info.Text = i ?? ""; Show(info, !string.IsNullOrEmpty(i)); AutomationProperties.SetName(this, t);
        foreach (UIElement e in new UIElement[] { buttons, grid, more, scroll, spin }) Show(e, false);
    }
    void Buttons(string a, string x, string b = null, string y = null) { first.Content = a; actFirst = x; Show(second, b != null); second.Content = b ?? ""; actSecond = y; Show(buttons, true); }
    void List() {
        Show(scroll, open && count > 0); Show(more, count > 0); ((TextBlock)moreInside.Children[0]).Text = open ? "Hide the checks" : "Show all " + count + " checks"; ((TextBlock)moreInside.Children[1]).Text = open ? "\uE70E" : "\uE70D"; AutomationProperties.SetName(more, ((TextBlock)moreInside.Children[0]).Text);
    }

    public void Working(string s) { Set("none", "Grey", s, null); Show(spin, true); }
    public void Say(string t, string i, string b, string a) { Set("none", "Grey", t, i); if (b != null) Buttons(b, a); }
    public void Checking() { Set("lock", "Grey", "Checking", "Claude cannot go online until every check has passed."); Show(spin, true); rows.Children.Clear(); count = 0; Show(scroll, true); }
    public void Add(Row row) {
        string kind = J.Text(row, "kind"), s = J.Text(row, "text"); if (s == "" || count > 120) return; count++;
        bool wrong = kind == "look" || kind == "bad"; var t = Look.Text(s, 12.5, wrong ? "Text" : "Dim", wrong); var i = Look.Icon(kind == "ok" ? "ok" : kind == "look" ? "warning" : kind == "bad" ? "bad" : "info", 12, kind == "ok" ? "Green" : kind == "look" ? "Orange" : kind == "bad" ? "Red" : "Faint");
        i.Width = 26; i.VerticalAlignment = VerticalAlignment.Top; i.Margin = new Thickness(0, 3, 0, 0); var d = new DockPanel { Margin = new Thickness(6, 3, 14, 3) }; DockPanel.SetDock(i, Dock.Left); d.Children.Add(i); d.Children.Add(t);
        if (wrong) rows.Children.Insert(0, d); else rows.Children.Add(d);
    }
    public void Note(string s) { info.Text = s; Show(info, true); }
    static string Where(Row d) { return string.Join("  \u00B7  ", new[] { "place", "org", "ip" }.Select(k => J.Text(d, k)).Where(x => x != "")); }
    public void Open(Row d) {
        Set("ok", "Green", "Claude Cage is ready", "Every check passed. Claude sees the internet from here:\n" + Where(d)); Ready = true; grid.Children.Clear();
        foreach (var t in Tiles) {
            string what = t[0]; bool main = t == Tiles[0]; var icon = Look.Icon(t[2], 28); icon.HorizontalAlignment = HorizontalAlignment.Center; var word = new TextBlock { Text = t[1], FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
            var b = Look.Press(new StackPanel { Children = { icon, word } }, () => Do(what), main ? "Main" : null, t[1]); b.Width = 124; b.Height = 104; b.Padding = new Thickness(6); b.Margin = new Thickness(6); b.IsDefault = main; grid.Children.Add(b);
        }
        Show(grid, true); open = false; List();
    }
    public void Ask(Row d) {
        string pc = J.Text(d, "mac"), same = pc == "" ? "" : pc == J.Text(d, "ip") ? "\n\nYour PC has this address too. That is right if your VPN covers the whole PC; if your VPN is off, it is your own." : "\n\nYour PC itself has another address, " + pc + ".";
        Set("question", "Orange", "Is this your VPN?", "Websites would see Claude here:\n" + Where(d) + same + "\n\nYou are asked once for each VPN server\u2019s network."); Buttons("Yes, That Is My VPN", "yes", "No", "no"); open = false; List();
    }
    public void Locked(Row d) {
        string why = J.Text(d, "why"), say = why == "offline" ? "Your VPN does not answer. Connect it, and this goes on by itself." : why == "own" ? "Websites would see your own connection. Turn your VPN on, then check again."
            : why == "around" ? "Your VPN app sends some websites around the VPN. Switch it from Rule or Bypass to Global mode, then check again." : why == "leak" ? "Something got out that should not have, so it was locked again at once." : "Claude stays offline until every check passes. What did not pass is at the top.";
        Set("lock", "Red", "Locked", say); bool own = why == "own" && J.Text(d, "net") != ""; Buttons("Check Again", "check", own ? "But That Is My VPN" : null, "yes"); open = true; List();
    }
    public void Paused(string why) { Set("lock", "Orange", "Paused", why); Show(spin, true); Buttons("Check Now", "check"); }
}
