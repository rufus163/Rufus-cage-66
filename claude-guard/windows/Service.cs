// The part with the rights of Windows itself. It puts up the wall, tries every way around it, starts Claude behind it, and keeps
// watching. It runs only while the window or Claude is open. The window (GuardWindow.cs) has no special rights; it asks this.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

class Service : ServiceBase {
    public const string Id = "ClaudeGuard";
    readonly object one = new object(); readonly State state = new State(); readonly Names names = new Names(); Gate gate; Wall wall; readonly List<Run> runs = new List<Run>(); List<KeyValuePair<string, string>> own = new List<KeyValuePair<string, string>>(); List<byte[]> homes = new List<byte[]>(); List<Card> cards = new List<Card>();
    string userSid = "", home = ""; int session = -1; volatile int port; long asked, checkedAt = long.MinValue / 2; string then; bool frozen; volatile bool over;
    /// Something that was started behind the wall, with all that it started itself
    class Run { public SafeFileHandle Job; public string Kind; }
    bool Runs(string kind) { return runs.Any(r => r.Kind == kind); }
    static readonly Stopwatch clock = Stopwatch.StartNew(); static long Now { get { return clock.ElapsedMilliseconds; } }
    static readonly string log = Path.Combine(Program.Data, "log.txt");
    /// What went wrong, for finding mistakes. Never an address or a name
    static void Say(string s) { try { if (File.Exists(log) && new FileInfo(log).Length > 1 << 20) File.Delete(log); File.AppendAllText(log, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + Clean(s) + "\r\n"); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    static string Clean(string s) { s = Regex.Replace(s, @"\\Users\\[^\\'"":]+", @"\Users\..."); s = Regex.Replace(s, @"(?<![\d.])\d{1,3}(\.\d{1,3}){3}(?![\d.])", "(address)"); return Regex.Replace(s, @"(?<![0-9A-Fa-f:])[0-9A-Fa-f]{1,4}(:[0-9A-Fa-f]{0,4}){3,7}", "(address)"); }

    protected override void OnStart(string[] args) {
        Prepare(); try { Scheme.Off(); } catch (Exception e) { Say("sign-ins that come back: " + e.Message); } asked = Now; gate = new Gate((s, go) => port == 0 ? null : Vpn.See(s, port, go), IsReal, a => Kept.List("confirmed").Any(c => Gate.Same(c, a)) || Options.Unpaused && Cleared(a), () => Now, () => Vpn.Behind(port)); gate.Changed += Passes;
        NetworkChange.NetworkAddressChanged += (s, e) => Moved(); Talk.Listen(() => Account.Sid(Wall.Name), Answer); foreach (ThreadStart t in new ThreadStart[] { Watch, Eyes, Late, Ring }) new Thread(t) { IsBackground = true }.Start(); Say("started, " + Program.Version);
    }
    /// The network of this PC is another one, or may be: nothing that was found out before counts
    void Moved() { gate.Doubt(); lock (cleared) cleared.Clear(); Task.Run(() => Known()); }
    /// Before this PC sleeps everything is closed, and when it wakes everything is looked at anew: it may be somewhere else by then
    protected override bool OnPowerEvent(PowerBroadcastStatus how) { Say("power: " + how); if (how == PowerBroadcastStatus.PowerStatusChange || how == PowerBroadcastStatus.BatteryLow) return true; gate.Doubt(); Cut(); Moved(); return true; }
    /// Ends every connection over the passages at once
    void Cut() { var w = wall; if (w != null) w.Passage.Cut(); var a = aside; if (a != null) a.Cut(); }
    /// What this service fetches itself goes the same way as what Claude asks for: over a passage of its own that looks at the address for each connection
    int Aside { get { lock (making) { if (aside == null) aside = new Passage(1, 0, () => port, gate.Open, gate.Sure, h => null) { Wrong = e => Say("passage: " + e) }; return aside.Port; } } }
    volatile Passage aside;
    /// Your VPN app takes connections at another port
    void At(int p) { if (p == port) return; port = p; gate.Doubt(); Cut(); }
    protected override void OnStop() { over = true; Say("ending"); lock (one) { End(); Say("taking the wall down"); if (wall != null) { wall.Step = Say; try { wall.Dispose(); } catch (Exception e) { Say("" + e); } wall = null; } } if (aside != null) aside.Dispose(); Say("ended"); }
    protected override void OnShutdown() { OnStop(); }
    /// The folder for what only the service may read
    static void Prepare() { var d = Directory.CreateDirectory(Program.Data); var acl = new DirectorySecurity(); acl.SetAccessRuleProtection(true, false); foreach (string s in new[] { "S-1-5-18", "S-1-5-32-544" }) acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(s), FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow)); d.SetAccessControl(acl); }

