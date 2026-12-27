// Claude Cage Native: only Claude, in a Windows window. The Linux desktop still runs underneath, because that is what keeps
// Claude from seeing your PC, but none of it shows: Claude fills the window, and dialogs, notifications, downloads and your
// folders are Windows' own. See macos/desktop/root/usr/local/lib/cage/bridge for the other end, and Sync.cs for the folders.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Path = System.IO.Path;
using Row = System.Collections.Generic.Dictionary<string, object>;

/// The page of one of your folders, or of all your files.
class FolderPage : Grid {
    public class Entry { public string Icon { get; set; } public object Tint { get; set; } public string File { get; set; } public string Sub { get; set; } public string One { get; set; } public string Two { get; set; } public string OneDoes { get; set; } public string TwoDoes { get; set; } public string Id; public Visibility OneShows { get { return One == null ? Visibility.Collapsed : Visibility.Visible; } } public Visibility TwoShows { get { return Two == null ? Visibility.Collapsed : Visibility.Visible; } } }
    public Action<string, string> Act;      // what, with which file or change
    public readonly Dictionary<string, List<string>> Named = new Dictionary<string, List<string>>();      // files Claude has that say what your account is called, by project
    readonly TextBlock name = Look.Text("", 24, "Text", true), path = Look.Text("", 12.5, "Dim"), state = Look.Text("", 13.5), empty = Look.Text("", 13, "Faint"); readonly Button undo, yes, no, leave, more; readonly StackPanel question;
    readonly RadioButton did = new RadioButton { Content = "What Claude Changed", IsChecked = true, GroupName = "which" }, kept = new RadioButton { Content = "Kept From Claude", GroupName = "which" }, others = new RadioButton { Content = "Other Folders", GroupName = "which" }; bool direct; readonly ListBox list = new ListBox(); Row project = new Row(); object[] changes = new object[0];

