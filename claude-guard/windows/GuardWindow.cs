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
    readonly StackPanel top = new StackPanel(), list = new StackPanel(); readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) }; readonly HashSet<string> opened = new HashSet<string>(); State now; string shown = "", trouble; bool asking, looked; readonly string demo = Program.Option("--demo");

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] public static int Open() { var app = new Application(); app.DispatcherUnhandledException += (s, e) => { MessageBox.Show("Something went wrong: " + e.Exception.Message, "Claude Guard"); e.Handled = true; }; Look.Load(); return app.Run(new GuardWindow()); }
    public GuardWindow() {
        Title = "Claude Guard"; Width = 780; Height = 860; MinWidth = 560; MinHeight = 480; WindowStartupLocation = WindowStartupLocation.CenterScreen; Look.Paint(this, BackgroundProperty, "Back"); FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI"); UseLayoutRounding = true;
        using (var i = Program.Resource("icon.ico")) if (i != null) Icon = BitmapFrame.Create(i, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); SourceInitialized += (s, e) => Look.Title(this);
        var page = new DockPanel(); var head = new Border { Child = top, Padding = new Thickness(28, 20, 28, 12) }; DockPanel.SetDock(head, Dock.Top); page.Children.Add(head); page.Children.Add(new ScrollViewer { Content = new Border { Child = list, Padding = new Thickness(28, 4, 28, 24) }, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); Content = page;
        Loaded += (s, e) => Begin(); clock.Tick += (s, e) => Ask();
    }

    async void Begin() {
        if (demo != null) { if (demo == "setup" || demo == "update") Welcome(demo == "update" ? "0.9" : null); else { now = GuardTests.Demo(demo); if (Program.Option("--open") != null) foreach (var r in now.Rows.Where(r => r.Level < 2)) opened.Add(r.Group + r.Title); Paint(); } return; }
        if (!Setup.Placed) { if (Setup.Here != null && await Task.Run(() => Hash(Setup.Exe) == Hash(Program.Exe))) { Process.Start(Setup.Exe); Close(); return; } Welcome(Setup.Here); return; }
        Busy("Starting"); trouble = await Task.Run(() => Setup.Wake()); if (trouble != null) { Paint(); return; } clock.Start(); Ask();
    }
    static string Hash(string file) { try { using (var h = SHA256.Create()) using (var f = File.OpenRead(file)) return Convert.ToBase64String(h.ComputeHash(f)); } catch (IOException) { return file; } }

    // ---------- the first time ----------
    void Welcome(string older) {
        top.Children.Clear(); list.Children.Clear(); top.Children.Add(Look.Text("Claude Guard", 28, "Text", true)); top.Children.Add(Space(Look.Text("Opens the Claude app so that your VPN is its only way online, and so that it cannot find out your real address.", 15, "Dim"), 4, 6));
        foreach (var p in new[] { new[] { "\uE774", "Your VPN is the only way out", "If your VPN turns off, Claude has no internet. If its address changes to one you have not confirmed, Claude is paused." }, new[] { "\uE72E", "Closed to Claude", "Your IPv4 and IPv6 address, your router, your Wi-Fi, where you are, and your VPN app's own files." }, new[] { "\uE8B7", "Your files are open to Claude", "As to any program of yours. You can close keys, logins and history with a switch." }, new[] { "\uE713", "Nothing else changes", "Your settings, your other apps and your router stay as they are. IPv6 stays on." } }) list.Children.Add(Look.Panel(Line(Look.Tile(p[0], "Fine", 36), p[1], p[2], null)));
        list.Children.Add(Space(Look.Text("Why administrator rights? Claude gets a Windows account of its own, with a network of its own that has only one door: to your VPN app. Only Windows itself can make these, so a small service of Claude Guard does it. Claude itself gets fewer rights than your other programs, not more. Windows asks you once, now.", 13, "Dim"), 8, 0));
        var row = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) }; list.Children.Add(row); Button go = null; go = Look.Button(older == null ? "Set up" : "Update from " + older, "\uEA18", async () => { go.IsEnabled = false; string no = demo != null ? null : await Task.Run(() => Setup.Ask(true)); if (no == null && demo == null) { Process.Start(Setup.Exe); Close(); return; } go.IsEnabled = true; if (no != null) MessageBox.Show(this, "Claude Guard was not set up: " + no, "Claude Guard"); }, "Strong"); row.Children.Add(go);
        if (older != null) { var gone = Look.Button("Remove it instead", null, () => Remove(), "Link"); gone.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(gone); } go.Focus();
    }
    async void Remove() {
        if (MessageBox.Show(this, "Remove Claude Guard from this PC?\n\nThe account that Claude runs in goes with it, so Claude's sign-in here and chats that it keeps only on this PC are gone. Your own files stay as they are. Your own Claude app, if you have one, is not touched.", "Claude Guard", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        clock.Stop(); Busy("Removing Claude Guard"); string no = await Task.Run(() => Setup.Ask(false)); if (no != null) { MessageBox.Show(this, "Not removed: " + no, "Claude Guard"); Begin(); return; } MessageBox.Show(this, "Claude Guard is gone from this PC." + (Setup.Placed ? "" : " You can delete the file you downloaded too."), "Claude Guard"); Close();
    }

    // ---------- talking to the service ----------
    async void Ask() { if (asking) return; asking = true; try { await Send("state", null); } finally { asking = false; } if (!looked && now != null) { looked = true; if (!now.Checked && !now.Busy && !now.Running) Do("check", null); } }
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

    void Paint() {
        string key = (trouble ?? "") + (now == null ? "" : Talk.Json.Serialize(now)) + string.Join("|", opened); if (key == shown) return; shown = key; var focus = FocusManager.GetFocusedElement(this) as FrameworkElement; string had = focus == null ? "" : AutomationProperties.GetName(focus);
        top.Children.Clear(); list.Children.Clear(); if (trouble != null) { Head("Real", "\uEA39", "Claude Guard does not work", trouble); return; } if (now == null) return; var s = now;
        int red = s.Rows.Count(r => r.Level == 0), hints = s.Rows.Count(r => r.Level == 1); string small = hints == 0 ? "" : hints == 1 ? " One thing might be a risk, see below." : " " + hints + " things might be a risk, see below.";
        if (s.Problem != "" && !s.Busy && !s.Running) Note(s.Problem);
        if (s.Warn != "") Note(s.Warn); if (s.Code != "") Note(s.Code); bool app = s.Opened.Contains("claude"), shell = s.Opened.Contains("terminal");
        if (s.Running && s.Pause != "") {
            bool fresh = s.Pausing == "New", none = s.Pausing == "NoVpn"; Head(none ? "Hint" : "Real", none ? "\uEB5E" : "\uE769", none ? "Claude has no internet" : "Claude is paused", none ? "Your VPN does not answer. Claude goes on as soon as it is back." : fresh ? "Websites see Claude at an address that you have not confirmed: " + string.Join(", ", s.New) + ". If it is your VPN's, confirm it, and Claude goes on." : "Your VPN app would let Claude out with your real address. Turn your VPN on, or switch it to \"Global\", and Claude goes on.",
                fresh ? Look.Button(s.New.Count > 1 ? "These are my VPN's" : "This is my VPN", "\uE73E", () => { foreach (string a in s.New) Do("confirm", a.Split(' ')[0]); }, "Strong") : null, Look.Button("Close Claude", "\uE711", () => Do("stop", null)));
        }
        else if (s.Running) Head("Fine", "\uEA18", app ? "Claude is open, behind your VPN" : "Claude Code is open, behind your VPN", s.Passed + " connections went through your VPN" + (s.Refused > 0 ? ", " + s.Refused + " were refused" : "") + ". You can close this window; Claude stays protected.", Look.Button(app ? "Show Claude" : "Start Claude", app ? "\uE8A7" : "\uE768", () => Do("start", null), app || !shell ? "Strong" : "Plain"), Shell(s), Look.Button(app && shell ? "Close both" : app ? "Close Claude" : "Close the terminal", "\uE711", () => Do("stop", null)));
        else if (s.Busy) { Head("Grey", "\uE721", s.Phase == "" ? "Looking" : s.Phase, "This takes about a minute. Claude starts only if everything is closed."); var bar = new ProgressBar { Height = 4, IsIndeterminate = s.Percent < 0 && demo == null, Value = Math.Max(0, s.Percent), BorderThickness = new Thickness(0), Margin = new Thickness(0, 14, 0, 0) }; Look.Paint(Look.Paint(bar, ForegroundProperty, "Blue"), BackgroundProperty, "Line"); AutomationProperties.SetName(bar, "How far it is"); top.Children.Add(bar); }
        else if (s.Checked && s.Good) Head("Fine", "\uEA18", "Ready", "Your VPN is on, and Claude cannot find out your real address." + small, Look.Button("Start Claude", "\uE768", () => Do("start", null), "Strong"), Shell(s), Look.Button("Look again", "\uE72C", () => Do("check", null)));
        else if (s.Checked) Head("Real", "\uEB90", red == 1 ? "One thing to fix first" : red + " things to fix first", "Claude is not started while something is red." + small, Look.Button("Look again", "\uE72C", () => Do("check", null), "Strong"));
        else Head("Grey", "\uE721", "Not looked yet", "", Look.Button("Look", "\uE721", () => Do("check", null), "Strong"));

        if (!(s.Busy && s.Rows.Count == 0)) foreach (string g in new[] { Found.Vpn, Found.Net, Found.Files, Found.Out, Found.App, Found.Seen, Found.Sends }.OrderBy(g => s.Rows.Where(r => r.Group == g).Select(r => r.Level).DefaultIfEmpty(3).Min())) { var rows = s.Rows.Where(r => r.Group == g).OrderBy(r => r.Level).ToList(); if (rows.Count > 0 && !(g == Found.Vpn && s.Pause != "")) Section(g, rows); }
        if (s.Checked || s.Running) { Turns(s); Folders(s); Addresses(s); }
        var foot = new WrapPanel { Margin = new Thickness(-6, 14, 0, 0) }; if (s.Checked) foot.Children.Add(Look.Button("Copy report", null, () => { try { Clipboard.SetDataObject(Found.Text(s), true); MessageBox.Show(this, "Copied. The report has no addresses, names or serial numbers in it.", "Claude Guard"); } catch (System.Runtime.InteropServices.COMException) { MessageBox.Show(this, "Another program is using the clipboard. Try again.", "Claude Guard"); } }, "Link")); foot.Children.Add(Look.Button("Remove Claude Guard", null, Remove, "Link")); foot.Children.Add(Space(Look.Text("Version " + Program.Version + (s.When == "" ? "" : ", looked at " + s.When), 12.5, "Dim"), 4, 0)); list.Children.Add(foot);
        if (had != "") foreach (var b in All(this).OfType<ButtonBase>().Where(b => AutomationProperties.GetName(b) == had).Take(1)) b.Focus();
    }
    static IEnumerable<DependencyObject> All(DependencyObject o) { foreach (var c in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) { yield return c; foreach (var d in All(c)) yield return d; } }
    void Head(string colour, string glyph, string title, string text, params Button[] buttons) {
        top.Children.Add(Space((FrameworkElement)Line(Look.Tile(glyph, colour, 52), "", "", null), 0, 0)); var s = (StackPanel)((Grid)top.Children[top.Children.Count - 1]).Children[1]; s.Children.Clear(); var t = Look.Text(title, 24, "Text", true); AutomationProperties.SetLiveSetting(t, AutomationLiveSetting.Polite); s.Children.Add(t); if (text != "") s.Children.Add(Look.Text(text, 14, "Dim"));
        var row = new WrapPanel { Margin = new Thickness(66, 14, 0, 4) }; foreach (var b in buttons.Where(b => b != null)) { b.Margin = new Thickness(0, 0, 10, 6); row.Children.Add(b); } if (row.Children.Count > 0) top.Children.Add(row);
    }
    void Note(string text) { var b = Look.Paint(new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(14, 9, 14, 10), Margin = new Thickness(0, 0, 0, 14), Child = Look.Text(text, 13.5) }, Border.BackgroundProperty, "HintBack"); top.Children.Add(b); }

    void Section(string name, List<Row> rows) {
        list.Children.Add(Space(Look.Text(name, 15, "Text", true), 14, 6)); var all = new StackPanel(); var card = Look.Panel(all); card.Padding = new Thickness(0); list.Children.Add(card); bool first = true;
        foreach (var r in rows) {
            if (!first) all.Children.Add(Look.Paint(new Border { Height = 1 }, Border.BackgroundProperty, "Line")); first = false; string id = r.Group + r.Title; bool more = opened.Contains(id) || r.Level == 0; string value = r.Tags.Count > 0 ? string.Join(", ", r.Tags) : r.Value; if (!more && value.Length > 140) value = value.Substring(0, 140) + "...";
            var inside = new StackPanel(); inside.Children.Add(Line(Look.Tile(Look.Glyph((Level)r.Level), Colour(r.Level), 28), r.Title, value, Look.Icon(more ? "\uE70E" : "\uE70D", 11, "Dim"))); if (more) { if (r.Why != "") inside.Children.Add(Space(Look.Text(r.Why, 13), 8, 0)); if (r.Fix != "") inside.Children.Add(Space(Look.Text("What to do: " + r.Fix, 13, Colour(r.Level) == "Fine" ? "Dim" : "Text", r.Level == 0), 6, 0)); foreach (var t in inside.Children.OfType<TextBlock>()) t.Margin = new Thickness(42, t.Margin.Top, 20, 0); }
            var b = new Button { Style = Look.Style("Plain"), Content = inside, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(16, 10, 16, 11), BorderThickness = new Thickness(0) }; b.Template = Flat; AutomationProperties.SetName(b, r.Title); AutomationProperties.SetHelpText(b, Report.LevelName((Level)r.Level) + ". " + value); if (r.Level > 0) b.Click += (s, e) => { if (!opened.Remove(id)) opened.Add(id); Paint(); }; all.Children.Add(b);
            if (r.Do != "") { var act = Look.Button(r.DoName, "\uE73E", () => { var p = r.Do.Split(new[] { ' ' }, 2); Do(p[0], p.Length > 1 ? p[1] : null); }, r.Level == 0 ? "Strong" : "Plain"); act.HorizontalAlignment = HorizontalAlignment.Left; act.Margin = new Thickness(58, 0, 16, 14); all.Children.Add(act); }
        }
    }
    static readonly ControlTemplate Flat = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'><Border x:Name='o' Padding='{TemplateBinding Padding}' Background='Transparent' CornerRadius='7'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='o' Property='Background' Value='{DynamicResource Over}'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");

    /// Opens a terminal with Claude Code in a folder that you choose
    Button Shell(State s) {
        return Look.Button("Terminal with Claude Code...", "\uE756", () => { using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "In which folder should Claude Code work?", SelectedPath = s.Home, ShowNewFolderButton = true }) if (demo == null && d.ShowDialog() == System.Windows.Forms.DialogResult.OK) Do("terminal", d.SelectedPath); });
    }
    void Turns(State s) {
        if (s.Switches.Count == 0) return; list.Children.Add(Space(Look.Text("What you can open and close to Claude", 15, "Text", true), 14, 6)); var all = new StackPanel(); var card = Look.Panel(all); list.Children.Add(card); bool first = true;
        foreach (var t in s.Switches) { var x = t; if (!first) all.Children.Add(Space(Look.Paint(new Border { Height = 1 }, Border.BackgroundProperty, "Line"), 12, 12)); first = false; var b = Look.Button(x.Open ? "Close" : "Open", null, () => Do("switch", x.Id + (x.Open ? " closed" : " open"))); AutomationProperties.SetName(b, (x.Open ? "Close: " : "Open: ") + x.Title); all.Children.Add(Line(Look.Tile(x.Open ? "\uE785" : "\uE72E", x.Open ? "Hint" : "Fine", 28), x.Title + (x.Open ? ": open" : ": closed"), x.Text, b)); }
    }
    void Folders(State s) {
        list.Children.Add(Space(Look.Text("More folders for Claude", 15, "Text", true), 14, 6)); var all = new StackPanel(); list.Children.Add(Look.Panel(all)); all.Children.Add(Look.Text("Claude can already use your own folder and your other drives. If Windows says somewhere that Claude has no permission, give it that folder here.", 13, "Dim"));
        foreach (string f in s.Folders) { string folder = f; all.Children.Add(Space(Line(Look.Tile("\uE8B7", "Grey", 26), folder, null, Look.Button("Take back", null, () => Do("nofolder", folder), "Link")), 8, 0)); }
        var add = Look.Button("Give a folder to Claude...", "\uE710", () => { using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "Which folder may Claude read and change?", ShowNewFolderButton = true }) if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) Do("folder", d.SelectedPath); }); add.HorizontalAlignment = HorizontalAlignment.Left; add.Margin = new Thickness(0, 12, 0, 0); all.Children.Add(add);
    }
    void Addresses(State s) {
        if (s.Confirmed.Count == 0) return; list.Children.Add(Space(Look.Text("Addresses you confirmed as your VPN's", 15, "Text", true), 14, 6)); var all = new StackPanel(); list.Children.Add(Look.Panel(all)); all.Children.Add(Look.Text("Claude is only let out with one of these.", 13, "Dim")); foreach (string a in s.Confirmed) { string one = a; all.Children.Add(Space(Line(Look.Tile("\uE774", "Grey", 26), one, null, Look.Button("Forget", null, () => Do("forget", one), "Link")), 8, 0)); }
    }
}