    /// Whether a program belongs to Claude. Asked while you drag something, so it does not wait for whatever else is being done
    bool Inside(string about) { int id; if (int.TryParse(about, out id)) for (int i = 0; i < 3; i++) try { return runs.ToArray().Any(r => r != null && r.Kind != "hand" && Win.In(r.Job, id)); } catch (Exception) { Thread.Sleep(5); } return false; }
    // ---------- what the window asks for ----------
    string Answer(string line, int from, SecurityIdentifier who, Func<string, bool> may) {
        var q = Talk.Json.Deserialize<Dictionary<string, string>>(line); string what; q.TryGetValue("do", out what); string about; q.TryGetValue("what", out about); if (what == "inside") return "{\"inside\":\"" + (Inside(about) ? "yes" : "no") + "\"}"; if (what == "note") { Say("hand: " + Regex.Replace(about ?? "", @"[^\w ,.:']", "")); return "{}"; } asked = Now; if (what != "state") Say("asked: " + what);
        bool same = from == session && who.Value == userSid; if (!same) { if (state.Running) return Talk.Json.Serialize(new State { Problem = "Claude is open for somebody else who is signed in to this PC.", Checked = true }); lock (one) { session = from; userSid = who.Value; home = Pc.Words(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\" + userSid, "ProfileImagePath") ?? ""; state.Checked = state.Good = false; checkedAt = long.MinValue / 2; } }
        switch (what) {
            case "check": Check(null); break;
            case "start": Begin("claude"); break;
            case "terminal": { string f = string.IsNullOrEmpty(about) ? home : about; if (!Options.Screen) return Error("Windows only draws the terminal while your screen is open to it. Switch off \"Keep my screen from Claude\" on the first page."); if (!Directory.Exists(f) || !may(f)) return Error("This folder cannot be opened."); Kept.Text("terminal", f); Begin("terminal"); break; }
            case "stop": lock (one) End(); break;
            // these four are from the helper that runs as you, for links: see Browse.cs
            case "link": return Link(about); case "browse": return Go(Browser(about) ? "inside" : "no"); case "back": return Go(Back(about) ? "yes" : "no");
            case "mine": return Talk.Json.Serialize(new Dictionary<string, object> { { "mine", about != null && Answers.Bytes(about) != null && Mine(about) ? "yes" : "no" } });
            case "confirm": if (about != null && Answers.Bytes(about) != null) { if (Now - ownAt > 30000) Known(); if (!IsReal(about)) Kept.List("confirmed", Kept.List("confirmed").Concat(new[] { about })); gate.Doubt(); if (state.Running) Task.Run(() => gate.Look()); else Check(null, true); } break;
            case "forget": Kept.List("confirmed", Kept.List("confirmed").Where(c => c != about)); gate.Doubt(); if (state.Running) Task.Run(() => gate.Look()); else state.Checked = state.Good = false; break;
            case "folder": { string no = Shared.Wrong(about ?? "", home) ?? (may(about) ? null : "You cannot change what is in this folder yourself, so you cannot give it to Claude either."); if (no != null) return Error(no); Give(about, true); break; }
            case "nofolder": Give(about, false); break;
            case "closeother": foreach (var p in Others()) try { p.Kill(); } catch (Exception e) { Say("" + e); } Thread.Sleep(500); state.Loose = false; if (!state.Running) Check(null); break;
            case "switch": { var p = (about ?? "").Split(' '); if (p.Length == 2 && Options.All().Any(x => x.Id == p[0] && x.Lock == "")) Turn(p[0], p[1] == "open"); break; }
            case "country": Kept.Text("country", about); state.Warn = ""; lock (one) state.Rows = state.Rows.Where(r => r.Title != Found.Moved).ToList(); break;
            // another drive for Claude and its data
            case "place": if (state.Running) return Error("Close Claude first."); if (state.Busy) return Error("Claude Guard is still checking. Try it again in a moment."); if (state.Code != "") return Error("Claude Code is still being downloaded. Try it again in a moment."); try { Store.Want(about); } catch (InvalidOperationException e) { return Error(e.Message); } Check(null, true); break;
            case "update": if (!state.Running && !state.Busy) { state.Latest = "?"; Check(null); } break;
        }
        lock (one) { state.Switches = Options.All(); state.Opened = runs.Select(r => r.Kind).Where(k => k != "links" && k != "hand" && k != "browser").Distinct().ToList(); state.Home = Kept.Text("terminal") ?? home; state.Confirmed = Kept.List("confirmed"); state.Folders = Kept.List("folders"); state.New = gate.New.Select(n => n.Address + (n.Country == "" ? "" : "  (" + n.Country + ")")).ToList(); state.Pause = state.Running && gate.State != Why.Open ? Gate.Text(gate.State) : ""; state.Pausing = "" + gate.State; state.Port = port; state.Version = Claude.Version_ ?? ""; if (wall != null) { state.Passed = (int)wall.Passage.Passed; state.Refused = (int)wall.Passage.Refused; } return Talk.Json.Serialize(state); }
    }
    string Go(string where) { return Talk.Json.Serialize(new Dictionary<string, object> { { "go", where }, { "port", port } }); }
    /// "yours": it may open in your own browser. "look": one of Claude's own pages, so only if that browser goes through your VPN. "inside": it was opened behind the wall
    string Link(string link) {
        link = LinkIn.One(new[] { link }); Wall w = wall; if (link == null || w == null || !state.Running) return Go("no"); bool yours = Options.Links;
        // a port that belongs to your VPN app is never lent, also while that app is closed
        if (yours) foreach (int p in Where.Ports(link)) if (p == port || p == Wall.Door || p == Number(Kept.Text("port")) || !w.Lent.Open(p)) { yours = false; Say("a port that another program has"); break; }
        return Go(!yours ? Browser(link) ? "inside" : "no" : Where.Theirs(link) ? "look" : "yours");
    }
    /// Opens a link in a browser behind the wall
    bool Browser(string link) {
        link = LinkIn.One(new[] { link }); string by = Links.Browser(); lock (one) { if (link == null || by == null || wall == null || !state.Running || frozen) return false; try { SafeFileHandle j; using (wall.Start("\"" + by + "\" " + Links.Words(by, link), Path.GetDirectoryName(by), null, true, out j)) runs.Add(new Run { Job = j, Kind = "browser" }); return true; } catch (Exception e) { Say("browser: " + e.Message); return false; } }
    }
    /// Your browser hands a sign-in back: the Claude in here gets it, as from Windows
    bool Back(string link) {
        lock (one) { if (!Scheme.Fine(link) || wall == null || frozen || !Runs("claude")) return false; try { string exe = Claude.Exe; SafeFileHandle j; using (wall.Start("\"" + exe + "\" " + wall.App + " \"" + link + "\"", Path.GetDirectoryName(exe), null, true, out j)) runs.Add(new Run { Job = j, Kind = "claude" }); return true; } catch (Exception e) { Say("back: " + e.Message); return false; } }
    }
    /// Whether an address is your VPN's, as you confirmed it
    bool Mine(string a) { return !IsReal(a) && Kept.List("confirmed").Any(c => Gate.Same(c, a)); }
    /// Whether your own browser goes through your VPN. Null: it could not be found out
    bool? Way() {
        SafeFileHandle you; if (port == 0 || !WTSQueryUserToken(session, out you)) return null; using (you) using (var j = Win.Job()) try { using (var p = Win.Start(you, "\"" + Program.Exe + "\" --route " + port, Program.Folder, Account.Variables(you), new SafeHandle[] { j })) { if (p.Wait(15000)) return p.Code == 0 ? true : p.Code == 1 ? false : (bool?)null; Win.TerminateJobObject(j, 0); return null; } } catch (Exception e) { Say("your browser: " + e.Message); return null; }
    }
    static string Error(string s) { return Talk.Json.Serialize(new Dictionary<string, object> { { "error", s } }); }
    void Give(string folder, bool on) {
        var all = Kept.List("folders").Where(f => !Shared.Same(f, folder)).ToList(); if (on) all.Add(Path.GetFullPath(folder).TrimEnd('\\')); Kept.List("folders", all); var sid = Account.Sid(Wall.Name); if (sid == null) return; Rights();
        if (on) Kept.List("given", Kept.List("given").Concat(new[] { all.Last() })); Opening.Allow(folder, sid, on ? Opening.Use : 0, null, null, new SecurityIdentifier(userSid)); if (!on) Kept.List("given", Kept.List("given").Where(f => !Shared.Same(f, folder)));
    }
    static void Rights() { Win.Privilege("SeBackupPrivilege", "SeRestorePrivilege", "SeSecurityPrivilege", "SeTakeOwnershipPrivilege"); }

    // ---------- what you can open and close ----------
    void Turn(string id, bool open) {
        Options.Set(id, open); Say("switch " + id + (open ? " open" : " closed")); if (id == "screen") lock (one) state.Rows = state.Rows.Select(r => r.Title == Found.Screen(true).Title ? Found.Screen(open) : r).ToList();
        if (id == "pause") { gate.Doubt(); if (state.Running) Task.Run(() => gate.Look()); else Check(null, true); return; }
        if (id == "zone" || id == "region" || id == "links") { if (!state.Running) Check(null, true); return; }
        if (id == "localhost") lock (one) if (wall != null) wall.Localhost(open); if (id == "microphone") { lock (one) if (wall != null) { Rights(); wall.Microphone(open); } if (!state.Running) Check(null, true); } if (id != "keys") return; lock (one) state.Rows = state.Rows.Where(r => !r.Title.StartsWith(Found.Secrets)).ToList(); Wall w = wall; if (state.Running) Task.Run(() => { try { Files(w); } catch (Exception e) { Say("" + e); } }); else Check(null, true);
    }
    readonly object files = new object();
    void Files(Wall w) { if (w == null) return; lock (files) { Rights(); var clock = Stopwatch.StartNew(); int all = 0; w.Files(home, userSid, Vpn.Folders(port, home), n => { all = n; if (n > 3000) Phase("Opening your files to Claude, " + n.ToString("N0") + " so far (this once)"); }, () => over, Say); if (all > 0) Say("files: " + all + " in " + clock.ElapsedMilliseconds / 1000 + " s"); } }

    // ---------- your addresses ----------
    bool IsReal(string a) { return own.Any(o => (o.Key == "IPv4" || o.Key == "IPv6") && (o.Value == a || Answers.IsSix(a) && Answers.IsSix(o.Value) && Answers.SameHome(o.Value, a))); }
    readonly object finding = new object(), making = new object(); long ownAt = long.MinValue / 2; readonly HashSet<string> cleared = new HashSet<string>();
    /// Finds them out. Several at once wait for one that began after they came
    void Known() {
        long came = Now; lock (finding) { if (ownAt > came) return; long begun = Now; Find(); ownAt = begun; }
    }
    /// With "Pause Claude when my VPN's address changes" switched off: whether an address that you have not confirmed may pass all the same. Only one that is surely
    /// not yours. For that yours has to be known, and found out only now: your provider may have given you another one. Nor one that begins like yours, which could be your provider's too
    bool Cleared(string a) {
        lock (cleared) if (cleared.Contains(a)) return true; Known(); if (IsReal(a)) return false; bool six = Answers.IsSix(a); var mine = own.Where(o => o.Key == (six ? "IPv6" : "IPv4") && Answers.IsOwn(o.Value)).Select(o => o.Value).ToList();
        if (six ? cards.Count == 0 : mine.Count == 0 || mine.Any(m => Alike(m, a))) return false; lock (cleared) cleared.Add(a); Say("an address that is surely not your own"); return true;
    }
    static bool Alike(string a, string b) { return Answers.Bytes(a).Take(2).SequenceEqual(Answers.Bytes(b).Take(2)); }
    void Find() {
        try { var c = Net.Cards(); var mine = c.Where(x => x.Own).ToList(); var around = mine.SelectMany(x => Net.Within(16, () => Net.Around(x)).Result ?? new List<string>()).ToList(); var o = Vpn.Own(c, around); if (Environment.MachineName.Length > 2) o.Add(new KeyValuePair<string, string>("name", Environment.MachineName)); homes = Vpn.Homes(c); cards = c; own = o; } catch (Exception e) { Say("cards: " + e); }
    }

    // ---------- the check ----------
    bool again; // something was confirmed while it looked
    /// `start`: what to open if all is well
    void Check(string start, bool anew = false) { lock (one) { if (start != null) then = start; if (state.Busy) { again |= anew; return; } state.Busy = true; state.Problem = ""; } Task.Run(() => { try { do { again = false; Whole(); } while (again); } catch (Exception e) { Say("" + e); lock (one) { state.Good = false; state.Checked = true; state.Rows = new List<Row> { Bad(Found.Net, "The protection", "Could not be set up", "Claude Guard ran into a problem: " + e.Message, "Restart Windows and try again.") }; } } finally { string go; lock (one) { state.Busy = false; state.Phase = ""; go = state.Good ? then : null; then = null; } if (go != null) Open(go); } }); }
    void Begin(string what) { if (state.Running && !frozen) Task.Run(() => Open(what)); else if (!state.Good || Now - checkedAt > 600000) Check(what); else Task.Run(() => Open(what)); }
    static Row Bad(string group, string title, string value, string why, string fix, string brief = null) { return new Row { Group = group, Level = 0, Title = title, Value = value, Why = why, Fix = fix, Short = brief ?? value }; }
    static Row Hint(string group, string title, string value, string why, string fix, string brief = null) { var r = Bad(group, title, value, why, fix, brief); r.Level = 1; return r; }
    static Row Fine(string group, string title, string value, string why, string brief = null) { var r = Bad(group, title, value, why, "", brief); r.Level = 2; return r; }
    void Phase(string s, int percent = -1) { state.Phase = s; state.Percent = percent; }

    void Whole() {
        var rows = new List<Row>(); state.Good = false; Phase("Looking at your VPN"); var known = Task.Run(() => Known()); int found = Vpn.Find(userSid, port > 0 ? port : Number(Kept.Text("port"))); At(found); if (port > 0) Kept.Text("port", "" + port); known.Wait(); var how = port == 0 ? Why.NoVpn : gate.Look(true);
        // another port of the same VPN app may send all websites through the VPN
        if (how == Why.Real && !state.Running) { int first = port; foreach (int p in Vpn.Siblings(first)) { At(p); if ((how = gate.Look(true)) != Why.Real) break; } if (how == Why.Real && port != first) { At(first); how = gate.Look(true); } if (port != first) { Kept.Text("port", "" + port); Say("another port of the VPN app"); } }
        rows.AddRange(Yours(how)); rows.AddRange(Abroad(how));
        rows.AddRange(Other()); bool links = Options.Links; var way = links ? Task.Run(() => Way()) : null;
        // where Claude and its data are: on the drive that you chose, and moved there if you chose it only now
        if (Store.Moves && !state.Running) { lock (one) if (wall != null) { wall.Dispose(); wall = null; } string no = Store.Move(s => Phase(s), Say); if (no != null) rows.Add(Hint(Found.App, "Claude could not be moved", "It is still on drive " + Store.Drive, "Nothing was changed. " + no, "Look at that drive, then choose it again on the first page.", "still on drive " + Store.Drive)); }
        string gone = Store.Gone; if (gone != null) { rows.Add(Bad(Found.App, "The drive with Claude on it", "Not there: " + Store.Place, "The Claude app and its data are in that folder, because you chose that drive. Either the drive is not connected or locked, or another one has its letter now.", "Connect or unlock the right drive, then check again. If another drive has the letter " + gone + " now, give it back in Windows' Disk Management. If the drive is gone for good, remove Claude Guard and set it up again.", "not there")); Done(rows); return; }
        if (!state.Running) try { Store.Clear(Say); } catch (Exception e) { Say("the old place: " + e.Message); }
        if (!state.Running && Store.Halfway) { rows.Add(Bad(Found.App, "Claude's folder on drive " + Store.Own, "Something in it is in use", "Claude was to be moved back there, which did not work, and what was there before could not be put back yet. Claude itself is still on drive " + Store.Drive + ".", "Restart Windows, then check again.", "in use")); Done(rows); return; }
        Phase("Putting up the wall"); Wall w; lock (one) { if (wall != null && wall.Session != session && !state.Running) { wall.Dispose(); wall = null; } if (wall == null) { wall = new Wall(session, () => port, gate.Open, gate.Sure, h => Places.Refuse(h, homes) ?? (Exceptions.Has(Exceptions.Now(port, home), h) ? "your VPN app sends this website around the VPN, by a rule in its settings" : null) ?? names.Refuse(h, Aside, homes)); wall.Passage.Wrong = e => Say("passage: " + e); } else wall.Again(); w = wall; if (!state.Running) Taste.Copy(userSid, w.Sid.Value, !Options.Region); Say(w.Said.ToString()); w.Said.Clear(); }
        Phase("Opening your files to Claude"); Files(w); if (over) return;
        Phase("Trying every way around the wall"); rows.AddRange(Tries(w)); if (links) rows.Add(Found.Browser(way.Result));
        if (how == Why.Open) { int by = Aside; string latest = null, from; try { latest = Claude.Latest(by, out from); } catch (Exception e) { Say("latest: " + e.Message); } state.Latest = latest ?? ""; string have = Claude.Version_; if (have == null || latest != null && latest != have && !state.Running) try { Claude.Fetch(by, (s, n) => Phase(s, n)); if (!state.Running) Claude.Tidy(); } catch (Exception e) { Say("fetch: " + e); if (have == null) rows.Add(Bad(Found.App, "The Claude app", "Could not be downloaded", e.Message, "Check again. It is fetched from Anthropic, through your VPN.")); } }
        if (Claude.Version_ == null) { if (!rows.Any(r => r.Group == Found.App && r.Title == "The Claude app")) rows.Add(Bad(Found.App, "The Claude app", "Not here yet", "Claude Guard fetches it from Anthropic as soon as your VPN is on.", "Turn on your VPN, then check again.")); }
        else if (!Claude.Genuine) rows.Add(Bad(Found.App, "The Claude app", "Is not Anthropic's own", "The program was changed since Anthropic signed it.", "Uninstall Claude Guard and install it again.")); else rows.Add(Fine(Found.App, "The Claude app", "Version " + Claude.Version_ + ", signed by Anthropic", "The ordinary Claude app, unchanged. Claude Guard keeps it up to date."));
        rows.AddRange(Found.Sent(Environment.OSVersion.Version, Options.Zone ? Found.Utc(TimeZoneInfo.Local.BaseUtcOffset) : "Los Angeles", Options.Region ? CultureOf(userSid) : "United States")); Phase("");
        Done(rows);
    }
    void Done(List<Row> rows) {
        lock (one) { state.Rows = rows; state.Drives = drives; state.Checked = true; state.When = DateTime.Now.ToString("HH:mm"); state.Good = rows.All(r => r.Level > 0); checkedAt = Now; Say("checked: " + rows.Count(r => r.Level == 0) + " red, " + rows.Count(r => r.Level == 1) + " orange: " + string.Join("; ", rows.Where(r => r.Level == 0).Select(r => r.Title + ": " + r.Short))); }
    }
    static string CultureOf(string sid) { try { using (var k = Registry.Users.OpenSubKey(sid + @"\Control Panel\International")) return k == null ? "" : new System.Globalization.CultureInfo("" + k.GetValue("LocaleName")).EnglishName; } catch (ArgumentException) { return ""; } }
    /// The country of your VPN: another one than before, or one with another time zone than Claude sees. Only said, nothing is changed
    IEnumerable<Row> Abroad(Why how) {
        string c = gate.Last == null ? "" : gate.Last.Country, was = Kept.Text("country"); if (c == "" || how == Why.Real) yield break; if (was == null) { if (how == Why.Open) Kept.Text("country", c); }
        else if (was != c) { var r = Hint(Found.Vpn, Found.Moved, "From " + Zone.Name(was) + " to " + Zone.Name(c), "Claude's servers see the country of your VPN's address, and that it changed.", "If you chose another server yourself, all is well. If not, look into your VPN app.", "changed"); r.Do = "country " + c; r.DoName = "That is right"; yield return r; }
        TimeZoneInfo.ClearCachedData(); bool home = !Options.Zone; var here = home ? TimeSpan.FromHours(-8) : TimeZoneInfo.Local.BaseUtcOffset; if (Zone.Fits(c, (int)here.TotalMinutes) == false) yield return Hint(Found.Vpn, "Your VPN's country has another time zone than Claude sees", Zone.Name(c) + ", while Claude sees " + (home ? "Los Angeles" : "this PC's own, " + Found.Utc(here)), "Claude's servers can see both: your VPN's address, and the time zone that Claude is shown.", home ? "In your VPN app, choose a server in the United States. Or leave it: Claude Guard only tells you." : "Nothing has to be done. Claude Guard only tells you, and changes none of your settings.", "they differ");
    }
    static int Number(string s) { int n; return int.TryParse(s, out n) ? n : 0; }

    IEnumerable<Row> Yours(Why how) {
        const string g = Found.Vpn; if (port == 0) { yield return Bad(g, "Your VPN", "Not found, or off", "Claude Guard looks for the port on this PC through which your VPN app takes connections, called HTTP or mixed port. None of them answered with Claude's website.", "Turn on your VPN app. If it is on, look in its settings for \"HTTP port\", \"mixed port\" or \"system proxy\" and turn that on."); yield break; }
        if (how == Why.NoVpn) { yield return Bad(g, "Your VPN", "Does not answer", "Your VPN app is there (port " + port + "), but websites, or Claude's servers, do not answer through it.", "Choose another server in your VPN app, then check again."); yield break; } yield return Fine(g, "Your VPN", "On, at port " + port, "Claude's only way to the internet.", "on");
        var near = gate.Last; var hidden = own.Count(o => o.Key == "IPv4" && Answers.IsOwn(o.Value)); string seen = near.Address + (near.Country == "" ? "" : "  (" + near.Country + ")");
        if (how == Why.Real) {
            var odd = gate.Said.Where(x => IsReal(x.Address)).Select(x => x.Site).ToList(); bool claude = odd.Any(Gate.Claude.Contains) || gate.Said.Select(x => x.Site).Where(Gate.Big.Contains).All(odd.Contains);
            yield return Bad(g, claude ? "What Claude's servers would see" : "Some websites see your real address", claude ? "Your real address" : "Your VPN app sends them around the VPN: " + string.Join(", ", odd), claude ? "Your VPN app is on, but it passes connections on without the VPN." : "Your VPN app makes an exception for some websites. A program that Claude runs could learn your real address there.", Found.Global(Vpn.App(port)), claude ? "the real address" : "some websites go around the VPN");
        }
        else if (how == Why.New) foreach (var n in gate.New.ToList()) yield return new Row { Group = g, Level = 0, Title = "An address you have not confirmed", Value = n.Address + (n.Country == "" ? "" : "  (" + n.Country + ")"), Why = "This is how " + n.Site + " sees what comes from your VPN app. It is none of the addresses of your own connection that Claude Guard knows of" + (hidden == 0 ? ", but it could not find out your real IPv4 address to compare" : !Answers.IsSix(n.Address) && own.Any(o => o.Key == "IPv4" && Answers.IsOwn(o.Value) && Alike(o.Value, n.Address)) ? ", but it begins like your real one, so look twice" : "") + ".", Fix = "Compare it with the address or country that your VPN app shows. If it is your VPN's, confirm it. Claude is only let out with addresses you confirmed.", Short = "not confirmed yet", Do = "confirm " + n.Address, DoName = "This is my VPN" };
        else { bool mine = Kept.List("confirmed").Any(c => Gate.Same(c, near.Address)); yield return Fine(g, Found.Sees, seen, (mine ? "Your VPN's address, which you confirmed." : "The address that your VPN app gives Claude. It is none of your own.") + " Claude's servers can tell that it is a VPN's; Claude Guard does not hide that.", mine ? "a confirmed address" : "an address of your VPN app"); if (Options.Unpaused) yield return Found.Unpaused(); }
        var rules = Exceptions.Now(port, home); if (how != Why.Real && rules.Count > 0) { bool lists = rules.Any(r => r.StartsWith("list:")); yield return Hint(g, "Your VPN app has rules for websites that go around the VPN", string.Join(", ", rules.Take(8).Select(r => r.Substring(r.IndexOf(':') + 1))) + (rules.Count > 8 ? " and " + (rules.Count - 8) + " more" : ""), "Such a website sees your real address." + (rules.Any(r => !r.StartsWith("list:")) ? " Claude Guard refuses those that stand there by name to Claude." : "") + (lists ? " What is in a whole list, it cannot tell. A program that Claude runs could learn your real address from a website in it." : ""), Found.Global(Vpn.App(port)), rules.Count == 1 ? "one rule" : rules.Count + " rules"); }
        if (how != Why.Open) yield break; string by = null; try { by = Net.Within(12, () => Net.Opener("claude.ai", Vpn.By(Aside))).Result; } catch (Exception e) { Say("opener: " + e.Message); } if (!string.IsNullOrEmpty(by)) yield return Hint(g, "Something reads along", "\"" + by + "\" opens the encrypted connection to Claude", "Your VPN app or an antivirus can read everything you send to Claude and what it answers.", "Turn off HTTPS decryption (often called MITM) in that app.", "the connection is opened on this PC");
    }
    /// Claude as you may have it besides: that one has no wall around it
    List<Process> Others() {
        string mine = Path.Combine(Store.Programs, "Claude") + "\\"; return Process.GetProcessesByName("claude").Where(p => { string at = PathOf(p.Id); return at != null && !at.StartsWith(mine, StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(at, @"\\WindowsApps\\(AnthropicPBC\.)?Claude_|\\AnthropicClaude\\|\\Claude\\app-", RegexOptions.IgnoreCase); }).ToList();
    }
    static string PathOf(int id) { IntPtr h = Win.OpenProcess(0x1000, false, id); if (h == IntPtr.Zero) return null; try { var s = new StringBuilder(1000); int n = 1000; return QueryFullProcessImageName(h, 0, s, ref n) ? s.ToString() : null; } finally { Win.CloseHandle(h); } }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr p, int how, StringBuilder s, ref int n);
    IEnumerable<Row> Other() {
        if (Others().Count > 0) { yield return new Row { Group = Found.App, Level = 0, Title = "Another Claude is open without protection", Value = "The one you installed yourself", Why = "It can read your real addresses and your files, and nothing here can stop it.", Fix = "Close it. Its windows may be closed while it still runs next to the clock.", Short = "open", Do = "closeother", DoName = "Close it now" }; yield break; }
        string k = "HKU\\" + userSid + @"_Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"; bool there = Pc.Keys(k).Any(x => Regex.IsMatch(x, @"^(AnthropicPBC\.)?Claude_\d")) || Directory.Exists(Path.Combine(home, @"AppData\Local\AnthropicClaude"));
        if (there) yield return Hint(Found.App, "The ordinary Claude app is installed too", "It has no protection when you open it by itself", "Claude Guard has its own copy of the same app, with a sign-in of its own, and leaves yours alone.", "Open Claude only from Claude Guard. Or uninstall the other one: Settings > Apps > Installed apps > Claude.", "installed");
    }

    /// Runs Ways.cs behind the wall, many at once, and Claude Check with them, while everything that leaves this PC is recorded
    List<string> drives = new List<string>();
    List<Row> Tries(Wall w) {
        var parts = new List<string>(); for (int i = 0; i < 6; i++) parts.Add("read " + i + "/6"); for (int i = 0; i < 10; i++) parts.Add("out " + i + "/10"); parts.Add("private 0/1"); parts.Add("files 0/1"); parts.Add("check 0/1"); parts.Add("home 0/1"); var got = new Dictionary<string, string>(); List<byte[]> packets = null; string folder = Path.Combine(Program.Data, "tries"); Directory.CreateDirectory(folder); int done = 0;
        using (var r = new Record()) {
            Record.Own(cards); var more = new Dictionary<string, string> { { "CG_DNS", Found.Four(0, 13) }, { "CG_ROUTER", Found.Four(0, 17) }, { "CG_SHUT", string.Join("|", Shut()) }, { "CG_SESSION", "" + w.Session }, { "CG_PLACES", Wall.Open(userSid, home) } };
            Func<string, string> run = part => {
                string file = Path.Combine(folder, Regex.Replace(part, @"\W", "-") + ".txt"), text = ""; SafeFileHandle j = null;
                try { using (var f = File.Open(file, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) using (var p = w.Start("\"" + Program.Exe + "\" --probe " + part + " \"" + home.TrimEnd('\\') + "\"", w.Home, new SafeFileHandle(f.SafeFileHandle.DangerousGetHandle(), false), false, out j, more)) { if (!p.Wait(75000)) Say(part + " did not end"); else if (p.Code != 0) Say(part + " ended with " + p.Code.ToString("x")); } using (var s = new StreamReader(File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))) text = s.ReadToEnd(); } catch (Exception e) { Say(part + ": " + e.Message); } finally { if (j != null) { Win.TerminateJobObject(j, 0); j.Dispose(); } }
                return text;
            };
            Parallel.ForEach(parts, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(4, Math.Min(18, Environment.ProcessorCount * 2)) }, part => { string text = run(part); lock (got) { got[part] = text; Phase("Trying every way around the wall", ++done * 100 / parts.Count); } }); packets = r.End(cards);
            // a drive that Claude cannot open, though you can: its device is left to its own permissions, and it is tried once more
            var shut = Found.Read(got["files 0/1"]).Where(f => f.Name.StartsWith("drive ") && f.Refused).Select(f => f.Name.Substring(6)).Where(Doors.Leave).ToList();
            if (shut.Count > 0) { Say("closed to Claude by the rule for drives, so left to their own permissions: " + string.Join(" ", shut)); lock (one) if (wall != null) wall.Again(); got["files 0/1"] = run("files 0/1"); }
        }
        for (int i = 0; Directory.Exists(folder) && i < 10; i++) try { Directory.Delete(folder, true); } catch (IOException) { Thread.Sleep(200); } catch (UnauthorizedAccessException) { Thread.Sleep(200); }
        Func<string, List<Tried>> of = kind => Found.Read(string.Join("\n", got.Where(g => g.Key.StartsWith(kind + " ")).Select(g => g.Value))); var rows = new List<Row>(); var there = new HashSet<string>(Ways.Private(home).Where(x => x.Path == null || File.Exists(x.Path) || Directory.Exists(x.Path)).Select(x => x.Name));
        var read = of("read"); var tried = of("out"); foreach (var part in got.Where(g => g.Value.Trim() == "")) Say("nothing from " + part.Key); Say("tried " + read.Count + " ways to read, " + tried.Count + " ways out, " + (packets == null ? "not recorded" : packets.Count + " packets")); var files = of("files"); var place = Found.Places(files); if (place != null) rows.Add(place); var bare = Found.Bare(Doors.Read(), Vpn.Folders(port, home).Concat(new[] { Environment.GetFolderPath(Environment.SpecialFolder.Windows) }).Concat(Options.Keys ? new string[0] : new[] { home })); if (bare != null) rows.Add(bare); drives = files.Where(f => f.Name.StartsWith("drive ") && !f.Refused).Select(f => f.Name.Substring(6)).ToList(); if (place != null && place.Level < 2) Say("files: " + string.Join("; ", files.Select(f => f.Name + " " + f.Got)));
        rows.AddRange(Found.Reading(read, own, Options.Localhost)); rows.AddRange(Found.Private(of("private"), there, Options.Keys)); rows.AddRange(Found.Leaving(tried, packets, 0, own));
        try { rows.AddRange(Talk.Json.Deserialize<List<Row>>(got["check 0/1"]) ?? new List<Row>()); } catch (Exception e) { Say("check inside: " + e.Message); rows.Add(Hint(Found.Seen, "Claude Check, behind the wall", "Did not run", "It looks once more at everything an ordinary app can see here.", "Check again.")); }
        rows.RemoveAll(r => r.Group == Found.Seen && (r.Title == "Time zone" || r.Title == "Region" || r.Title == "Languages")); rows.AddRange(Found.Home(of("home"), Options.Zone, Options.Region, TimeZoneInfo.Local.BaseUtcOffset));
        if (Options.Microphone) foreach (var r in rows.Where(r => r.Title == "Microphone" && r.Level == 1)) r.Chosen = true;
        rows.Add(Fine(Found.Seen, "Titles of your open windows", "Can be read, and simple text in them", "Every program on the same desktop can read them. In ordinary programs, such as browsers, Claude cannot type or follow your keyboard.", "can be read")); rows.Add(Found.Screen(Options.Screen)); rows.Add(Hint(Found.Seen, "What you type into some Store apps", "Could be followed, also in the search of the Start menu", "Windows trusts these apps even less than Claude. So Claude, or a program that it starts, could follow the keys you press in them and photograph their windows. Not in ordinary programs, such as browsers.", "Do not type passwords into apps from the Store or into the Start menu while Claude is open.", "could be followed"));
        return rows;
    }
    /// Of the places that stay closed to Claude those that belong to your VPN app, with a file in each
    IEnumerable<string> Shut() { foreach (string d in Vpn.Folders(port, home)) { yield return d; string f = null; try { f = Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).FirstOrDefault(); } catch (IOException) { } catch (UnauthorizedAccessException) { } if (f != null) yield return f; } }

    // ---------- Claude ----------
    void Open(string what) {
        if (what == "terminal") try { state.Code = "Looking for the newest Claude Code"; if (gate.Open() == null) Code.Fetch(Aside, (t, n) => state.Code = t + ", " + n + "%"); } catch (Exception e) { Say("Claude Code: " + e); state.Problem = "Claude Code could not be fetched: " + e.Message; return; } finally { state.Code = ""; }
        string shut = gate.Open(); lock (one) {
            if (Store.Gone != null) { state.Good = false; state.Problem = "Claude was not started: drive " + Store.Gone + ", where it is, is not there."; return; } if (wall == null || Claude.Exe == null || state.Busy) return; if (shut != null) { state.Good = false; state.Problem = "Claude was not started: " + Gate.Text(gate.State) + "."; return; } if (Others().Count > 0) { state.Good = false; state.Problem = "Claude was not started: another Claude without protection is open."; return; }
            bool app = what == "claude"; try {
                wall.Again(); wall.Ready(Options.Screen); string line, folder; if (app) { string exe = Claude.Exe; wall.Links(exe); try { Scheme.On(userSid); } catch (Exception e) { Say("sign-ins that come back: " + e.Message); } if (!Runs("claude")) { wall.Extensions(home); wall.Servers(); } line = "\"" + exe + "\" " + wall.App + (Options.Region ? "" : Shown.Speak(userSid)); folder = Path.GetDirectoryName(exe); } else { if (!Runs("claude")) wall.Servers(); folder = Kept.Text("terminal") ?? home; if (!Directory.Exists(folder)) folder = home; line = Wall.Terminal; }
                SafeFileHandle j; using (wall.Start(line, folder, null, true, out j, app ? wall.Tells() : null)) { runs.Add(new Run { Job = j, Kind = what }); state.Running = true; state.Problem = ""; Say(what + " started"); }
                if (app && !Runs("links")) try { SafeFileHandle k; using (wall.Start("\"" + Program.Exe + "\" --links", Program.Folder, null, false, out k)) runs.Add(new Run { Job = k, Kind = "links" }); } catch (Exception e) { Say("links: " + e.Message); }
                if (!Runs("hand")) try { SafeFileHandle you; if (WTSQueryUserToken(session, out you)) using (you) { var k = Win.Job(true); runs.Add(new Run { Job = k, Kind = "hand" }); using (Win.Start(you, "\"" + Program.Exe + "\" --hand " + wall.Sid.Value, Program.Folder, Account.Variables(you), new SafeHandle[] { k })) { } } } catch (Exception e) { Say("the helper for folders and dragging: " + e.Message); }
                if (owners == null) owners = new Owners(new[] { home }.Concat(Wall.Drives(true).Where(d => !home.StartsWith(d, StringComparison.OrdinalIgnoreCase)).Select(d => d + "\\")), wall.Sid, new SecurityIdentifier(userSid));
            } catch (Exception e) { Say("" + e); state.Problem = (app ? "Claude" : "The terminal") + " could not be started: " + e.Message; }
        }
    }
    Owners owners;
    static void Kill(Run r) { Win.TerminateJobObject(r.Job, 0); int left = Win.Emptied(r.Job, r.Kind == "links" || r.Kind == "hand" ? 5000 : 15000); r.Job.Dispose(); Say(r.Kind + " ended" + (left == 0 ? "" : ", still ending: " + left)); }
    void End() { if (frozen) foreach (var r in runs) Win.Freeze(r.Job, false); foreach (var r in runs) Kill(r); runs.Clear(); if (wall != null) wall.Lent.Close(); try { Scheme.Off(); } catch (Exception e) { Say("sign-ins that come back: " + e.Message); } if (owners != null) { owners.Dispose(); owners = null; } frozen = state.Running = false; }
    /// The gate opened or shut
    void Passes(Why now) {
        Say("gate: " + now); if (now != Why.Open) Cut(); if (wall == null) return; lock (one) { now = gate.State; if (runs.Count == 0) return; bool ice = now == Why.New || now == Why.Real; if (ice == frozen) return; foreach (var r in runs) Win.Freeze(r.Job, ice); frozen = ice; }
        // an address that was not seen before could be a new one of your own provider's: yours are found out anew
        if (now == Why.New || now == Why.Real) Task.Run(() => { try { Show(); if (now == Why.New) { Known(); gate.Look(); } } catch (Exception e) { Say("window: " + e.Message); } });
    }
    /// The Claude app wants to tell you something, or to show you a file in its folder, and Windows does not do that for it: the helper does
    void Ring() {
        Bell b = null; while (!over) { Thread.Sleep(b == null ? 2000 : 500); try { Wall w = wall; if (w == null || !state.Running) { b = null; continue; } if (b == null) b = new Bell(w.Home); else if (!frozen) { List<string> files; if (b.Look(out files) > 0) Hand.Ask("notice", "", session); foreach (string f in files) Hand.Ask("folder", f, session); } } catch (Exception e) { Say("notifications: " + e.Message); Thread.Sleep(10000); } }
    }
    /// Brings up the window, as you, to say why Claude is paused
    void Show() { SafeFileHandle t; if (!WTSQueryUserToken(session, out t)) return; using (t) using (Win.Start(t, "\"" + Program.Exe + "\"", Program.Folder, Account.Variables(t), new SafeHandle[0], null, null, true)) { } }
    [DllImport("wtsapi32.dll", SetLastError = true)] public static extern bool WTSQueryUserToken(int session, out SafeFileHandle token);

    /// Looks at your VPN every now and then. No protection depends on how often: each new connection waits for a look of its own (Gate.Sure), and one that has passed keeps
    /// its address. This is so that Claude is paused, and the window tells, also while nothing is asked for. So it may be seldom while Claude has nothing to say
    void Eyes() {
        long also = 0; while (!over) {
            Thread.Sleep(1500); try {
                Wall w = wall; if (w == null || !state.Running && (state.Busy || Now - asked > 20000)) continue; long quiet = w.Passage.Quiet, pace = gate.State != Why.Open ? 5000 : !state.Running ? 15000 : quiet < 30000 ? 5000 : quiet < 600000 ? 15000 : 60000;
                // another program at your VPN app's port, or another network, is seen at once: that takes no question to anybody
                // The other websites have a time of their own: while Claude is busy its connections look at the big ones and at Claude's all the time, and never at these
                bool others = gate.State == Why.Open && Now - also > (quiet < 30000 ? 14000 : 55000); if (!others && gate.Age < pace && gate.Counts()) continue; if (gate.Look() == Why.Open && others) { also = Now; gate.Also(); }
            } catch (Exception e) { Say("" + e); }
        }
    }

    /// A service of Windows that starts opens its ports to everybody. Windows says at once that it starts; then they are closed to Claude, one after the other as they come
    readonly AutoResetEvent started = new AutoResetEvent(false);
    void Late() {
        try { using (var starts = new Doors.Starts(() => started.Set())) { Say("told about " + starts.Count + " services"); while (!over) {
            if (started.WaitOne(5000)) foreach (int ms in new[] { 0, 50, 100, 200, 400, 800, 1500, 3000 }) { if (over || started.WaitOne(ms)) { started.Set(); break; } var w = wall; if (w != null && (state.Running || Now - asked < 20000)) try { w.Late(); } catch (Exception e) { Say("" + e); } }
        } } } catch (Exception e) { Say("services: " + e); }      // then it is seen within two seconds (Watch)
    }

    string warned = "";
    void Watch() {
        long rules = 0, loose = 0; bool told = false; while (!over) {
            Thread.Sleep(2000); try {
                Wall w = wall; bool looked = Now - asked < 20000;
                // without waiting for anything else that goes on here
                if (w != null && (state.Running || looked)) { w.Again(); if (Now - rules > 10000) { rules = Now; if (!w.Whole()) Say("the rules in Windows' filter were gone, and are back"); } }
                // your other Claude, opened meanwhile, has no protection
                if (state.Running && Now - loose > 10000) { loose = Now; state.Loose = Others().Count > 0; if (state.Loose && !told) { Say("another Claude is open"); Show(); } told = state.Loose; } else if (!state.Running) state.Loose = told = false;
                lock (one) { foreach (var r in runs.Where(r => Win.Count(r.Job) == 0).ToList()) { runs.Remove(r); Kill(r); } if (runs.Count > 0 && !Runs("claude") && !Runs("terminal") || runs.Count == 0 && state.Running) End(); }
                if (w != null && state.Running) w.Lent.Tidy(); if (w != null && state.Running && Taste.Light(userSid, w.Sid.Value)) w.Look();
                var seen = gate.Last; string land = seen == null ? "" : seen.Country, was = Kept.Text("country"); if (state.Running && gate.State == Why.Open && land != "" && was != null && was != land && warned != land) { warned = land; state.Warn = "Your VPN's country changed from " + Zone.Name(was) + " to " + Zone.Name(land) + ". Claude goes on, as you confirmed this address."; Say("another country"); if (Hand.Ask("country", "", session) != 0) Show(); }
                if (!state.Running && !state.Busy && Now - asked > 90000) { Say("nobody is here"); Task.Run(() => Stop()); return; }
            } catch (Exception e) { Say("" + e); }
        }
    }
}

/// Names of websites that lead to something at your home. Looked up through your VPN, over https
class Names {
    readonly Dictionary<string, KeyValuePair<DateTime, string>> known = new Dictionary<string, KeyValuePair<DateTime, string>>();
    /// `port`: of the passage to ask over
    public string Refuse(string host, int port, List<byte[]> homes) {
        if (Regex.IsMatch(host, @"(^|\.)(claude\.ai|claude\.com|anthropic\.com)$") || host.Contains(":") || Regex.IsMatch(host, @"^[\d.]+$")) return null; KeyValuePair<DateTime, string> k; lock (known) if (known.TryGetValue(host, out k) && k.Key > DateTime.UtcNow) return k.Value; string no = null; bool any = false;
        foreach (string by in new[] { "cloudflare-dns.com/dns-query", "dns.google/resolve" }) { string t = null; try { var all = new[] { "A", "AAAA" }.Select(q => Net.Within(10, () => Ask("https://" + by + "?ct=application/dns-json&name=" + Uri.EscapeDataString(host) + "&type=" + q, port))).ToArray(); t = all[0].Result + "\n" + all[1].Result; } catch (Exception) { } if (t == null || !t.Contains("\"Status\"")) continue; any = true; no = Judge(t, homes); break; }
        if (!any) return "the name of this website could not be checked"; lock (known) { if (known.Count > 5000) known.Clear(); known[host] = new KeyValuePair<DateTime, string>(DateTime.UtcNow.AddMinutes(5), no); } return no;
    }
    /// The connection is kept for the next names: that is faster, and it was looked at when it began
    static string Ask(string url, int port) { var r = Claude.Ask(url, port); r.Timeout = r.ReadWriteTimeout = 9000; r.ServicePoint.ConnectionLimit = 6; using (var a = r.GetResponse()) using (var s = new StreamReader(a.GetResponseStream())) return s.ReadToEnd(); }
    /// The answers of a name server, as JSON. Null: all of them are on the internet
    public static string Judge(string json, List<byte[]> homes) { foreach (Match m in Regex.Matches(json, "\"data\"\\s*:\\s*\"([^\"]+)\"")) { System.Net.IPAddress a; if (System.Net.IPAddress.TryParse(m.Groups[1].Value, out a) && (m.Groups[1].Value.Contains(":") || m.Groups[1].Value.Count(c => c == '.') == 3)) { string no = Places.Refuse(a, homes); if (no != null) return no; } } return null; }
}

/// Your language, region, keyboards and light or dark, as Claude's account starts with those of a new PC. What Claude is shown as its region comes after that (see Shown)
static class Taste {
    static readonly string[] Keys = { @"Control Panel\International", @"Keyboard Layout", @"Software\Microsoft\CTF", @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", @"Software\Microsoft\InputMethod\Settings", @"Control Panel\Accessibility" };
    public static void Copy(string from, string to, bool region) {
        // what was there from the last time goes first: a language that you no longer have, or your region from before the switch
        foreach (string k in Keys) try { using (var a = Registry.Users.OpenSubKey(from + "\\" + k)) if (a != null) { if (Array.IndexOf(Keys, k) < 3) Registry.Users.DeleteSubKeyTree(to + "\\" + k, false); using (var b = Registry.Users.CreateSubKey(to + "\\" + k)) All(a, b); } } catch (Exception) { }
        try { using (var a = Registry.Users.OpenSubKey(from + @"\Control Panel\Desktop")) using (var b = Registry.Users.CreateSubKey(to + @"\Control Panel\Desktop")) foreach (string v in new[] { "PreferredUILanguages", "LogPixels", "Win8DpiScaling", "FontSmoothing", "FontSmoothingType", "FontSmoothingGamma", "FontSmoothingOrientation" }) { object o = a.GetValue(v); if (o != null) b.SetValue(v, o, a.GetValueKind(v)); } } catch (Exception) { }
        if (region) Shown.Region(to);
    }
    /// Light or dark, if you changed that while Claude is open. Whether you did
    public static bool Light(string from, string to) {
        string at = "\\" + Keys[3]; try { using (var a = Registry.Users.OpenSubKey(from + at)) using (var b = Registry.Users.OpenSubKey(to + at, true)) { if (a == null || b == null) return false; bool other = false; foreach (string v in a.GetValueNames()) { object o = a.GetValue(v); if (o is int && !o.Equals(b.GetValue(v))) { b.SetValue(v, o, RegistryValueKind.DWord); other = true; } } return other; } } catch (Exception) { return false; }
    }
    static readonly Regex Never = new Regex(@"^(PATH|TEMP|TMP|OneDrive.*|HTTPS?_PROXY|ALL_PROXY|NO_PROXY|NODE_OPTIONS|PYTHONPATH|TZ|CLAUDE_GUARD_.*|GIT_CONFIG_.*|USERPROFILE|APPDATA|LOCALAPPDATA|HOME|HOMEPATH|HOMEDRIVE|USERNAME|USERDOMAIN|COMPUTERNAME|BROWSER)$", RegexOptions.IgnoreCase), Secret = new Regex("KEY|TOKEN|SECRET|PASS|CREDENTIAL|AUTH", RegexOptions.IgnoreCase);
    static Dictionary<string, string> Own(string sid) { var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); using (var k = Registry.Users.OpenSubKey(sid + @"\Environment")) if (k != null) foreach (string v in k.GetValueNames()) { string s = k.GetValue(v, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string; if (s != null) all[v] = s; } return all; }
    /// `%NAME%` in there means your own folders and variables, not those of Claude's account
    static string Full(string s, string home, Dictionary<string, string> own) {
        for (int i = 0; i < 4 && s.Contains("%"); i++) s = Regex.Replace(s, "%([^%;]+)%", m => { string n = m.Groups[1].Value, v; switch (n.ToUpperInvariant()) { case "USERPROFILE": case "HOME": return home; case "APPDATA": return home + @"\AppData\Roaming"; case "LOCALAPPDATA": return home + @"\AppData\Local"; } return own.TryGetValue(n, out v) ? v : Environment.GetEnvironmentVariable(n, EnvironmentVariableTarget.Machine) ?? Environment.GetEnvironmentVariable(n) ?? ""; }); return s;
    }
    /// The variables that you set for your programs. Those with keys in them only if keys are open to Claude
    public static Dictionary<string, string> Variables(string sid, string home, bool keys) { var own = Own(sid); return own.Where(v => !Never.IsMatch(v.Key) && (keys || !Secret.IsMatch(v.Key))).ToDictionary(v => v.Key, v => Full(v.Value, home, own)); }
    /// Where your own programs are, so that a terminal finds them. Not the stand-ins for Store apps: they start only for you
    public static string Paths(string sid, string home) { var own = Own(sid); string p; return own.TryGetValue("Path", out p) ? string.Join(";", Full(p, home, own).Split(';').Where(x => x.Trim() != "" && !x.TrimEnd('\\').EndsWith(@"\Microsoft\WindowsApps", StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase)) : ""; }
    public static void All(RegistryKey a, RegistryKey b) { foreach (string v in a.GetValueNames()) b.SetValue(v, a.GetValue(v, null, RegistryValueOptions.DoNotExpandEnvironmentNames), a.GetValueKind(v)); foreach (string k in a.GetSubKeyNames()) using (var c = a.OpenSubKey(k)) using (var d = b.CreateSubKey(k)) if (c != null && d != null) All(c, d); }
}

/// What Claude makes belongs to its own account. Git then refuses to let you work in a project that Claude made or fetched, so such a project is made yours
class Owners : IDisposable {
    readonly List<FileSystemWatcher> all = new List<FileSystemWatcher>(); readonly SecurityIdentifier claude, you;
    /// `places`: your own folder, and your other drives
    public Owners(IEnumerable<string> places, SecurityIdentifier claude, SecurityIdentifier you) {
        this.claude = claude; this.you = you; string own = Store.Place; foreach (string place in places) try { var w = new FileSystemWatcher(place, ".git") { IncludeSubdirectories = true, InternalBufferSize = 65536, NotifyFilter = NotifyFilters.DirectoryName | NotifyFilters.FileName }; w.Created += (s, e) => Task.Run(() => { if (own != null && e.FullPath.StartsWith(own + "\\", StringComparison.OrdinalIgnoreCase)) return; Give(e.FullPath); Give(Path.GetDirectoryName(e.FullPath)); }); w.EnableRaisingEvents = true; all.Add(w); } catch (ArgumentException) { } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
    void Give(string path) { using (var h = Win.CreateFile(path, 0xA0000, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero)) if (!h.IsInvalid && claude.Equals(Win.Owner(h))) Win.Owner(h, you); }
    public void Dispose() { foreach (var w in all) w.Dispose(); }
}