    public FolderPage() {
        Look.Paint(this, BackgroundProperty, "Page"); did.Style = kept.Style = others.Style = Look.Style("Half"); list.Style = Look.Style("Entries"); path.TextTrimming = TextTrimming.CharacterEllipsis;
        var bar = Look.Stack(true, 8, Look.Press("Open in Claude Code", () => Act("code", null)), Look.Press("Show in Explorer", () => Act("explorer", null)), leave = Look.Press("Disconnect\u2026", () => Act("remove", null)), more = Look.Press("Add a Folder\u2026", () => Act("place", null)));
        no = Look.Press("Keep Mine", () => Act((string)no.Tag, null), "Main"); yes = Look.Press("Delete Them Here Too", () => Act((string)yes.Tag, null)); question = Look.Stack(true, 8, no, yes);
        undo = Look.Press("Undo\u2026", Since); undo.HorizontalAlignment = HorizontalAlignment.Right; var half = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(3), HorizontalAlignment = HorizontalAlignment.Left, Child = Look.Stack(true, 2, did, kept, others) }; Look.Paint(half, Border.BackgroundProperty, "Over"); var middle = new Grid { Children = { half, undo } };
        did.Checked += (s, e) => Fill(); kept.Checked += (s, e) => Fill(); others.Checked += (s, e) => Fill(); empty.HorizontalAlignment = HorizontalAlignment.Center; empty.VerticalAlignment = VerticalAlignment.Center; empty.TextAlignment = TextAlignment.Center; empty.MaxWidth = 420;
        list.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, (RoutedEventHandler)((s, e) => { var b = (Button)e.OriginalSource; var x = b.DataContext as Entry; if (x != null) Act((string)b.Tag, x.Id ?? x.File); }));
        var top = Look.Stack(false, 10, name, path, state, question, bar, middle); path.Margin = new Thickness(0, 1, 0, 0); middle.Margin = new Thickness(0, 18, 0, 10); var all = new DockPanel { Margin = new Thickness(28, 20, 28, 24) }; DockPanel.SetDock(top, Dock.Top); all.Children.Add(top); all.Children.Add(new Grid { Children = { list, empty } }); Children.Add(all);
    }
    public void Kept() { kept.IsChecked = true; }
    public void Others() { others.IsChecked = true; }
    public void Show(Row p, object[] c) {
        project = p; changes = c ?? new object[0]; string t = J.Text(p, "trouble"), colour = "Text"; direct = J.True(p, "direct"); name.Text = J.Text(p, "project"); path.Text = direct ? "Your user folder, without what Windows and your apps keep about you" : J.Text(p, "path");
        leave.Visibility = direct ? Visibility.Collapsed : Visibility.Visible; more.Visibility = others.Visibility = direct ? Visibility.Visible : Visibility.Collapsed; if (!direct && others.IsChecked == true) did.IsChecked = true; int held = J.List(p, "held").Length; question.Visibility = Visibility.Collapsed;
        Action<string, string, string, string> ask = (a, x, b, y) => { no.Content = a; no.Tag = x; yes.Content = b; yes.Tag = y; question.Visibility = Visibility.Visible; };
        if (t.StartsWith("delete")) { state.Text = "Claude deleted " + t.Split('\t').Last() + " of these files. Delete them in your folder too? Until you say so, yours stay."; ask("Keep Mine", "delete-no", "Delete Them Here Too", "delete-yes"); colour = "Orange"; }
        else if (t == "missing") { state.Text = "Your folder is not where it was. If it is on another drive, connect it. Nothing is changed until it is back."; colour = "Orange"; }
        else if (t == "copy") { state.Text = "Claude\u2019s copy is gone. Your own folder was not touched."; ask("Give Claude a New Copy", "copy-again", "Disconnect\u2026", "remove"); colour = "Orange"; }
        else if (t == "away") { state.Text = "Connecting\u2026 If this stays, Show Log says why. Until then Claude gets copies of the files you choose."; colour = "Orange"; }
        else if (direct) state.Text = "Claude works in your real files, on this PC and in OneDrive. What it changes or deletes can be undone for 30 days." + (held > 0 ? "\nSome files Claude looked for were kept from it, because they may hold passwords or keys." : "");
        else state.Text = "Up to date. Claude has a copy of " + Math.Max(0, J.Number(p, "files")).ToString("N0") + " files" + (held > 0 ? "; " + held.ToString("N0") + " stay with you." : ".");
        List<string> n; if (question.Visibility != Visibility.Visible && Named.TryGetValue(J.Text(p, "project"), out n)) state.Text += "\nYour account name is written in " + string.Join(", ", n.Take(3)) + (n.Count > 3 ? " and " + (n.Count - 3) + " more" : "") + ".";
        Look.Paint(state, TextBlock.ForegroundProperty, colour); kept.Content = held > 0 ? "Kept From Claude (" + held.ToString("N0") + ")" : "Kept From Claude"; Fill();
    }
    void Fill() {
        if (list == null || undo == null) return; bool log = did.IsChecked == true; var rows = new List<Entry>(); Func<string, object> tint = c => FindResource(c);
        if (log) foreach (Row r in changes.OfType<Row>()) {
            string what = J.Text(r, "what"), from = J.Text(r, "from"); rows.Add(new Entry { Icon = what == "changed" ? "\uE70F" : what == "created" ? "\uE710" : what == "moved" ? "\uE72A" : "\uE74D", Tint = tint(what == "deleted" ? "Red" : what == "created" ? "Green" : "Blue"), File = J.Text(r, "file"), Id = J.Number(r, "id").ToString(), Sub = char.ToUpperInvariant((what + " ")[0]) + (what + " ").Substring(1) + (from == "" ? "" : "from " + from + " ") + Ago(J.Number(r, "id")), One = J.True(r, "undo") ? "Undo" : null, OneDoes = "undo" });
        } else if (others.IsChecked == true) {
            foreach (Row r in J.List(project, "places").OfType<Row>()) rows.Add(new Entry { Icon = "\uE8B7", Tint = tint("Blue"), File = J.Text(r, "name"), Sub = J.Text(r, "path"), One = J.True(r, "added") ? "Take Away" : null, OneDoes = "unplace" });
        } else {
            foreach (Row r in J.List(project, "held").OfType<Row>()) { string f = J.Text(r, "file"); bool git = f == ".git" || f.EndsWith("/.git"), never = J.True(r, "never"); rows.Add(new Entry { Icon = "\uE72E", Tint = tint("Dim"), File = f, Sub = Upper(J.Text(r, "why")), One = J.True(r, "claude") ? "Use Claude\u2019s Version" : null, OneDoes = "apply", Two = git && !direct || never ? null : "Share Anyway", TwoDoes = "share" }); }
            foreach (string f in J.List(project, "shared").OfType<string>()) rows.Add(new Entry { Icon = "\uE785", Tint = tint("Orange"), File = f, Sub = "Shared with Claude, because you said so", One = "Stop Sharing", OneDoes = "unshare" });
        }
        list.ItemsSource = rows; list.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Hidden; empty.Visibility = rows.Count > 0 ? Visibility.Hidden : Visibility.Visible; undo.Visibility = log && rows.Count > 0 ? Visibility.Visible : Visibility.Hidden;
        empty.Text = log ? "Nothing yet. What Claude changes" + (direct ? "" : " in this folder") + " shows up here, and can be undone." : others.IsChecked == true ? "Claude sees Desktop, Documents, Downloads, Pictures and everything else in your user folder. Here you can add folders from other drives." : "Nothing had to be kept from Claude here.";
    }
    static string Upper(string s) { return s == "" ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); }
    static readonly DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc); static double Now { get { return (DateTime.UtcNow - epoch).TotalMilliseconds; } }
    static string Ago(long ms) {
        double s = (Now - ms) / 1000; if (s < 10) return "just now"; if (s < 60) return (int)s + " seconds ago"; if (s < 3600) return s < 120 ? "a minute ago" : (int)(s / 60) + " minutes ago"; var t = epoch.AddMilliseconds(ms).ToLocalTime(); return t.Date == DateTime.Today ? "today at " + t.ToShortTimeString() : t.ToShortDateString() + " at " + t.ToShortTimeString();
    }
    void Since() {
        var m = new ContextMenu { PlacementTarget = undo, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom }; double now = Now, today = (DateTime.Today.ToUniversalTime() - epoch).TotalMilliseconds;
        foreach (var x in new[] { new KeyValuePair<string, double>("Everything From the Last 10 Minutes", now - 600000), new KeyValuePair<string, double>("Everything From the Last Hour", now - 3600000), new KeyValuePair<string, double>("Everything From Today", today) }) { string from = ((long)x.Value).ToString(); var i = new MenuItem { Header = x.Key }; i.Click += (s, e) => Act("undo-since", from); m.Items.Add(i); }
        m.IsOpen = true;
    }
}

