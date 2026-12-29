// The window: whether Claude can be opened, what was found, and the few things to decide. It has no special rights and asks the service.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

class GuardWindow : Window {
    readonly StackPanel top = new StackPanel(), list = new StackPanel(); readonly DockPanel foot = new DockPanel { LastChildFill = false }; readonly StackPanel steps = new StackPanel { Orientation = Orientation.Horizontal }; int step = -1; bool more; readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) }; readonly HashSet<string> opened = new HashSet<string>(); State now; string shown = "", trouble; bool asking, looked; readonly string demo = Program.Option("--demo");

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] public static int Open() { var app = new Application(); app.DispatcherUnhandledException += (s, e) => { MessageBox.Show("Something went wrong: " + e.Exception.Message, "Claude Guard"); e.Handled = true; }; Look.Load(); return app.Run(new GuardWindow()); }
    public GuardWindow() {
        Title = "Claude Guard"; Width = 780; Height = 860; MinWidth = 560; MinHeight = 480; WindowStartupLocation = WindowStartupLocation.CenterScreen; Look.Paint(this, BackgroundProperty, "Back"); FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI"); UseLayoutRounding = true;
        using (var i = Program.Resource("icon.ico")) if (i != null) Icon = BitmapFrame.Create(i, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); SourceInitialized += (s, e) => Look.Title(this);
        var page = new DockPanel(); var bar = Look.Paint(Look.Paint(new Border { Child = steps, Padding = new Thickness(28, 12, 28, 12), BorderThickness = new Thickness(0, 0, 0, 1) }, Border.BackgroundProperty, "Page"), Border.BorderBrushProperty, "Line"); DockPanel.SetDock(bar, Dock.Top); page.Children.Add(bar);
        var below = Look.Paint(Look.Paint(new Border { Child = foot, Padding = new Thickness(28, 12, 28, 12), BorderThickness = new Thickness(0, 1, 0, 0) }, Border.BackgroundProperty, "Page"), Border.BorderBrushProperty, "Line"); DockPanel.SetDock(below, Dock.Bottom); page.Children.Add(below);
        var head = new Border { Child = top, Padding = new Thickness(28, 18, 28, 10) }; DockPanel.SetDock(head, Dock.Top); page.Children.Add(head); page.Children.Add(new ScrollViewer { Content = new Border { Child = list, Padding = new Thickness(28, 4, 28, 24) }, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); Content = page;
        Loaded += (s, e) => Begin(); clock.Tick += (s, e) => Ask(); Activated += (s, e) => { if (clock.IsEnabled) Ask(); }; StateChanged += (s, e) => { if (clock.IsEnabled) Ask(); };
    }

    async void Begin() {
        if (demo != null) { if (demo == "setup" || demo == "update") Welcome(demo == "update" ? "0.9" : null); else { now = GuardTests.Demo(demo); if (Program.Option("--open") != null) { more = true; foreach (var r in now.Rows.Where(r => r.Level < 2)) opened.Add(r.Group + r.Title); } Paint(); } return; }
        if (!Setup.Placed) { if (Setup.Here != null && await Task.Run(() => Hash(Setup.Exe) == Hash(Program.Exe))) { Process.Start(Setup.Exe); Close(); return; } Welcome(Setup.Here); return; }
        Busy("Starting"); trouble = await Task.Run(() => Setup.Wake()); if (trouble != null) { Paint(); return; } clock.Start(); Ask();
    }
    static string Hash(string file) { try { using (var h = SHA256.Create()) using (var f = File.OpenRead(file)) return Convert.ToBase64String(h.ComputeHash(f)); } catch (IOException) { return file; } }

    // ---------- the first time ----------
    void Welcome(string older) {
        top.Children.Clear(); list.Children.Clear(); foot.Children.Clear(); steps.Children.Clear(); steps.Children.Add(Look.Text(older == null ? "Setting up" : "Updating", 13.5, "Dim")); top.Children.Add(Look.Text("Claude Guard", 28, "Text", true)); top.Children.Add(Space(Look.Text("Opens the Claude app so that your VPN is its only way online, and so that it cannot find out your real address.", 15, "Dim"), 4, 6));
        foreach (var p in new[] { new[] { "\uE774", "Your VPN is the only way out", "If your VPN turns off, Claude has no internet. If its address changes to one you have not confirmed, Claude is paused." }, new[] { "\uE72E", "Closed to Claude", "Your IPv4 and IPv6 address, your router, your Wi-Fi, where you are, and your VPN app's own files." }, new[] { "\uE8B7", "Your files are open to Claude", "On every drive, as to any program of yours. You can hide keys, logins and history with a switch." }, new[] { "\uE713", "Nothing else changes", "Your settings, your other apps and your router stay as they are. IPv6 stays on." } }) list.Children.Add(Look.Panel(Line(Look.Tile(p[0], "Fine", 36), p[1], p[2], null)));
        Kept_(older);
        list.Children.Add(Space(Look.Text("Why administrator rights? Claude gets a Windows account of its own, with a network of its own that has only one door: to your VPN app. Only Windows itself can make these, so a small service of Claude Guard does it. Claude itself gets fewer rights than your other programs, not more. Windows asks you once, now.", 13, "Dim"), 8, 0));
        var row = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) }; list.Children.Add(row); Button go = null; go = Look.Button(older == null ? "Set up" : "Update from " + older, "\uEA18", async () => { go.IsEnabled = false; string no = demo != null ? null : await Task.Run(() => Setup.Ask(true, place)); if (no == null && demo == null) { Process.Start(Setup.Exe); Close(); return; } go.IsEnabled = true; if (no != null) MessageBox.Show(this, "Claude Guard was not set up: " + no, "Claude Guard"); }, "Strong"); row.Children.Add(go);
        if (older != null) { var gone = Look.Button("Remove it instead", null, () => Remove(), "Link"); gone.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(gone); } go.Focus();
    }
    /// Which drive Claude is to be on, if there is more than one: the one that you chose before, or drive D:, so that the one with Windows stays free
    string place;
    void Kept_(string older) {
        var others = Store.Others(); if (others.Count == 0) return; string before = Kept.Text("move") ?? (Store.Place != null ? Store.Drive : Kept.Text("drive")); place = before != null && (before == Store.Drive || Store.Wrong(before) == null) ? before : Store.Wrong("D:") == null ? "D:" : Store.Own;      // one that it is on already stays, also if it cannot be read right now
        var all = Card("Where should Claude be kept?", "The Claude app, Claude Code and their data take 2 GB and more. On another drive they are in one folder, and drive " + Store.Own + " only gets the small part that Windows needs there." + (older != null && place != Store.Drive ? " What is on drive " + Store.Drive + " now is moved, with your sign-in, at the first check." : ""));
        foreach (string d in others.Concat(new[] { Store.Own })) {
            string drive = d, no = d == Store.Drive ? null : Store.Wrong(d), text = "Drive " + d + (d == Store.Own ? ", the one with Windows" : "") + (no == null ? ", " + Store.Size(Store.Free(d)) + " free" : ": cannot be used, " + no);
            var b = new RadioButton { Content = Look.Text(text, 14, no == null ? "Text" : "Dim"), IsChecked = d == place, IsEnabled = no == null, GroupName = "drive", VerticalContentAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(b, text); b.Checked += (s, e) => place = drive; Divide(all); all.Children.Add(new Border { Padding = new Thickness(16, 9, 16, 9), Child = b });
        }
    }
    async void Remove() {
        if (MessageBox.Show(this, "Remove Claude Guard from this PC?\n\nThe account that Claude runs in goes with it, so Claude's sign-in here and chats that it keeps only on this PC are gone. Your own files stay as they are. Your own Claude app, if you have one, is not touched.", "Claude Guard", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        clock.Stop(); Busy("Removing Claude Guard"); string no = await Task.Run(() => Setup.Ask(false)); if (no != null) { MessageBox.Show(this, "Not removed: " + no, "Claude Guard"); Begin(); return; } MessageBox.Show(this, "Claude Guard is gone from this PC." + (Setup.Also == "" ? "" : "\n\n" + Setup.Also) + (Setup.Placed ? "" : " You can delete the file you downloaded too."), "Claude Guard"); Close();
    }

    // ---------- talking to the service ----------
    /// Often only while something happens and you can see it
    void Pace() { int ms = WindowState == WindowState.Minimized ? 5000 : now == null || now.Busy || now.Code != "" || !now.Running && IsActive ? 700 : 2000; if (clock.Interval.TotalMilliseconds != ms) clock.Interval = TimeSpan.FromMilliseconds(ms); }
    async void Ask() { Pace(); if (asking) return; asking = true; try { await Send("state", null); } finally { asking = false; } if (!looked && now != null) { looked = true; if (!now.Checked && !now.Busy && !now.Running) Do("check", null); } }
    async void Do(string what, string about) { string no = await Send(what, about); if (no != null) MessageBox.Show(this, no, "Claude Guard"); }
    async Task<string> Send(string what, string about) {
        if (demo != null) return null; var q = new Dictionary<string, string> { { "do", what } }; if (about != null) q["what"] = about; string s = await Task.Run(() => { string t = Talk.Say(q); if (t == null && Setup.Wake() == null) t = Talk.Say(q); return t; });
        if (s == null) { trouble = "The service of Claude Guard does not answer: " + Talk.Why + ". Restart Windows, and if that does not help, set up Claude Guard again."; Paint(); return null; } trouble = null; var no = Talk.Json.DeserializeObject(s) as Dictionary<string, object>; object e; if (no != null && no.TryGetValue("error", out e)) return e as string; now = Talk.Json.Deserialize<State>(s); Paint(); return null;
    }

    // ---------- what it looks like ----------
    static FrameworkElement Space(FrameworkElement e, double above, double below) { e.Margin = new Thickness(e.Margin.Left, above, e.Margin.Right, below); return e; }
    static FrameworkElement Line(FrameworkElement tile, string title, string text, FrameworkElement right) {
        var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var s = new StackPanel { Margin = new Thickness(14, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center }; s.Children.Add(Look.Text(title, 14.5, "Text", true)); if (!string.IsNullOrEmpty(text)) s.Children.Add(Look.Text(text, 13, "Dim")); g.Children.Add(tile); Grid.SetColumn(s, 1); g.Children.Add(s); if (right != null) { right.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(right, 2); g.Children.Add(right); } return g;
    }
    static string Colour(int level) { return level == 0 ? "Real" : level == 1 ? "Hint" : "Fine"; }
    void Busy(string s) { now = new State { Busy = true, Phase = s, Percent = -1 }; shown = ""; Paint(); }
    static readonly string[] Names = { "Protections", "Check", "Open Claude" };
    void Go(int to) { step = to; if (to == 1 && now != null && !now.Checked && !now.Busy && !now.Running) Do("check", null); Paint(); }

    void Paint() {
        // where you are: with Claude open at the last page, and never there while something is red
        if (now != null && trouble == null) { var n = now; if (step < 0) { int at; step = demo != null && int.TryParse(Program.Option("--page") ?? "", out at) ? at - 1 : n.Running ? 2 : demo != null ? 1 : 0; } if (step == 2 && !n.Running && !n.Busy && !(n.Checked && n.Good)) step = 1; if (n.Running && n.Pause != "" && demo == null) step = 2; }
        string key = (trouble ?? "") + (now == null ? "" : Talk.Json.Serialize(now)) + string.Join("|", opened) + step + more; if (key == shown) return; shown = key; var focus = FocusManager.GetFocusedElement(this) as FrameworkElement; string had = focus == null ? "" : AutomationProperties.GetName(focus);
        top.Children.Clear(); list.Children.Clear(); foot.Children.Clear(); steps.Children.Clear(); if (trouble != null) { Head("Real", "\uEA39", "Claude Guard does not work", trouble); return; } if (now == null) return; var s = now;
        for (int i = 0; i < 3; i++) { if (i > 0) steps.Children.Add(Space(Look.Icon("\uE76C", 9, "Grey"), 0, 0)); var t = Look.Text((i + 1) + "  " + Names[i], 13.5, i == step ? "Text" : "Dim", i == step); t.Margin = new Thickness(i == 0 ? 0 : 12, 0, 12, 0); AutomationProperties.SetName(t, "Step " + (i + 1) + " of 3: " + Names[i] + (i == step ? ", this page" : "")); steps.Children.Add(t); }
        if (s.Problem != "" && !s.Busy && !s.Running) Note(s.Problem); if (s.Warn != "") Note(s.Warn); if (s.Loose) Note("Another Claude is open without protection: the one that you installed yourself. It can read your real addresses, and its connections may go around your VPN.", Look.Button("Close it now", null, () => Do("closeother", null))); if (s.Code != "") Note(s.Code);
        if (step == 0) Choose(s); else if (step == 1) Check(s); else Launch(s);
        if (had != "") foreach (var b in All(this).OfType<ButtonBase>().Where(b => AutomationProperties.GetName(b) == had).Take(1)) b.Focus();
    }
    static IEnumerable<DependencyObject> All(DependencyObject o) { foreach (var c in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) { yield return c; foreach (var d in All(c)) yield return d; } }
    void Head(string colour, string glyph, string title, string text, params Button[] buttons) {
        top.Children.Add(Space((FrameworkElement)Line(Look.Tile(glyph, colour, 52), "", "", null), 0, 0)); var s = (StackPanel)((Grid)top.Children[top.Children.Count - 1]).Children[1]; s.Children.Clear(); var t = Look.Text(title, 24, "Text", true); AutomationProperties.SetLiveSetting(t, AutomationLiveSetting.Polite); s.Children.Add(t); if (text != "") s.Children.Add(Look.Text(text, 14, "Dim"));
        var row = new WrapPanel { Margin = new Thickness(66, 14, 0, 4) }; foreach (var b in buttons.Where(b => b != null)) { b.Margin = new Thickness(0, 0, 10, 6); row.Children.Add(b); } if (row.Children.Count > 0) top.Children.Add(row);
    }
    void Note(string text, Button does = null) { FrameworkElement what = Look.Text(text, 13.5); if (does != null) { var s = new StackPanel(); s.Children.Add(what); does.HorizontalAlignment = HorizontalAlignment.Left; s.Children.Add(Space(does, 8, 2)); what = s; } var b = Look.Paint(new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(14, 9, 14, 10), Margin = new Thickness(0, 0, 0, 14), Child = what }, Border.BackgroundProperty, "HintBack"); top.Children.Add(b); }
    /// The buttons at the bottom: `left` ones, then the ones on the right
    void Foot(Button[] left, params Button[] right) {
        foreach (var b in left.Where(b => b != null)) { b.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(b, Dock.Left); foot.Children.Add(b); }
        foreach (var b in right.Where(b => b != null).Reverse()) { b.Margin = new Thickness(10, 0, 0, 0); DockPanel.SetDock(b, Dock.Right); foot.Children.Add(b); }
        var v = Look.Text("Version " + Program.Version, 12.5, "Dim"); v.VerticalAlignment = VerticalAlignment.Center; v.HorizontalAlignment = HorizontalAlignment.Center; v.Margin = new Thickness(10, 0, 10, 0); foot.LastChildFill = true; foot.Children.Add(v);
    }
    void Bar(State s) { var bar = new ProgressBar { Height = 4, IsIndeterminate = s.Percent < 0 && demo == null, Value = Math.Max(0, s.Percent), BorderThickness = new Thickness(0), Margin = new Thickness(0, 14, 0, 0) }; Look.Paint(Look.Paint(bar, ForegroundProperty, "Blue"), BackgroundProperty, "Line"); AutomationProperties.SetName(bar, "How far it is"); top.Children.Add(bar); }
    StackPanel Card(string title, string text = null) {
        if (title != null) list.Children.Add(Space(Look.Text(title, 15, "Text", true), 14, text == null ? 6 : 2)); if (text != null) list.Children.Add(Space(Look.Text(text, 13, "Dim"), 0, 8)); var all = new StackPanel(); var card = Look.Panel(all); card.Padding = new Thickness(0); list.Children.Add(card); return all;
    }
    static void Divide(StackPanel all) { if (all.Children.Count > 0) all.Children.Add(Look.Paint(new Border { Height = 1 }, Border.BackgroundProperty, "Line")); }

    // ---------- 1: what should be protected ----------
    void Choose(State s) {
        top.Children.Add(Look.Text("What should be protected?", 24, "Text", true)); top.Children.Add(Space(Look.Text("This only affects Claude. Your other apps, your router and this PC's settings stay as they are.", 14, "Dim"), 2, 0));
        if (s.Running) Note("Claude is open. Close it to change these.");
        foreach (string part in new[] { "A", "B" }) {
            var all = part == "A" ? Card("A. Against a ban, and for your privacy", "What Claude's servers see of your connection: your VPN's address, and never your real one. And where Claude thinks you are. This comes first, even where it costs a feature. No app can promise that an account is never banned, and Claude Guard does not disguise that you use a VPN.") : Card("B. Only for your privacy", "What Claude could read on this PC. Whatever would cost you a feature of Claude is off until you switch it on.");
            foreach (var t in s.Switches.Where(x => x.Part == part)) {
                var x = t; Divide(all); bool on = !x.Open; FrameworkElement right;
                if (x.Lock != "") { var l = new StackPanel { Orientation = Orientation.Horizontal }; l.Children.Add(Look.Icon("\uE72E", 12, "Dim")); var w = Look.Text("Always on", 12.5, "Dim"); w.Margin = new Thickness(6, 0, 0, 0); l.Children.Add(w); right = l; }
                else { var b = new ToggleButton { Template = Toggle, IsChecked = on, IsEnabled = !s.Running, Width = 40, Height = 20, Cursor = Cursors.Hand, FocusVisualStyle = Look.Style("Focus") }; AutomationProperties.SetName(b, x.Title); AutomationProperties.SetHelpText(b, on ? x.Text : "Off: " + x.Off); RoutedEventHandler turned = (o, e) => Do("switch", x.Id + (b.IsChecked == true ? " closed" : " open")); b.Checked += turned; b.Unchecked += turned; right = b; }      // not Click: a screen reader turns a switch without one
                var line = (Grid)Line(Look.Tile(on ? "\uE72E" : "\uE785", on ? "Fine" : "Hint", 30), x.Title, x.Text, right); if (!on) ((StackPanel)line.Children[1]).Children.Add(Space(Look.Text("Off: " + x.Off, 13, "Hint"), 3, 0)); else if (x.Lock.Contains(":")) ((StackPanel)line.Children[1]).Children.Add(Space(Look.Text(x.Lock + ".", 12.5, "Dim"), 3, 0));
                all.Children.Add(new Border { Padding = new Thickness(16, 11, 16, 12), Child = line });
            }
        }
        list.Children.Add(Space(Look.Text("Your files are not on this list: Claude can use them like any program of yours, on every drive. Only what a switch above hides, your VPN app's own files and what belongs to other people on this PC stay closed.", 13, "Dim"), 8, 0));
        if (Store.Others().Count > 0) {
            list.Children.Add(Space(Look.Text(Store.Place == null ? "The Claude app and its data are on drive " + Store.Own + ", the one with Windows." : "The Claude app and its data are on drive " + Store.Drive + ", in the folder " + Store.Place + ".", 13, "Dim"), 8, 0));
            if (!s.Running && !s.Busy && string.IsNullOrEmpty(s.Code)) foreach (string d in Store.Others().Concat(new[] { Store.Own }).Where(d => d != Store.Drive && Store.Wrong(d) == null)) { string drive = d; var b = Look.Button("Move it to drive " + d + " (" + Store.Size(Store.Free(d)) + " free)", null, () => { Do("place", drive); Go(1); }, "Link"); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(-6, 2, 0, 0); list.Children.Add(b); }
        }
        Foot(new[] { Look.Button("Remove Claude Guard", null, Remove, "Link") }, Look.Button("Next", "\uE72A", () => Go(1), "Strong"));
    }
    static readonly ControlTemplate Toggle = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ToggleButton'><Grid Background='Transparent'><Border x:Name='t' CornerRadius='10' BorderThickness='1' BorderBrush='{DynamicResource Grey}' Background='Transparent'/><Ellipse x:Name='k' Width='12' Height='12' Fill='{DynamicResource Grey}' HorizontalAlignment='Left' Margin='4,0,4,0'/></Grid><ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='t' Property='Background' Value='{DynamicResource Blue}'/><Setter TargetName='t' Property='BorderBrush' Value='{DynamicResource Blue}'/><Setter TargetName='k' Property='Fill' Value='{DynamicResource OnBlue}'/><Setter TargetName='k' Property='HorizontalAlignment' Value='Right'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");

    // ---------- 2: the check ----------
    void Check(State s) {
        var v = Found.Says(s); bool can = !s.Busy && (v.Kind == "safe" || v.Kind == "less") || s.Running; var news = s.Rows.Where(r => r.Level == 0 && r.Do.StartsWith("confirm ")).ToList();
        if (s.Busy) { Head("Grey", "\uE721", s.Phase == "" ? "Checking" : s.Phase, "This takes about a minute. Every way around the wall is tried, and Claude can only be opened if all are closed."); Bar(s); }
        else if (!s.Checked) Head("Grey", "\uE721", s.Running ? "Claude is open" : "Not checked yet", s.Running ? "The check runs before Claude is opened. To check again, close Claude first." : "", s.Running ? null : Look.Button("Check now", "\uE721", () => Do("check", null), "Strong"));
        else if (v.Kind == "ask") Head("Hint", "\uE774", v.Title, v.Text, Look.Button(news.Count > 1 ? "Yes, these are my VPN's" : "Yes, this is my VPN", "\uE73E", () => { foreach (var r in news) Do("confirm", r.Do.Substring(8)); }, "Strong"));
        else Head(v.Kind == "no" ? "Real" : v.Kind == "less" ? "Hint" : "Fine", v.Kind == "no" ? "\uEB90" : "\uEA18", v.Title, v.Text);
        if (!(s.Busy && s.Rows.Count == 0)) {
            if (s.Checked) { var all = Card("Your protections"); foreach (var g in Found.Guards(s)) { Divide(all); var w = Look.Text(g.Value, 13, Colour(g.Level), g.Level == 0); w.MaxWidth = 300; w.TextAlignment = TextAlignment.Right; all.Children.Add(new Border { Padding = new Thickness(16, 8, 16, 9), Child = Line(Look.Tile(Look.Glyph((Level)g.Level), Colour(g.Level), 24), g.Group + ". " + g.Title, null, w) }); } }
            Rows("To fix first", s.Rows.Where(r => r.Level == 0)); Rows("Does not work yet", s.Rows.Where(r => r.Level == 1 && r.Group == Found.Yours)); Rows("Might be a risk", s.Rows.Where(r => r.Level == 1 && !r.Chosen && r.Group != Found.Yours)); Rows("Open, as you chose", s.Rows.Where(r => r.Level == 1 && r.Chosen));
            var fine = s.Rows.Where(r => r.Level == 2).ToList(); if (fine.Count > 0) {
                var b = Look.Button((more ? "Not a risk: " : "Not a risk: " + fine.Count + " more"), more ? "\uE70E" : "\uE70D", () => { more = !more; Paint(); }, "Link"); if (more) AutomationProperties.SetName(b, "Not a risk: hide them"); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(-6, 14, 0, 0); list.Children.Add(b);
                if (more) foreach (string g in new[] { Found.Vpn, Found.Net, Found.Files, Found.Out, Found.App, Found.Seen, Found.Sends }) Rows(g, fine.Where(r => r.Group == g));
            }
        }
        Foot(new[] { Look.Button("Back", "\uE72B", () => Go(0)) }, s.Running || s.Busy ? null : Look.Button("Check again", "\uE72C", () => Do("check", null)), s.Checked ? Look.Button("Copy report", "\uE8C8", () => { try { Clipboard.SetDataObject(Found.Text(s), true); MessageBox.Show(this, "Copied. The report has no addresses, names or serial numbers in it.", "Claude Guard"); } catch (System.Runtime.InteropServices.COMException) { MessageBox.Show(this, "Another program is using the clipboard. Try again.", "Claude Guard"); } }) : null, Enabled(Look.Button("Continue", "\uE72A", () => Go(2), "Strong"), can));
    }
    static Button Enabled(Button b, bool on) { b.IsEnabled = on; return b; }
    void Rows(string name, IEnumerable<Row> which) {
        var rows = which.ToList(); if (rows.Count == 0) return; var all = Card(name);
        foreach (var r in rows) {
            Divide(all); string id = r.Group + r.Title; bool wide = opened.Contains(id) || r.Level == 0; string value = r.Tags.Count > 0 ? string.Join(", ", r.Tags) : r.Value; if (!wide && value.Length > 140) value = value.Substring(0, 140) + "...";
            var inside = new StackPanel(); inside.Children.Add(Line(Look.Tile(Look.Glyph((Level)r.Level), Colour(r.Level), 28), r.Title, value, Look.Icon(wide ? "\uE70E" : "\uE70D", 11, "Dim"))); if (wide) { if (r.Why != "") inside.Children.Add(Space(Look.Text(r.Why, 13), 8, 0)); if (r.Fix != "") inside.Children.Add(Space(Look.Text("What to do: " + r.Fix, 13, Colour(r.Level) == "Fine" ? "Dim" : "Text", r.Level == 0), 6, 0)); foreach (var t in inside.Children.OfType<TextBlock>()) t.Margin = new Thickness(42, t.Margin.Top, 20, 0); }
            var b = new Button { Style = Look.Style("Plain"), Content = inside, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(16, 10, 16, 11), BorderThickness = new Thickness(0) }; b.Template = Flat; AutomationProperties.SetName(b, r.Title); AutomationProperties.SetHelpText(b, Report.LevelName((Level)r.Level) + ". " + value); if (r.Level > 0) b.Click += (s, e) => { if (!opened.Remove(id)) opened.Add(id); Paint(); }; all.Children.Add(b);
            if (r.Do != "") { var act = Look.Button(r.DoName, "\uE73E", () => { var p = r.Do.Split(new[] { ' ' }, 2); Do(p[0], p.Length > 1 ? p[1] : null); }, r.Level == 0 ? "Strong" : "Plain"); act.HorizontalAlignment = HorizontalAlignment.Left; act.Margin = new Thickness(58, 0, 16, 14); all.Children.Add(act); }
        }
    }
    static readonly ControlTemplate Flat = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'><Border x:Name='o' Padding='{TemplateBinding Padding}' Background='Transparent' CornerRadius='7'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='o' Property='Background' Value='{DynamicResource Over}'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");

    // ---------- 3: Claude ----------
    void Launch(State s) {
        bool app = s.Opened.Contains("claude"), shell = s.Opened.Contains("terminal"), unpaused = s.Switches.Any(x => x.Id == "pause" && x.Open); int hints = s.Rows.Count(r => r.Level == 1 && r.Group != Found.Yours);
        if (s.Running && s.Pause != "") {
            bool fresh = s.Pausing == "New", none = s.Pausing == "NoVpn"; Head(none ? "Hint" : "Real", none ? "\uEB5E" : "\uE769", none ? "Claude has no internet" : "Claude is paused", none ? "Your VPN does not answer. Claude goes on as soon as it is back." : fresh ? "Websites see Claude at an address that you have not confirmed: " + string.Join(", ", s.New) + ". If it is your VPN's, confirm it, and Claude goes on." : "Your VPN app would let Claude out with your real address. Turn your VPN on, or switch it to \"Global\", and Claude goes on.",
                fresh ? Look.Button(s.New.Count > 1 ? "These are my VPN's" : "This is my VPN", "\uE73E", () => { foreach (string a in s.New) Do("confirm", a.Split(' ')[0]); }, "Strong") : null, Look.Button("Close Claude", "\uE711", () => Do("stop", null)));
        }
        else if (s.Running) Head("Fine", "\uEA18", app ? "Claude is open, behind your VPN" : "Claude Code is open, behind your VPN", "You can close this window; Claude stays protected.", Look.Button(app ? "Show Claude" : "Open Claude", app ? "\uE8A7" : "\uE768", () => Do("start", null), app || !shell ? "Strong" : "Plain"), Shell(s), Look.Button(app && shell ? "Close both" : app ? "Close Claude" : "Close the terminal", "\uE711", () => Do("stop", null)));
        else if (s.Busy) { Head("Grey", "\uE721", s.Phase == "" ? "Checking once more" : s.Phase, "Claude opens as soon as everything is closed."); Bar(s); }
        else Head("Fine", "\uEA18", "Ready", "Your VPN is on, and Claude cannot find out your real address." + (hints == 0 ? "" : hints == 1 ? " One thing might be a risk, see the check." : " " + hints + " things might be a risk, see the check."), Look.Button("Open Claude", "\uE768", () => Do("start", null), "Strong"), Shell(s));

        var sees = s.Rows.FirstOrDefault(r => r.Group == Found.Vpn && r.Title == Found.Sees); var all = Card("While Claude is open"); Action<string, string, string> say = (glyph, title, text) => { Divide(all); all.Children.Add(new Border { Padding = new Thickness(16, 9, 16, 10), Child = Line(Look.Tile(glyph, "Grey", 26), title, text, null) }); };
        say("\uE774", "Claude's servers see", sees == null ? "Your VPN's address, not your real one" : sees.Value + ", your VPN's address");
        say("\uE839", "Internet", "Only through your VPN app" + (s.Port > 0 ? ", at port " + s.Port : "") + (s.Running ? ". So far " + s.Passed + " connections went through" + (s.Refused > 0 ? ", " + s.Refused + " were refused" : "") : "") + ".");
        say("\uE72E", "Behind the wall", "The Claude app and the terminal with Claude Code, with every program that they start. Not a virtual machine: the ordinary Claude app, on your own desktop.");
        say("\uEB5E", "If your VPN drops", "Claude has no internet until it is back. " + (unpaused ? "If its address changes, Claude goes on, as you chose." : "If its address changes to one you have not confirmed, Claude is paused and this window asks you."));
        if (s.Version != "") say("\uE896", "The Claude app", "Version " + s.Version + ", from Anthropic. Claude Guard keeps it up to date at each check.");
        Folders(s); Addresses(s);
        Foot(new[] { Look.Button("Back", "\uE72B", () => Go(1)) }, Look.Button("Remove Claude Guard", null, Remove, "Link"));
    }
    /// Opens a terminal with Claude Code in a folder that you choose
    Button Shell(State s) {
        return Look.Button("Terminal with Claude Code...", "\uE756", () => { using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "In which folder should Claude Code work?", SelectedPath = s.Home, ShowNewFolderButton = true }) if (demo == null && d.ShowDialog() == System.Windows.Forms.DialogResult.OK) Do("terminal", d.SelectedPath); });
    }
    void Folders(State s) {
        var all = Card("Your files"); var inside = new StackPanel(); all.Children.Add(new Border { Padding = new Thickness(16, 12, 16, 14), Child = inside });
        inside.Children.Add(Look.Text("Claude can use the files that you can use: your own folder with Desktop, Documents and Downloads" + (s.Drives.Count > 0 ? ", and every drive of this PC (" + string.Join(", ", s.Drives) + ")" : ", and your other drives") + ". In Claude, choose a folder as in any other program.", 13.5));
        var shut = s.Rows.FirstOrDefault(r => r.Level == 1 && r.Group == Found.Yours); if (shut != null) inside.Children.Add(Space(Look.Text(shut.Title + " yet (" + Found.Lower(shut.Value) + "). Give Claude the folder that you want to work in:", 13, "Hint", true), 6, 0));
        else inside.Children.Add(Space(Look.Text("If Windows says somewhere that Claude has no permission, give it that folder here.", 13, "Dim"), 6, 0));
        // with the screen closed to Claude, Windows draws its window for choosing a folder as an empty frame
        if (s.Switches.Any(x => x.Id == "screen" && !x.Open)) inside.Children.Add(Space(Look.Text("The window for choosing a folder stays empty in Claude while \"Keep my screen from Claude\" is on. It is on the first page.", 13, "Hint", true), 6, 0));
        foreach (string f in s.Folders) { string folder = f; inside.Children.Add(Space(Line(Look.Tile("\uE8B7", "Grey", 26), folder, null, Look.Button("Take back", null, () => Do("nofolder", folder), "Link")), 8, 0)); }
        var add = Look.Button("Give a folder to Claude...", "\uE710", () => { using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "Which folder may Claude read and change?", ShowNewFolderButton = true }) if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) Do("folder", d.SelectedPath); }); add.HorizontalAlignment = HorizontalAlignment.Left; add.Margin = new Thickness(0, 12, 0, 0); inside.Children.Add(add);
    }
    void Addresses(State s) {
        if (s.Confirmed.Count == 0) return; var all = Card("Addresses you confirmed as your VPN's"); var inside = new StackPanel(); all.Children.Add(new Border { Padding = new Thickness(16, 12, 16, 14), Child = inside }); inside.Children.Add(Look.Text("Claude is only let out with one of these.", 13, "Dim")); foreach (string a in s.Confirmed) { string one = a; inside.Children.Add(Space(Line(Look.Tile("\uE774", "Grey", 26), one, null, Look.Button("Forget", null, () => Do("forget", one), "Link")), 8, 0)); }
    }
}
