// The window: groups on the left, what each gives away on the right, in the manner of Loupe. Light or dark as Windows is.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

sealed class MainWindow : Window {
    List<Finding> all = new List<Finding>(); Facts facts; List<string> before = new List<string>(); bool busy, again; string page = "";
    readonly ListBox list = new ListBox(); readonly StackPanel body = new StackPanel { MaxWidth = 860, Margin = new Thickness(28, 0, 28, 28) }; readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    readonly TextBlock title = Look.Text("Claude Check", 28, "Text", true), working = Look.Text("Checking...", 13, "Dim"); readonly Button check, copy; readonly DispatcherTimer soon = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };

    public MainWindow() {
        Title = "Claude Check"; Width = 1060; Height = 760; MinWidth = 720; MinHeight = 460; WindowStartupLocation = WindowStartupLocation.CenterScreen; FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); UseLayoutRounding = true;
        Look.Paint(this, BackgroundProperty, "Back"); var icon = Program.Resource("icon.ico"); if (icon != null) Icon = BitmapFrame.Create(icon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); SourceInitialized += (s, e) => Look.Title(this);
        check = Look.Button("Check Again", "\uE72C", () => Run()); check.ToolTip = "Check again (F5). It also does so by itself when your network or VPN changes"; copy = Look.Button("Copy Report", "\uE8C8", CopyReport); copy.ToolTip = "Copy a report without your addresses, names and serial numbers"; copy.Margin = new Thickness(8, 0, 0, 0);
        var head = new DockPanel { MaxWidth = 860, Margin = new Thickness(28, 18, 28, 14), LastChildFill = true }; var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(buttons, Dock.Right);
        working.VerticalAlignment = VerticalAlignment.Center; working.Margin = new Thickness(0, 0, 12, 0); buttons.Children.Add(working); buttons.Children.Add(check); buttons.Children.Add(copy); head.Children.Add(buttons); title.TextTrimming = TextTrimming.CharacterEllipsis; title.TextWrapping = TextWrapping.NoWrap; head.Children.Add(title);
        scroll.Content = body; var right = new DockPanel(); DockPanel.SetDock(head, Dock.Top); right.Children.Add(head); right.Children.Add(scroll);
        var frame = Look.Paint(Look.Paint(new Border { CornerRadius = new CornerRadius(8, 0, 0, 0), BorderThickness = new Thickness(1, 1, 0, 0), Child = right }, Border.BackgroundProperty, "Page"), Border.BorderBrushProperty, "Line");
        list.Margin = new Thickness(6, 4, 4, 8); AutomationProperties.SetName(list, "Groups"); list.SelectionChanged += (s, e) => { var i = list.SelectedItem as ListBoxItem; if (i == null || (string)i.Tag == page) return; page = (string)i.Tag; Show_(); scroll.ScrollToTop(); };
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(292) }); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.Children.Add(list); Grid.SetColumn(frame, 1); grid.Children.Add(frame); Content = grid;
        page = Program.Option("--page") ?? ""; KeyDown += (s, e) => { if (e.Key == Key.F5 || e.Key == Key.R && Keyboard.Modifiers == ModifierKeys.Control) { Run(); e.Handled = true; } };
        soon.Tick += (s, e) => { soon.Stop(); Run(); }; Action changed = () => Dispatcher.BeginInvoke((Action)(() => { soon.Stop(); soon.Start(); })); NetworkAddressChangedEventHandler hear = (s, e) => changed();
        Loaded += (s, e) => { NetworkChange.NetworkAddressChanged += hear; Run(); }; Closed += (s, e) => NetworkChange.NetworkAddressChanged -= hear; Side(); Show_();
    }
    async void Run() {
        if (busy) { again = true; return; } busy = true; check.IsEnabled = false; working.Visibility = Visibility.Visible;
        do {
            again = false;
            if (Program.Option("--demo") != null) { Take(Tests.Demo()); break; }
            // first what the PC itself says, which is quick, then the answers from outside
            bool first = facts == null; Action<Facts> early = f => { if (first) Dispatcher.BeginInvoke((Action)(() => { if (facts == null) Take(f); })); };
            try { Take(await Task.Run(() => { var f = Gather.All(early); if (!Judge.Vpn(f) && f.ClaudeSees.Count > 0) before = f.ClaudeSees.Select(x => x.Address).Distinct().ToList(); else f.Before = before; return f; })); } catch (Exception e) { working.Text = "This check failed: " + e.Message; busy = false; check.IsEnabled = true; return; }
        } while (again);
        busy = false; check.IsEnabled = true; working.Visibility = Visibility.Collapsed;
    }
    void Take(Facts f) { facts = f; all = Judge.All(f); double at = scroll.VerticalOffset; Side(); Show_(); scroll.ScrollToVerticalOffset(at); }
    async void CopyReport() { if (!Put(Report.Text(all))) return; var words = (TextBlock)((StackPanel)copy.Content).Children[1]; words.Text = "Copied"; await Task.Delay(1500); words.Text = "Copy Report"; }
    static bool Put(string text) { for (int i = 0; i < 5; i++) try { Clipboard.SetDataObject(text, true); return true; } catch (COMException) { System.Threading.Thread.Sleep(60); } return false; }      // another program may have it open just then

    void Side() {
        bool focus = list.IsKeyboardFocusWithin; list.Items.Clear(); var worst = all.Count == 0 ? (Level?)null : all.Min(f => f.Level);
        Item("", worst == Level.Real ? "\uEA39" : "\uE83D", all.Count == 0 || facts != null && (!facts.Done || facts.Missed.Count > 0) && worst != Level.Real ? "Grey" : worst == Level.Real ? "Real" : "Fine", "Summary", all.Count == 0 ? "Checking..." : Report.Verdict(all, facts.Done));
        list.Items.Add(new ListBoxItem { IsEnabled = false, Focusable = false, Content = Look.Text("What an app can see without asking", 12, "Dim", true) });
        foreach (var g in Group.All) { var of = Of(g); Item(g.Id, g.Icon, of.Count == 0 ? "Grey" : of[0].Level.ToString(), g.Title, g.About); }
        if (focus && list.SelectedItem != null) ((ListBoxItem)list.SelectedItem).Focus();
    }
    void Item(string id, string glyph, string colour, string name, string about) {
        var row = new DockPanel(); var tile = Look.Tile(glyph, colour); tile.Margin = new Thickness(0, 0, 11, 0); row.Children.Add(tile);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(Look.Text(name, 14, "Text", true)); words.Children.Add(Look.Text(about, 12, "Dim")); row.Children.Add(words);
        var i = new ListBoxItem { Tag = id, Content = row, IsSelected = id == page }; AutomationProperties.SetName(i, name); AutomationProperties.SetHelpText(i, about + (colour == "Real" ? ". " + Report.LevelName(Level.Real) : colour == "Hint" ? ". " + Report.LevelName(Level.Hint) : "")); list.Items.Add(i);
    }
    List<Finding> Of(Group g) { return all.Where(f => f.Group == g).OrderBy(f => f.Level).ToList(); }
    void Show_() {
        body.Children.Clear(); var g = Group.All.FirstOrDefault(x => x.Id == page); title.Text = g == null ? "Claude Check" : g.Title; if (g == null) { Summary(); return; }
        body.Children.Add(Gap(Look.Text(g.About, 14, "Dim"), 0, 14)); foreach (var f in Of(g)) body.Children.Add(CardOf(f));
        if (facts != null && !facts.Done && (g == Group.Address || g == Group.Network)) body.Children.Add(Gap(Look.Text("Still asking a few servers...", 13, "Dim"), 6, 0));
    }
    static T Gap<T>(T e, double above, double below) where T : FrameworkElement { e.Margin = new Thickness(0, above, 0, below); return e; }
    void Summary() {
        if (all.Count == 0) { body.Children.Add(Gap(Look.Text("Looking at what this PC tells its apps...", 14, "Dim"), 60, 0)); return; }
        var red = all.Where(f => f.Level == Level.Real && !f.Repeated).ToList(); string colour = red.Count > 0 ? "Real" : facts.Done && facts.Missed.Count == 0 ? "Fine" : "Grey";
        var top = new DockPanel(); var tile = Look.Tile(red.Count > 0 ? "\uEA39" : "\uE83D", colour, 52); tile.Margin = new Thickness(0, 0, 16, 0); top.Children.Add(tile); var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var verdict = Look.Text(Report.Verdict(all, facts.Done), 20, "Text", true); AutomationProperties.SetLiveSetting(verdict, AutomationLiveSetting.Polite); words.Children.Add(verdict); words.Children.Add(Look.Text(Judge.Reach(facts), 14, "Dim")); top.Children.Add(words); body.Children.Add(Gap(top, 2, 18));
        foreach (var f in red) body.Children.Add(CardOf(f));
        body.Children.Add(Gap(Look.Text(Report.LevelName(Level.Hint), 16, "Text", true), 14, 10));
        foreach (var g in Group.All) {
            var some = Of(g).Where(f => f.Level == Level.Hint).ToList(); if (some.Count == 0) continue; var row = new DockPanel(); var icon = Look.Tile(g.Icon, "Hint"); icon.Margin = new Thickness(0, 0, 14, 0); row.Children.Add(icon);
            var arrow = Look.Icon("\uE76C", 12, "Dim"); DockPanel.SetDock(arrow, Dock.Right); arrow.Margin = new Thickness(12, 0, 2, 0); row.Children.Add(arrow); var w = new StackPanel(); w.Children.Add(Look.Text(g.Title, 14, "Text", true)); w.Children.Add(Look.Text(string.Join(", ", some.Select(f => f.Title).Distinct()), 13, "Dim")); row.Children.Add(w);
            var b = new Button { Style = Look.Style("Row"), Content = row }; AutomationProperties.SetName(b, g.Title); var to = g; b.Click += (s, e) => { foreach (ListBoxItem i in list.Items) if ((string)i.Tag == to.Id) { list.SelectedItem = i; i.BringIntoView(); } }; body.Children.Add(b);
        }
        body.Children.Add(Gap(Look.Text("This is what an app can read, not what Claude does read. This check changes nothing on your PC and keeps nothing. To find your addresses it asks Claude's own servers, Cloudflare, Google, Xiaomi, Akamai, Amazon, ipinfo.io, myip.ipip.net and your router; what it finds goes nowhere. Not made by Anthropic. The idea is that of Loupe by Mysk.", 12, "Dim"), 14, 0));
    }
    Border CardOf(Finding f) {
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition()); var mark = Look.Icon(Look.Glyph(f.Level), 17, f.Level.ToString()); mark.VerticalAlignment = VerticalAlignment.Top; mark.Margin = new Thickness(0, 2, 14, 0); AutomationProperties.SetName(mark, Report.LevelName(f.Level)); grid.Children.Add(mark);
        var s = new StackPanel(); Grid.SetColumn(s, 1); grid.Children.Add(s); s.Children.Add(Look.Text(f.Title, 14, "Text", true));
        if (f.Tags.Count > 0) s.Children.Add(Tags(f.Tags, false));
        else if (!string.IsNullOrEmpty(f.Value)) {
            var v = new TextBox { Text = f.Value, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0), Margin = new Thickness(-2, 5, 0, 1), TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 13, IsTabStop = false }; Look.Paint(v, ForegroundProperty, "Text"); AutomationProperties.SetName(v, f.Title); s.Children.Add(v);
        }
        s.Children.Add(Gap(Look.Text(f.Why, 13, "Dim"), 5, 0)); if (string.IsNullOrEmpty(f.Fix)) return Look.Panel(grid);
        var fix = new StackPanel(); fix.Children.Add(Look.Text("What you can do", 13, "Text", true)); fix.Children.Add(Gap(Look.Text(f.Fix, 13), 3, 0));
        if (f.Steps.Length > 0) { var row = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) }; foreach (var step in f.Steps) row.Children.Add(StepButton(step)); fix.Children.Add(row); }
        s.Children.Add(Look.Paint(new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 10, 12, 11), Margin = new Thickness(0, 10, 0, 0), Child = fix }, Border.BackgroundProperty, "Soft")); return Look.Panel(grid);
    }
    Button StepButton(Step step) {
        Button b = null; b = Look.Button(step.Name, step.Copy != null ? "\uE8C8" : "\uE8A7", async () => {
            if (step.Open != null) { var w = step.Open.Split('|'); try { Process.Start(new ProcessStartInfo(w[0], w.Length > 1 ? w[1] : "") { UseShellExecute = true }); } catch (Exception) { } return; }      // "program|what to tell it"
            if (!Put(step.Copy)) return; var words = (TextBlock)((StackPanel)b.Content).Children[1]; words.Text = "Copied"; await Task.Delay(1500); words.Text = step.Name;
        }); if (step.Copy != null) b.ToolTip = step.Copy; b.Margin = new Thickness(0, 0, 8, 4); return b;
    }
    static WrapPanel Tags(List<string> tags, bool everything) {
        var w = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) }; int most = 24;
        foreach (string t in everything ? tags : tags.Take(most)) w.Children.Add(Look.Paint(new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 2, 9, 3), Margin = new Thickness(0, 0, 6, 6), Child = new TextBlock { Text = t, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 420 } }, Border.BackgroundProperty, "Soft"));
        foreach (Border b in w.Children) Look.Paint((TextBlock)b.Child, TextBlock.ForegroundProperty, "Text");
        if (!everything && tags.Count > most) w.Children.Add(Look.Button(tags.Count - most + " more", null, () => { var p = (StackPanel)w.Parent; int i = p.Children.IndexOf(w); p.Children.RemoveAt(i); p.Children.Insert(i, Tags(tags, true)); }, "Link")); return w;
    }
}