class Alone : Cage {
    StackPanel side; Border left; string key = "home"; bool opening, reopen, keep, stopping; List<Row> windows = new List<Row>(); readonly Dictionary<string, Button> rows = new Dictionary<string, Button>();
    Action<string, string> added; HashSet<string> known; FileSystemWatcher downloads;
    System.Windows.Forms.NotifyIcon tray; Action clicked; long noted = -1; string listed = "";

    public Alone(string profile) : base(profile) {
        Width = Math.Min(1360, SystemParameters.WorkArea.Width); Height = Math.Min(880, SystemParameters.WorkArea.Height); MinWidth = 860; sync.Heard = Synced; bridge.Began = () => { windows.Clear(); List(); }; List();
    }
    protected override string[][] Tiles { get { return new[] { new[] { "claude", "Claude", "sparkle" }, new[] { "code", "Claude Code", "terminal" }, new[] { "browser", "Browser", "globe" }, new[] { "add", "Open Folder\u2026", "newfolder" } }; } }
    protected override UIElement Body() {
        side = new StackPanel { Margin = new Thickness(0, 4, 0, 8) };
        left = new Border { Width = 232, Child = new ScrollViewer { Content = side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } }; page = new FolderPage { Visibility = Visibility.Collapsed, Act = (what, x) => { if (key.StartsWith("p:")) Folder(key.Substring(2), what, x); } };
        var rest = new Border { BorderThickness = new Thickness(1, 1, 0, 0), Child = new Grid { Children = { stage, page } } }; Look.Paint(rest, Border.BorderBrushProperty, "Line"); var d = new DockPanel(); DockPanel.SetDock(left, Dock.Left); d.Children.Add(left); d.Children.Add(rest); return d;
    }
    protected override void Bars(bool on) { base.Bars(on); left.Visibility = on ? Visibility.Visible : Visibility.Collapsed; }

