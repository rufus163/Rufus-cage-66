// What this PC answered (Facts), and the groups and levels that the window shows. Needs no Windows, so it can be tested anywhere.
using System;
using System.Collections.Generic;
using System.Linq;

enum Level { Real, Hint, Fine }
class Group {
    public string Id, Title, About, Icon;
    static Group G(string id, string title, string about, string icon) { return new Group { Id = id, Title = title, About = about, Icon = icon }; }
    public static readonly Group Address = G("address", "Your Real Address", "Every way Claude could learn it", "\uE774"), Cards = G("cards", "Every Network Address", "Wi-Fi, Ethernet, VPN and the rest, one by one", "\uE968"),
        Network = G("network", "VPN & Router", "What gives away your VPN, provider or home", "\uE705"), Claude = G("claude", "Claude on This PC", "Is it genuine, and what may it do?", "\uE99A"),
        Files = G("files", "Keys & Private Files", "What Claude can open without asking", "\uE8D7"), Person = G("person", "Name & Accounts", "Your name and e-mail addresses", "\uE77B"),
        Doing = G("doing", "What You Do Here", "Open windows, recent files and websites", "\uE7C4"), Asks = G("asks", "Camera, Screen & Location", "What Windows lets any app do", "\uE722"),
        Place = G("place", "Language & Region", "Ordinary settings that hint at where you are from", "\uE775"), Pc = G("pc", "This PC", "Serial numbers, devices and apps", "\uE977");
    public static readonly Group[] All = { Address, Cards, Network, Claude, Files, Person, Doing, Asks, Place, Pc };
}
/// A button: a page of Windows' settings, or a command to copy
class Step { public string Name, Open, Copy; }
class Finding {
    public Group Group; public Level Level; public string Title, Value, Why, Fix;
    public string Short;                                    // for the report, without what is private
    public List<string> Tags = new List<string>(); public Step[] Steps = new Step[0]; public bool Repeated, Missing;      // the same is in another group, so it counts once
    public string Id { get { return Group.Id + "/" + Title + "/" + Value; } }
}