    // ---------- the list at the side ----------
    static bool Claude(Row w) { return J.Text(w, "app").ToLowerInvariant().Contains("anthropic.claude"); }
    void List() {
        var a = new List<string[]> { new[] { "home", "Home", "home" }, new[] { "claude", "Claude", "sparkle" }, new[] { "!code", "Claude Code", "terminal" }, new[] { "!browser", "Browser", "globe" }, new[] { null, "Files" } };      // key, title, picture, window to close
        if (projects.ContainsKey(Mine)) a.Add(new[] { "p:" + Mine, Mine, "pc" });
        foreach (string n in projects.Keys.Where(x => x != Mine).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)) a.Add(new[] { "p:" + n, n, J.Text(projects[n], "trouble") != "" ? "warning" : "folder" });
        if (!AllFiles) a.Add(new[] { "!add", "Open Folder\u2026", "add" }); var w = windows.Where(x => !Claude(x) && J.Text(x, "title") != "").ToList(); if (w.Count > 0) a.Add(new[] { null, "Open" });
        foreach (var x in w) a.Add(new[] { "!w:" + J.Number(x, "id"), J.Text(x, "title").Replace(" - Google Chrome", ""), J.Text(x, "app").ToLowerInvariant().Contains("chrom") ? "globe" : "window", J.Number(x, "id").ToString() });
        string now = string.Join("\n", a.Select(x => string.Join("\t", x))); if (now != listed) {
            listed = now; side.Children.Clear(); rows.Clear();
            foreach (var x in a) {
                if (x[0] == null) { var h = Look.Text(x[1], 12, "Faint", true); h.Margin = new Thickness(18, 16, 0, 5); side.Children.Add(h); continue; }
                string k = x[0]; var g = new DockPanel { Margin = new Thickness(12, 0, 6, 0) }; var i = Look.Icon(x[2], 15); i.Width = 18; DockPanel.SetDock(i, Dock.Left); g.Children.Add(i);
                if (x.Length > 3) { long id = long.Parse(x[3]); var c = Look.Press(Look.Icon("close", 9, "Dim"), () => bridge.Tell("close", id), "Flat", "Close " + x[1]); c.Padding = new Thickness(7); c.Click += (s, e) => e.Handled = true; DockPanel.SetDock(c, Dock.Right); g.Children.Add(c); }
                g.Children.Add(new TextBlock { Text = x[1], TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 4, 0) }); var b = Look.Press(g, () => Go(k), "Row", x[1]); b.ToolTip = x[1].Length > 24 ? x[1] : null; rows[k] = b; side.Children.Add(b);
            }
        }
        Mark();
    }
    void Mark() {      // the page shown, or the browser's row while that is in front
        string k = key, title = key.StartsWith("p:") ? key.Substring(2) : key == "claude" ? "Claude" : Heading; var f = windows.FirstOrDefault(w => J.True(w, "front"));
        if (key == "claude" && f != null && !Claude(f) && rows.ContainsKey("!w:" + J.Number(f, "id"))) { k = "!w:" + J.Number(f, "id"); title = J.Text(f, "title").Replace(" - Google Chrome", ""); }
        foreach (var r in rows) r.Value.Tag = r.Key == k ? "on" : null; Title = title;
    }
    void Go(string k) {
        later = null; if (k == "claude") Act(k); else if (k == "!add") AddFolder(); else if (k == "!code") Act("code"); else if (k == "!browser") Act("browser");
        else if (k.StartsWith("!w:")) { if (!unlocked) { Turn("home"); return; } bridge.Tell("activate", long.Parse(k.Substring(3))); Turn("claude"); } else Turn(k);
    }
    void Turn(string k) {
        key = k; bool p = k.StartsWith("p:"); page.Visibility = p ? Visibility.Visible : Visibility.Collapsed; stage.Visibility = p ? Visibility.Collapsed : Visibility.Visible; wanted = k == "claude";
        if (p) { string n = k.Substring(2); Shown(n); Keeper(n).Say("log\t" + Word(n)); } else { if (!wanted && unlocked && !aside && !home.Ready) home.Open(last); Reveal(wanted); if (wanted && unlocked && web == null) Open(); } Mark();
    }
    protected override bool Showing(string n) { return key.Equals("p:" + n, StringComparison.OrdinalIgnoreCase); }
    protected override void ShowMine(bool kept) { Turn("p:" + Mine); if (kept) page.Kept(); }
    protected override void Shield() { Turn("home"); }
    string later;      // what you pressed while everything was still being checked
    protected override async void Act(string what) {
        if (what == "add") { AddFolder(); return; }
        if (what == "code") { if (unlocked) Terminal(null); else Turn("home"); return; }
        if (what != "claude" && what != "browser") { base.Act(what); return; }
        if (!unlocked) { Turn("home"); later = what; return; } later = null; if (aside) Take(); bool wait = windows.Count == 0; if (wait) opening = true; Launch(what); Turn("claude"); if (!wait) return;
        await Task.Delay(25000); if (opening) { opening = false; Reveal(wanted); }
    }
    protected override void Reveal(bool on) { if (on && unlocked && opening && windows.Count == 0) { base.Reveal(false); home.Working("Opening\u2026"); } else base.Reveal(on); }      // nothing to see until the first window is there
    protected override void Opened() { KeepFiles(); sync.Start(); WatchDownloads(); if (later != null) Act(later); else if (wanted && windows.Count == 0) Act("claude"); }      // your folders go on being looked after when it is locked: that has nothing to do with the internet

    // ---------- your folders ----------
    protected override void Filed(Row d) { base.Filed(d); if (d.ContainsKey("files")) List(); }
    protected override void Switched() { base.Switched(); List(); if (!projects.ContainsKey(Mine) && Showing(Mine)) Turn("home"); }
    protected override void Notice(string title, string text, Action then) { Notify(title, text, -2, then); }
    void Synced(Row d) {
        string n = J.Text(d, "project");
        if (d.ContainsKey("files")) { projects[n] = d; List(); Shown(n); }
        else if (d.ContainsKey("log")) { n = J.Text(d, "log"); changes[n] = J.List(d, "changes"); Shown(n); }
        else if (d.ContainsKey("mentions")) { List<string> l; if (!page.Named.TryGetValue(n, out l)) page.Named[n] = l = new List<string>(); string f = J.Text(d, "mentions"); if (l.Count < 5000 && !l.Contains(f)) l.Add(f); }
        else if (d.ContainsKey("change")) Changed(n);
        else if (d.ContainsKey("added")) { var a = added; added = null; if (a != null) a(J.Text(d, "added"), null); }
        else if (d.ContainsKey("removed")) { n = J.Text(d, "removed"); projects.Remove(n); page.Named.Remove(n); List(); if (Showing(n)) Turn("home"); }
        else if (d.ContainsKey("error")) { var a = added; added = null; if (a != null) a(null, J.Text(d, "error")); else Alert("That did not work", J.Text(d, "error")); }
    }
    static bool Within(string p, string folder) { return (p + "\\").StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }
    string ProjectAt(string p) { return projects.Where(x => x.Key != Mine && Within(p, J.Text(x.Value, "path"))).Select(x => x.Key).FirstOrDefault(); }
    /// What this place is called in the cage, if it is in a connected folder or the shared one.
    string InCage(string p) {
        string n = ProjectAt(p); if (n != null) return "/workspace/Projects/" + n + p.Substring(J.Text(projects[n], "path").TrimEnd('\\').Length).Replace('\\', '/'); return Shared != null && Within(p, Shared) ? "/workspace" + p.Substring(Shared.Length).Replace('\\', '/') : null;
    }
    protected override void Connect(string folder, Action<string> then) {      // gives the folder's place in the cage
        string path = Disk.Real(folder) ?? folder, there = InCage(path); if (there != null) { then(there); return; }
        if (!Sure("Let Claude work in \u201c" + Path.GetFileName(path.TrimEnd('\\')) + "\u201d?", "Claude gets its own copy of this folder. What it changes there appears in yours within a second, and you can undo it.\n\nPasswords, keys and Git\u2019s own files stay on your PC. Claude never learns where the folder is, or your account name.", "Connect")) { then(null); return; }
        added = (name, why) => { if (why != null) Dispatcher.BeginInvoke((Action)(() => Alert("That folder cannot be connected", why))); then(name == null ? null : "/workspace/Projects/" + name); }; sync.Start(); sync.Say("add\t" + Word(path));
    }
    protected override void AddFolder() { if (direct) { base.AddFolder(); return; } string f = Pick("Choose the folder Claude should work in"); if (f != null) Opened(f); }
    void Opened(string folder) { Connect(folder, there => { if (there != null && there.StartsWith("/workspace/Projects/")) Turn("p:" + there.Substring(20).Split('/')[0]); }); }
    protected override void SendFiles(List<string> files, bool paste) { if (!direct && files.Count == 1 && Directory.Exists(files[0])) Opened(files[0]); else base.SendFiles(files, paste); }

    // ---------- from inside the cage ----------
    protected override async void Hear(Row d) {
        base.Hear(d);
        if (d.ContainsKey("windows")) {
            bool had = windows.Count > 0; windows = J.List(d, "windows").OfType<Row>().Where(w => J.Number(w, "id") >= 0).Take(30).ToList(); List();
            if (windows.Count > 0 && opening) { opening = false; await Task.Delay(400); Reveal(wanted); }      // it has drawn itself by then
            else if (had && windows.Count == 0 && key == "claude" && unlocked && !aside) Turn("home");      // the last one was closed
        } else if (J.Number(d, "dialog") >= 0) Ask(d);
        else if (J.Number(d, "notify") >= 0) { if (IsActive && shown) return; long n = J.Number(d, "notify"); Notify(J.Text(d, "title") == "" ? "Claude" : J.Text(d, "title"), J.Text(d, "text"), n, () => { Front(); if (unlocked) Turn("claude"); bridge.Tell("clicked", n); }); }      // not while you are looking at it
        else if (J.Number(d, "unnotify") >= 0) { if (J.Number(d, "unnotify") == noted) tray.Visible = false; }
        else if (d.ContainsKey("reveal")) { var at = J.List(d, "reveal").OfType<string>().Select(OnPc).Where(x => x != null && (File.Exists(x) || Directory.Exists(x))).ToArray(); if (at.Length > 0) Explorer(at, true); }
    }
    string OnPc(string p) {      // /workspace/... or /home/me/... as Windows calls it; for a connected folder, your own one
        if (p.Split('/').Contains("..") || p.IndexOfAny("\\:*?\"<>|".ToCharArray()) >= 0) return null;
        if (p.StartsWith("/home/me/") && projects.ContainsKey(Mine)) { var w = p.Substring(9).Split('/'); var at = J.List(projects[Mine], "places").OfType<Row>().FirstOrDefault(x => J.Text(x, "name").Equals(w[0], StringComparison.OrdinalIgnoreCase)); return string.Join("\\", at == null ? new[] { J.Text(projects[Mine], "path").TrimEnd('\\') }.Concat(w) : new[] { J.Text(at, "path").TrimEnd('\\') }.Concat(w.Skip(1))); }
        if (!p.StartsWith("/workspace/") || Shared == null) return null; var c = p.Substring(11).Split('/'); Row q;
        return c.Length > 1 && c[0] == "Projects" && projects.TryGetValue(c[1], out q) ? string.Join("\\", new[] { J.Text(q, "path").TrimEnd('\\') }.Concat(c.Skip(2))) : Shared + "\\" + string.Join("\\", c);
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr ILCreateFromPathW(string path);
    [DllImport("shell32.dll")] static extern IntPtr ILFindLastID(IntPtr id);
    [DllImport("shell32.dll")] static extern void ILFree(IntPtr id);
    [DllImport("shell32.dll")] static extern int SHOpenFolderAndSelectItems(IntPtr folder, uint count, IntPtr[] items, uint flags);
    internal static void Explorer(string[] paths, bool select) {      // opens the folder, never the file
        if (!select) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + paths[0] + "\"") { UseShellExecute = false }); } catch (System.ComponentModel.Win32Exception) { } return; }
        IntPtr folder = ILCreateFromPathW(Path.GetDirectoryName(paths[0])); var items = paths.Where(p => Path.GetDirectoryName(p) == Path.GetDirectoryName(paths[0])).Select(ILCreateFromPathW).ToArray(); if (folder != IntPtr.Zero && items.All(i => i != IntPtr.Zero)) SHOpenFolderAndSelectItems(folder, (uint)items.Length, items.Select(ILFindLastID).ToArray(), 0); ILFree(folder); foreach (var i in items) ILFree(i);
    }

    void Ask(Row d) {      // a file dialog of Claude or the browser, as Windows' own
        long n = J.Number(d, "dialog"); string kind = J.Text(d, "kind"), title = J.Text(d, "title"); bool folder = J.True(d, "folder"); Action<IEnumerable<string>> answer = p => bridge.Say("{\"dialog\":" + n + "," + J.Write("paths", p == null || !p.Any() ? null : p.ToArray()).Substring(1));
        if (!shown || modal > 0) { answer(null); return; }      // only while you are looking at it
        var names = J.List(d, "names").OfType<string>().Select(x => Regex.Replace(x.Split('/', '\\').Last(), "[\\x00-\\x1f<>:\"|?*]", "_")).Where(x => x != "").ToList(); string box = "Outbox/" + Guid.NewGuid().ToString("N").Substring(0, 8); modal++;
        try {
            if (kind == "open" && folder) { string f = FolderDialog.Show(this, "Choose the folder Claude should work in", null); if (f == null) answer(null); else Give(f, there => answer(there == null ? null : new[] { there })); return; }
            if (kind == "open") { var o = new OpenFileDialog { Title = direct ? "Choose what Claude should have" : "Claude gets a copy of what you choose", Multiselect = J.True(d, "many"), Filter = Filter(J.List(d, "kinds")) }; if (o.ShowDialog(this) == true) Hand(o.FileNames, answer); else answer(null); return; }
            if (direct && names.Count > 0 && !AskWhere && front.Contains("anthropic.claude")) {      // what you download in Claude goes to Downloads, like everywhere else
                var to = new List<string>(); foreach (string x in names) { string t = x; for (int i = 1; to.Contains(t, StringComparer.OrdinalIgnoreCase) || File.Exists(Path.Combine(Known.Downloads, t)) || Directory.Exists(Path.Combine(Known.Downloads, t)); i++) t = Path.GetFileNameWithoutExtension(x) + " (" + i + ")" + Path.GetExtension(x); to.Add(t); }
                Into(Known.Downloads, to, box, false, answer); return;
            }
            if (kind == "save-all") { string f = FolderDialog.Show(this, "Choose where to save", Known.Downloads); if (f == null) answer(null); else Into(f, names, box, false, answer); return; }
            string first = names.FirstOrDefault() ?? ""; var s = new SaveFileDialog { FileName = first, InitialDirectory = Known.Downloads, OverwritePrompt = true, Filter = Path.GetExtension(first) == "" ? "All files|*.*" : Path.GetExtension(first).Substring(1).ToUpperInvariant() + " file|*" + Path.GetExtension(first) + "|All files|*.*" };
            if (s.ShowDialog(this) != true) { answer(null); return; } Into(Path.GetDirectoryName(s.FileName), new List<string> { Path.GetFileName(s.FileName) }, box, true, answer);
        } finally { modal--; }
    }
    async void Into(string dir, List<string> names, string box, bool replace, Action<IEnumerable<string>> answer) {      // the program writes to the place itself where it can; elsewhere it writes into the shared folder, and the file is fetched from there
        string at = (await Where(new[] { dir }))[0]; if (at != null) { answer(names.Select(x => at + "/" + x)); return; }
        answer(names.Select(x => "/workspace/" + box + "/" + x)); foreach (string x in names) Fetch(box + "/" + x, Path.Combine(dir, x), replace);
    }
    static string Filter(object[] kinds) {      // "Images", with *.[pP][nN][gG] or image/png, as Windows wants it
        var all = new List<string>();
        foreach (Row k in kinds.OfType<Row>()) {
            var ends = J.List(k, "match").OfType<string>().Select(m => Regex.Replace(m, @"\[(.)[^\]]*\]", "$1").ToLowerInvariant()).SelectMany(m => m.StartsWith("*") ? new[] { m } : m.EndsWith("/*") ? (m == "image/*" ? "*.png *.jpg *.jpeg *.gif *.webp *.bmp *.tif *.tiff *.heic *.svg" : "*.*").Split(' ') : new[] { OfType(m) }).Where(m => m != null && Regex.IsMatch(m, @"^\*(\.[\w.*+-]+)?$")).Distinct().Take(80).ToList();
            if (ends.Count > 0) all.Add(Regex.Replace(J.Text(k, "name") == "" ? "Files" : J.Text(k, "name"), "[|\\x00-\\x1f]", " ") + "|" + string.Join(";", ends));
        }
        if (!all.Any(x => x.EndsWith("|*.*") || x.EndsWith("|*"))) all.Add("All files|*.*"); return string.Join("|", all);
    }
    static string OfType(string mime) { try { using (var k = Registry.ClassesRoot.OpenSubKey(@"MIME\Database\Content Type\" + mime)) { string e = k == null ? null : k.GetValue("Extension") as string; return e == null ? null : "*" + e.ToLowerInvariant(); } } catch (System.Security.SecurityException) { return null; } }
    async void Hand(string[] files, Action<IEnumerable<string>> then) {      // what Claude can see already is used where it is, everything else as a copy
        var there = new List<string>(); var copy = new List<string>(); var seen = await Where(files);
        for (int i = 0; i < files.Length; i++) { string f = files[i]; if (seen[i] != null) { there.Add(seen[i]); continue; } string real = Disk.Real(f) ?? f, c = InCage(real); if (c != null && File.Exists(Shared + c.Substring(10).Replace('/', '\\'))) there.Add(c); else copy.Add(f); }
        if (copy.Count > 0) { var r = await Command.Run(profile, null, new[] { "sync", "put" }.Concat(copy).ToArray()); var put = r.Value.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("/workspace/")).ToList(); there.AddRange(put); if (put.Count < copy.Count) Alert("Not everything could be copied into the cage", string.Join("\n", r.Value.Split('\n').Where(l => !l.StartsWith("/workspace/")))); }
        then(there);
    }
    async void Fetch(string rel, string to, bool replace) {      // once the program in there has finished writing
        string p = Shared + "\\" + rel.Replace('/', '\\'); long was = -1;
        for (int i = 0; i < 1200; i++) {
            await Task.Delay(700); long size = -1; var f = new FileInfo(p); try { if (f.Exists && (f.Attributes & FileAttributes.ReparsePoint) == 0 && !File.Exists(p + ".crdownload") && (DateTime.UtcNow - f.LastWriteTimeUtc).TotalSeconds > 0.6) size = f.Length; } catch (IOException) { }
            if (size < 0 || size != was) { was = size; continue; }
            string dir = Path.Combine(Path.GetTempPath(), "cage-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
            try {
                var r = await Command.Run(profile, null, "sync", "take", rel, dir); string got = Placed(r); if (got == null) { Alert("The file could not be saved", r.Value); return; }
                if (File.Exists(to)) { if (replace) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(to, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); else for (int k = 2; File.Exists(to); k++) to = Path.Combine(Path.GetDirectoryName(to), Path.GetFileNameWithoutExtension(rel.Split('/').Last()) + " " + k + Path.GetExtension(to)); }
                File.Move(got, to);      // you chose Replace; the old one is in the Recycle Bin
            } catch (Exception e) { Alert("The file could not be saved", e.Message); } finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
            return;
        }
    }
    static string Placed(KeyValuePair<int, string> r) { return r.Key != 0 ? null : r.Value.Split('\n').Select(l => l.Trim()).LastOrDefault(l => Regex.IsMatch(l, @"^([A-Za-z]:\\|\\\\)")); }      // the last line, where `sync take` says where the file is

    // ---------- downloads: a copy goes to your own Downloads folder, as with any other app ----------
    HashSet<string> InDownloads() {
        try { return new HashSet<string>(Directory.GetFiles(Shared + "\\Downloads").Select(Path.GetFileName).Where(f => !f.StartsWith(".") && !new[] { ".crdownload", ".part", ".tmp", ".download", ".blocked" }.Contains(Path.GetExtension(f).ToLowerInvariant()))); } catch (IOException) { return new HashSet<string>(); }
    }
    void WatchDownloads() {
        if (downloads != null || Shared == null || !Directory.Exists(Shared + "\\Downloads")) return; known = InDownloads();
        try { downloads = new FileSystemWatcher(Shared + "\\Downloads") { NotifyFilter = NotifyFilters.FileName }; Action look = () => Dispatcher.BeginInvoke((Action)(() => { var now = InDownloads(); known.IntersectWith(now); foreach (string f in now.Where(x => known.Add(x)).ToList()) Arrived(f); })); downloads.Created += (s, e) => look(); downloads.Renamed += (s, e) => look(); downloads.Deleted += (s, e) => look(); downloads.EnableRaisingEvents = true; } catch (IOException) { downloads = null; } catch (ArgumentException) { downloads = null; }
    }
    async void Arrived(string name) {
        long was = -1; for (int i = 0; i < 900; i++) {
            await Task.Delay(1000); var f = new FileInfo(Shared + "\\Downloads\\" + name); if (!f.Exists) { known.Remove(name); return; } if ((f.Attributes & FileAttributes.ReparsePoint) != 0) return; if (f.Length != was || f.Length == 0) { was = f.Length; continue; }
            string to = Placed(await Command.Run(profile, null, "sync", "take", "Downloads/" + name, Known.Downloads)); if (to != null) Notify("Saved to your Downloads", Path.GetFileName(to), -2, () => Explorer(new[] { to }, true)); return;
        }
    }

    // ---------- notifications ----------
    void Notify(string title, string text, long n, Action click) {
        if (tray == null) {
            tray = new System.Windows.Forms.NotifyIcon { Icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location), Text = Program.Name };
            tray.BalloonTipClicked += (s, e) => { tray.Visible = false; if (clicked != null) clicked(); }; tray.BalloonTipClosed += (s, e) => tray.Visible = false; tray.MouseClick += (s, e) => { tray.Visible = false; if (clicked != null) clicked(); };
        }
        clicked = click; noted = n; tray.Visible = true; tray.ShowBalloonTip(8000, title.Length > 60 ? title.Substring(0, 59) + "\u2026" : title, text == "" ? " " : text.Length > 250 ? text.Substring(0, 249) + "\u2026" : text, System.Windows.Forms.ToolTipIcon.None);
    }

    // ---------- menus, keys, quitting ----------
    protected override void Menus() {
        var f = Heads("File"); var o = Add(f, "Open Folder\u2026", AddFolder, "up", "Ctrl+Shift+O"); f.SubmenuOpened += (s, e) => o.Header = AllFiles ? "Open Folder in Claude Code\u2026" : "Open Folder\u2026"; Gap(f); Add(f, "Claude Works in All My Files", ToggleFiles, "up", null, () => AllFiles); Add(f, "Ask Where to Save", ToggleAsk, "", null, () => AskWhere); Gap(f); Add(f, "Show Shared Folder in Explorer", Files, "up"); Gap(f); Add(f, "Start When I Sign In", ToggleLogin, "up", null, () => Info("login") == "on"); Gap(f); Add(f, "Quit and Keep Claude Running", () => { keep = true; Close(); }); Add(f, "Quit", Close);
        var v = Heads("View"); Add(v, "Home", () => Turn("home"), "", "Ctrl+Alt+1"); Add(v, "Claude", () => Act("claude"), "open", "Ctrl+Alt+2"); Add(v, "Browser", () => Act("browser"), "open", "Ctrl+Alt+3"); Gap(v); Add(v, "Sidebar", () => left.Visibility = left.IsVisible ? Visibility.Collapsed : Visibility.Visible, "", null, () => left.IsVisible); Add(v, "Full Screen", Full, "", "F11");
        var c = Heads("Cage"); Add(c, "Claude Code in Terminal", () => Terminal(null), "open"); Gap(c); Add(c, "Check Again", () => { Turn("home"); Check(true); }, "up"); Add(c, "Microphone", ToggleMicrophone, "up", null, () => Info("microphone") == "true"); Add(c, "Native Windows Commands", Native, "up", null, () => Info("native") == "on"); Add(c, "Use My Graphics Card", Card, "up", null, () => Info("gpu") == "on"); Gap(c);
        Add(c, "Update Claude and Chrome", () => Output("Updating Claude and Chrome", "update"), "open"); Add(c, "Reload Window", Open, "open"); Add(c, "Restart", () => Change("Restarting\u2026", "restart"), "up"); Add(c, "Stop", () => Change("Stopping\u2026", "stop"), "up"); Gap(c); Add(c, "Show Log", () => Output("Log", "logs"), "up"); Help();
    }
    protected override void Keys(object s, KeyEventArgs e) {
        var k = e.Key == Key.System ? e.SystemKey : e.Key; var m = Held;
        if (m == (ModifierKeys.Control | ModifierKeys.Shift) && k == Key.O) { e.Handled = true; if (!e.IsRepeat) Dispatcher.BeginInvoke((Action)AddFolder); return; }
        if (m == (ModifierKeys.Control | ModifierKeys.Alt) && k >= Key.D1 && k <= Key.D3) { e.Handled = true; string to = k == Key.D1 ? "home" : k == Key.D2 ? "claude" : "browser"; Dispatcher.BeginInvoke((Action)(() => { if (to == "home") Turn(to); else Act(to); })); return; }
        if (m == ModifierKeys.Control && k == Key.W && InPage(e) && !front.Contains("chrom") && !front.Contains("terminal")) { e.Handled = true; Dispatcher.BeginInvoke((Action)Close); return; }      // Claude's own window is this one
        base.Keys(s, e);
    }
    protected override void Front() { if (stopping) { reopen = true; return; } base.Front(); }
    /// Quitting also stops the cage, unless something else still shows it.
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e) {
        if (!Leaving && !keep && info.Count > 0 && !Running(Program.Other)) {
            Mutex code; if (Mutex.TryOpenExisting("Local\\ClaudeCage-terminal-" + profile, out code)) {
                code.Dispose(); modal++; int a = Look.Ask(this, "Claude Code is still running in a terminal", "Quitting stops the cage, and with it what Claude Code is doing there.", "Quit and Keep It Running", "Stop Everything", "Cancel"); modal--; if (a == 0) keep = true; else if (a != 1) { e.Cancel = true; return; }
            }
            if (!keep) { e.Cancel = true; Dispatcher.BeginInvoke((Action)Stopping); return; }
        }
        if (tray != null) tray.Dispose(); base.OnClosing(e);
    }
    async void Stopping() {      // the window goes at once, the rest takes a few seconds
        if (stopping) return; stopping = busy = true; Hide(); Quiet(); unlocked = false; Turn("home"); await Command.Run(profile, null, "stop"); stopping = busy = false;
        if (reopen) { reopen = false; Fresh(); Front(); } else { Leaving = true; Close(); }
    }
    void Fresh() { opening = false; windows.Clear(); List(); }
}

/// Windows' dialog for choosing a folder. .NET only offers an old one.
static class FolderDialog {
    [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class Dialog { }
    [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IFileDialog {
        [PreserveSig] int Show(IntPtr owner); void SetFileTypes(uint n, IntPtr types); void SetFileTypeIndex(uint i); void GetFileTypeIndex(out uint i); void Advise(IntPtr events, out uint cookie); void Unadvise(uint cookie); void SetOptions(uint options); void GetOptions(out uint options);
        void SetDefaultFolder(IShellItem item); void SetFolder(IShellItem item); void GetFolder(out IShellItem item); void GetCurrentSelection(out IShellItem item); void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name); void GetFileName(out IntPtr name); void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text); void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string text); void GetResult(out IShellItem item);
    }
    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IShellItem { void BindToHandler(IntPtr context, ref Guid handler, ref Guid id, out IntPtr result); void GetParent(out IShellItem item); void GetDisplayName(uint kind, out IntPtr name); }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)] static extern void SHCreateItemFromParsingName(string path, IntPtr context, [MarshalAs(UnmanagedType.LPStruct)] Guid id, out IShellItem item);
    public static string Show(Window over, string title, string at) {
        var d = (IFileDialog)new Dialog(); uint o; d.GetOptions(out o); d.SetOptions(o | 0x20 | 0x40 | 0x800); d.SetTitle(title);      // folders, real ones, that exist
        if (at != null) try { IShellItem i; SHCreateItemFromParsingName(at, IntPtr.Zero, new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), out i); d.SetDefaultFolder(i); } catch (IOException) { }
        if (d.Show(new WindowInteropHelper(over).Handle) != 0) return null; IShellItem r; d.GetResult(out r); IntPtr p; r.GetDisplayName(0x80058000, out p); string s = Marshal.PtrToStringUni(p); Marshal.FreeCoTaskMem(p); return s;
    }
}