// ---------- what this PC answers ----------
class Address { public string Text; public bool Temporary; public override string ToString() { return Text; } }
class Card {
    public string Name = "", About = "", Id = "", Mac = "", Suffix = ""; public int Index, Index6; public bool Own, Tunnel, Wifi, Six;
    public List<Address> Addresses = new List<Address>(); public List<string> Gateways = new List<string>(), Dns = new List<string>();
    public IEnumerable<string> Real { get { return Own ? Addresses.Select(a => a.Text).Where(a => Answers.IsOwn(a) || Answers.FourInside(a) != null) : Enumerable.Empty<string>(); } }
}
class Seen { public string Site, Address, Country = ""; }
class Link { public string From, To; public int ToPort; }      // one open connection of Claude
/// Whether apps may use a thing: Windows' main switch, yours, the one for ordinary apps, and Claude's own. null: no answer
class Asked { public bool? Pc, You, Apps, Claude; public DateTime? ClaudeUsed; public List<string> UsedBy = new List<string>(); public bool Open { get { return Pc != false && You != false && Apps != false; } } }
class ClaudeFacts {
    public bool App, Genuine, Store, Boxed, Running, Code, CodeGenuine = true; public string Version = "", Signer, CodeVersion = "", Folder, Proxy; public List<string> Exes = new List<string>(), Services = new List<string>(), Autostart = new List<string>(), Policies = new List<string>();
    public List<Link> Links = new List<Link>(); public List<string> Tools = new List<string>(), ToolsWithKeys = new List<string>(), Free = new List<string>(), Hooks = new List<string>(), Browsers = new List<string>(), Elsewhere = new List<string>(), Unsafe = new List<string>(), Powers = new List<string>(), Trusted = new List<string>();
    public string Mode; public bool SkipsWarning, ProjectTools; public int Chats; public DateTime? OldestChat; public int KeepDays = 30;
}
class Facts {
    // network. Done says that the slower answers from outside are in, Missed which groups are not complete. Before is what this PC was seen as while no VPN was on
    public bool Done; public List<Group> Missed = new List<Group>(); public List<Card> Cards = new List<Card>(); public Card Own, Way; public string Proxy, ProxyScript, CodeProxy;
    public List<Seen> ClaudeSees = new List<Seen>(), CodeSees = new List<Seen>(), OthersSee = new List<Seen>(); public List<string> Around = new List<string>(), Calls = new List<string>(), Before = new List<string>(); public string Six, RouterSays, RouterHardware, NameServer, Opener;      // Opener: "" is nobody, null is not known
    public bool AsksAllCards, HasWifi; public string NetworkName; public List<string> Networks = new List<string>(), Passwords = new List<string>(), VpnApps = new List<string>(), Roots = new List<string>(), Hosts = new List<string>(); public int Neighbours;
    // person and place
    public string FullName = "", UserName = "", Computer = "", Owner, Git, Work; public bool Picture; public List<string> Accounts = new List<string>(), Games = new List<string>();
    public string Zone = "", Region = "", Format = ""; public List<string> Languages = new List<string>(), Keyboards = new List<string>();
    // files
    public Dictionary<string, int> Folders = new Dictionary<string, int>(); public List<string> OpenKeys = new List<string>(), KeyVariables = new List<string>(), Logins = new List<string>(), Browsing = new List<string>(), Mail = new List<string>(), Saved = new List<string>(), Linux = new List<string>(); public int SecretLines; public bool History;
    // what you do here
    public List<string> Windows = new List<string>(), Recent = new List<string>(), Started = new List<string>(), LookedUp = new List<string>(), Sticks = new List<string>(), Clipboard = new List<string>(); public int Programs; public bool ClipboardHistory, Notifications;
    // what Windows allows
    public Asked Camera = new Asked(), Microphone = new Asked(), Location = new Asked(); public bool Administrator, Elevated, NoUac, QuietUac;
    // the PC
    public string Serial, Hardware, WindowsId, Advertising, Model = "", System = ""; public List<string> Disks = new List<string>(), Screens = new List<string>(), Devices = new List<string>(), Apps = new List<string>(), Drives = new List<string>();
    public ClaudeFacts Claude;
}

static class Report {
    public static string LevelName(Level l) { return l == Level.Real ? "Fix this" : l == Level.Hint ? "Might be a risk" : "Not a risk"; }
    public static string Verdict(List<Finding> all, bool done = true) {
        var red = all.Where(f => f.Level == Level.Real && !f.Repeated).ToList(); bool address = red.All(f => f.Group == Group.Address);
        if (red.Count == 0 && done && all.Any(f => f.Missing)) return "Not everything could be looked at"; if (red.Count == 0) return done ? "Nothing gives away your real address" : "Checking your connection...";
        if (red.Count == 1) return address ? "One thing gives away your real address" : "One thing to fix"; return red.Count + (address ? " things give away your real address" : " things to fix");
    }
    /// With full, everything as it is; otherwise nothing private: no addresses, names or serial numbers, and not what you called your network cards
    public static string Text(List<Finding> all, bool full = false) {
        var lines = new List<string> { "Claude Check for Windows 1.0: " + Verdict(all) };
        foreach (Level l in Enum.GetValues(typeof(Level))) {
            var part = all.Where(f => f.Level == l && (full || !string.IsNullOrEmpty(f.Short))).ToList(); if (part.Count == 0) continue; lines.Add(""); lines.Add(LevelName(l));
            lines.AddRange(part.Select(f => "  " + (full || f.Group != Group.Cards ? f.Title + ": " : "") + (full ? (f.Tags.Count > 0 ? string.Join(", ", f.Tags) : f.Value.Replace("\n", ", ")) : f.Short)).Distinct());
        }
        return string.Join("\r\n", lines);
    }
}
