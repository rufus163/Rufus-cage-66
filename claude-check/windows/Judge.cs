// Says what the PC's answers mean: what gives away your real address, what might be a risk, and what is not. Needs no Windows.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

static class Judge {
    static Step Page(string name, string open) { return new Step { Name = name, Open = open }; }
    static Step Command(string name, string text) { return new Step { Name = name, Copy = text }; }
    const string Paste = " Copy the command, right-click the Start button, choose Terminal (Admin) and paste it there.";
    static string Quoted(string s) { return "'" + s.Replace("'", "''") + "'"; }
    static string Lines(IEnumerable<string> all) { return string.Join("\n", all); }
    static string Some(int n, string one, string many) { return n.ToString("N0", CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many); }
    static readonly string[] Services = { "claude.ai", "claude.com", "api.anthropic.com" };

    public static string Reach(Facts f) {
        if (f.Missed.Contains(Group.Claude)) return "The Claude app could not be looked at this time. Any ordinary Windows app can read all of this without asking you.";
        if (f.Claude == null || !f.Claude.App) return "The Claude app was not found here. Any ordinary Windows app can read all of this without asking you.";
        return f.Claude.Boxed ? "The Claude app runs in a sandbox of Windows, so it can read less than this." : "The Claude app can read all of this without asking you, like any ordinary Windows app.";
    }
    /// Whether something carries this PC's traffic elsewhere before it reaches the internet
    public static bool Tunnel(Facts f) { return f.Way != null && !f.Way.Own || f.Cards.Any(c => c.Tunnel && c.Addresses.Any(a => Answers.KindOf(a.Text) != Kind.Near)); }
    public static bool Vpn(Facts f) { return Tunnel(f) || f.Proxy != null; }

    public static List<Finding> All(Facts f) {
        var all = new List<Finding>(); Group g = null;
        Func<Level, string, string, string, string, Finding> add = (level, title, value, why, brief) => { var x = new Finding { Group = g, Level = level, Title = title, Value = value, Why = why, Short = brief }; all.Add(x); return x; };
        Func<Level, string, List<string>, string, string, Finding> tags = (level, title, list, why, brief) => { var x = add(level, title, string.Join(", ", list), why, brief); x.Tags = list; return x; };
        bool tunnel = Tunnel(f), vpn = Vpn(f), code = f.Claude != null && f.Claude.Code;
        // your own addresses, as far as this PC knows them. Without a VPN, what others see is one of them
        var real = f.Cards.SelectMany(c => c.Real.Select(a => Answers.FourInside(a) ?? a)).Concat(f.Around).Concat(new[] { f.RouterSays }.Where(Answers.IsOwn)).Concat(f.Before).Distinct().ToList();
        Func<string, bool> mine = a => a != null && real.Any(r => Answers.SameHome(r, a));
        string card = f.Own == null ? "?" : f.Own.Name; var ownSix = f.Cards.SelectMany(c => c.Real.Where(Answers.IsSix)).ToList();

        // ---------- your real address ----------
        g = Group.Address; string firewall = null;
        if (f.Claude != null && f.Claude.Exes.Count > 0 && f.Own != null) firewall = string.Join("; ", f.Claude.Exes.Select(e => "New-NetFirewallRule -DisplayName 'Claude only through the VPN' -Direction Outbound -Action Block -Program " + Quoted(e) + " -InterfaceAlias " + Quoted(card)));
        Action<string, List<Seen>, string, string, bool> sees = (title, seen, how, fix, here) => {
            if (seen.Count == 0) { if (f.Done) add(Level.Fine, title, "no answer", "There is no connection to them right now.", "no answer"); return; }
            string places = string.Join(", ", seen.Select(s => s.Country).Where(c => c != "").Distinct()), value = Lines(seen.GroupBy(s => s.Address + (s.Country == "" ? "" : "  (" + s.Country + ")")).Select(x => x.Key + "  " + string.Join(", ", x.Select(s => s.Site)))); if (places == "") places = "?";
            if (!vpn) add(Level.Real, title, value, "No VPN or proxy is on here, so this is your own address, unless your router has a VPN.", "no VPN, " + places).Fix = "Switch your VPN on. This looks again by itself.";
            else if (seen.Any(s => mine(s.Address))) { var x = add(Level.Real, title, value, seen.All(s => mine(s.Address)) ? "This is your own address: a connection around the VPN gets the same one, so the VPN does not carry it. " + how : "Some of these are your own address: your VPN lets part of the connections pass by. " + how, "own address, " + places); x.Fix = fix; }
            else if (here && seen.Select(s => s.Address).Where(a => !Answers.IsSix(a)).Distinct().Count() > 1) add(Level.Hint, title, value, "Several addresses, so your VPN app does not treat all of them alike. None of them is known to be your own.", "several, " + places).Fix = "Set your VPN app to its global mode, or give claude.ai, claude.com and anthropic.com the same rule.";
            else if (seen.All(s => real.Any(r => Answers.IsSix(r) == Answers.IsSix(s.Address)))) add(Level.Fine, title, value, "Not your own address, so your VPN does its work.", "VPN, " + places);
            else if (f.Done) add(Level.Hint, title, value, "Probably your VPN's address, but your own could not be found out to compare.", "probably VPN, " + places).Fix = "To be sure, quit Claude, switch the VPN off, wait until this has looked again, and switch it back on. Your own address is only remembered until you close this window.";
        };
        sees("What Claude's servers see", f.ClaudeSees, "", "Set your VPN app to its global mode, or make sure that its rules send claude.ai, claude.com and anthropic.com through the VPN.", true);
        // Claude Code goes by its own proxy setting and not by that of Windows
        if (code && (f.Proxy != null || f.CodeProxy != null) && (f.CodeSees.Count > 0 || f.Done)) sees("What they see of Claude Code", f.CodeSees, "Claude Code in a terminal does not use the proxy that is set in Windows, and nor do most of its tools.",
            "Switch your VPN app to its TUN mode (also called virtual network card, or enhanced mode), which takes every program along. Or give Claude Code your VPN app's HTTP port (SOCKS does not work): put \"HTTPS_PROXY\": \"http://127.0.0.1:PORT\" under \"env\" in settings.json in the folder .claude.", false);
        if (f.OthersSee.Count > 0 && vpn) {
            var own = f.OthersSee.Where(s => mine(s.Address)).ToList(); string value = Lines(f.OthersSee.Select(s => s.Address + "  " + s.Site));
            if (own.Count > 0) add(Level.Real, "What other websites see", value, "Your VPN app sends " + string.Join(" and ", own.Select(s => s.Site)) + " past the VPN, so your own address is seen there. An app only has to ask one such site.", "own address at " + string.Join(", ", own.Select(s => s.Site))).Fix = "Set your VPN app to its global mode. Sites from home may then be slower.";
            else if (f.ClaudeSees.Count > 0 && f.OthersSee.Any(s => !f.ClaudeSees.Any(c => c.Address == s.Address))) add(Level.Hint, "What other websites see", value, "Not the address that Claude sees. It is another one of your VPN, or your own if your VPN app lets some sites pass by.", "another address").Fix = "If you do not know it, set your VPN app to its global mode.";
            else if (f.ClaudeSees.Count > 0) add(Level.Fine, "What other websites see", value, "The same address that Claude sees. One of these sites is in China, where VPN apps often make an exception.", "the same as Claude");
            else if (f.OthersSee.All(s => real.Any(r => Answers.IsSix(r) == Answers.IsSix(s.Address)))) add(Level.Fine, "What other websites see", value, "Not your own address, so your VPN does its work. One of these sites is in China, where VPN apps often make an exception.", "VPN");
            else if (f.Done) add(Level.Hint, "What other websites see", value, "Probably your VPN's address, but your own could not be found out to compare.", "probably VPN");
        }
        var six = f.Cards.SelectMany(c => c.Real.Where(a => Answers.IsSix(a) && Answers.FourInside(a) == null).Select(a => new { Card = c, Text = a })).ToList();
        var still = f.Cards.Where(c => c.Own && c.Six && !six.Any(a => a.Card == c)).ToList();
        if (six.Count == 0) add(Level.Fine, "Public IPv6 address", "none", "There is none on your network cards, so no app can read one.", "none");
        else {
            string on = six[0].Card.Name; var x = add(Level.Real, "Public IPv6 address", Lines(six.Select(a => a.Text + "  (" + a.Card.Name + ")")), "Yours alone, and any app can read it, VPN or not. It names your internet provider and roughly where you live.", Some(six.Count, "address", "addresses") + " on " + string.Join(", ", six.Select(a => Plain(a.Card)).Distinct()));
            x.Fix = "Turn IPv6 off for this card. Almost everything works without it, and the second command turns it on again." + Paste; x.Steps = six.Select(a => a.Card.Name).Distinct().Select(n => Command("Copy Command", "Disable-NetAdapterBinding -Name " + Quoted(n) + " -ComponentID ms_tcpip6")).Take(1).Concat(new[] { Command("Copy Undo", "Enable-NetAdapterBinding -Name " + Quoted(on) + " -ComponentID ms_tcpip6") }).ToArray();
        }
        if (still.Count > 0) { var x = add(Level.Hint, "IPv6 is still switched on", string.Join(", ", still.Select(c => c.Name)), "No public IPv6 address there now, but Windows takes one as soon as a network offers it, such as at a friend's or over a phone.", string.Join(", ", still.Select(Plain).Distinct())); x.Fix = "Switch it off as well." + Paste; x.Steps = new[] { Command("Copy Command", string.Join("; ", still.Select(c => "Disable-NetAdapterBinding -Name " + Quoted(c.Name) + " -ComponentID ms_tcpip6"))), Command("Copy Undo", string.Join("; ", still.Select(c => "Enable-NetAdapterBinding -Name " + Quoted(c.Name) + " -ComponentID ms_tcpip6"))) }; }
        else if (six.Count == 0 && f.Cards.Any(c => c.Own)) add(Level.Fine, "IPv6 is switched off", "for every network card in use", "No network can give this PC a public IPv6 address, so it stays that way.", "everywhere");
        var four = f.Cards.SelectMany(c => c.Real.Where(a => !Answers.IsSix(a)).Select(a => a + "  (" + c.Name + ")")).ToList();
        if (four.Count > 0) add(Level.Real, "Public IPv4 address", Lines(four), "This PC is on the internet without a router in between, and any app can read its address.", Some(four.Count, "address", "addresses")).Fix = "Put a router between the PC and the internet, or ask your provider for one.";
        var hidden = f.Cards.SelectMany(c => c.Addresses.Select(a => a.Text)).Where(a => Answers.FourInside(a) != null).ToList();
        if (hidden.Count > 0) { var x = add(Level.Real, "Your IPv4 address inside another", Lines(hidden.Select(a => a + "  holds " + Answers.FourInside(a))), "Windows made an IPv6 address out of your real IPv4 one (Teredo or 6to4), and any app can read it.", "yes"); x.Fix = "Turn both off; hardly anything needs them any more." + Paste; x.Steps = new[] { Command("Copy Command", "netsh interface teredo set state disabled; netsh interface 6to4 set state disabled") }; }
        if (vpn && f.Own != null) {
            var past = f.Around.Where(a => !f.ClaudeSees.Any(s => s.Address == a)).ToList(); var seen = f.Around.Count > 0 && past.Count == 0;
            if (past.Count > 0) {
                var x = add(Level.Real, "Your address around the VPN", Lines(past), "An app can tie a connection to your card \"" + card + "\". It then skips the VPN and learns your real address. A website cannot do this, and an app has to do it on purpose.", "reachable over " + Plain(f.Own));
                x.Fix = "Turn on the kill switch in your VPN app, if it has one: it closes this for all programs." + (firewall == null ? "" : " Or let Windows Firewall keep only Claude off this card, so that it works through the VPN or not at all. Do it again after Claude updates, because the app's folder changes." + Paste);
                if (firewall != null) x.Steps = new[] { Command("Copy Command", firewall), Command("Copy Undo", "Remove-NetFirewallRule -DisplayName 'Claude only through the VPN'") };
            } else if (f.Done && !seen) add(Level.Fine, "Your address around the VPN", "not reachable", "A connection tied to your network card got no answer, so an app does not learn your real address this way.", "not reachable");
        }
        if (f.Calls.Count > 0 && vpn) {
            if (f.Calls.Any(mine)) add(Level.Real, "Voice and video calls", Lines(f.Calls), "Calls use another kind of connection (UDP), and yours goes past the VPN. An app or a website with calls learns your real address.", "own address").Fix = "Switch your VPN app to its TUN mode, and turn on UDP there if it has such a switch. Otherwise its kill switch stops these connections.";
            else if (f.ClaudeSees.Count > 0 && !f.Calls.All(c => f.ClaudeSees.Any(s => s.Address == c))) add(Level.Hint, "Voice and video calls", Lines(f.Calls), "Calls show another address than Claude's servers see. " + (real.Count == 0 ? "It may be your own." : "It is not known to be your own; some VPNs use several."), "another address");
            else add(Level.Fine, "Voice and video calls", Lines(f.Calls), "Calls use another kind of connection (UDP), and that goes through the VPN as well.", "VPN");
        } else if (f.Done && vpn) add(Level.Fine, "Voice and video calls", "no answer", "Calls use another kind of connection (UDP), which does not get out at all. So it gives nothing away.", "no answer");
        if (f.Six != null && vpn) {
            if (mine(f.Six)) add(Level.Real, "IPv6 connections", f.Six, "Your VPN only takes IPv4 along. Whatever has an IPv6 address, as Claude's servers do, may be reached with your own one.", "own address").Fix = "Turn IPv6 on in your VPN app if it has that, or turn it off on the network card, as said under Public IPv6 address.";
            else add(Level.Fine, "IPv6 connections", f.Six, "They go through the VPN as well.", "VPN");
        }
        if (Answers.IsOwn(f.RouterSays) && vpn) add(Level.Real, "Your router tells your address", f.RouterSays, "Any program at home may ask the router for its address on the internet (UPnP or NAT-PMP), and yours answers, VPN or not. An app has to do it on purpose.", "it does").Fix = "Turn off UPnP and NAT-PMP in your router's settings. Some games and consoles then need a port opened by hand.";
        else if (f.Done && f.Own != null) add(Level.Fine, "Your router tells your address", "it does not", f.RouterSays == null ? "The router did not answer when it was asked for its address on the internet." : "It only knows an inner address of your provider: " + f.RouterSays + ".", "no");

        // ---------- every address ----------
        g = Group.Cards;
        foreach (var c in f.Cards.OrderBy(c => c == f.Own ? 0 : c.Own ? 1 : c.Tunnel ? 2 : 3).ThenBy(c => c.Name)) foreach (var a in c.Addresses.OrderBy(a => Answers.IsSix(a.Text)).ThenBy(a => Answers.KindOf(a.Text))) {
            bool inVpn = c.Tunnel || f.Way == c && !c.Own; string t = a.Text, title = c.Name + (Answers.IsSix(t) ? ", IPv6" : ", IPv4"), inside = Answers.FourInside(t), brief = Plain(c) + (Answers.IsSix(t) ? ", IPv6: " : ", IPv4: "); var kind = Answers.KindOf(t);
            if (c.Own && inside != null) add(Level.Real, title, t, "Has your real IPv4 address in it: " + inside + ".", brief + "has the real IPv4 inside").Repeated = true;
            else if (c.Own && kind == Kind.Own) add(Level.Real, title, t, "Public: yours alone on the whole internet." + (Answers.HardwareInside(t) ? " It also has the hardware address of your network card in it, which never changes." : a.Temporary ? " The last part changes every day; the first part, your home's, does not." : ""), brief + "public" + (Answers.HardwareInside(t) ? " with hardware address" : a.Temporary ? ", temporary" : "")).Repeated = true;
            else if (kind == Kind.Own && ownSix.Any(o => Answers.SameHome(o, t))) add(Level.Real, title, t, "It is in your VPN, but has the same first half as your home's addresses.", brief + "public, from your home").Repeated = true;
            else if (kind == Kind.Own && inVpn) add(Level.Hint, title, t, "Public, but it belongs to your VPN and not to your home. If your VPN gives each customer an address of their own, it can recognise you.", brief + "public, from the VPN");
            else if (kind == Kind.Own) add(Level.Fine, title, t, "Looks public, but this card only exists inside your PC.", brief + "inside the PC");
            else if (kind == Kind.Near && Answers.IsSix(t)) { if (Answers.HardwareInside(t) && c.Own) add(Level.Hint, title, t, "Only works between neighbours in your home network. But the hardware address of your card is in it, which never changes and recognises this PC.", brief + "local, with hardware address"); else add(Level.Fine, title, t, "Only works between neighbours in your home network, and says nothing about you. Every card has one.", brief + "local"); }
            else if (kind == Kind.Near) add(Level.Fine, title, t, "Windows made it up because this card got no address.", brief + "made up");
            else if (inVpn) add(Level.Fine, title, t, "An inner address of your VPN. It shows that you use one, not who or where you are.", brief + "inside the VPN");
            else if (!c.Own) add(Level.Fine, title, t, "A network inside this PC" + (c.About.IndexOf("Hyper-V", StringComparison.OrdinalIgnoreCase) >= 0 ? ", for Linux (WSL), Docker or virtual machines." : "."), brief + "inside the PC");
            else if (Answers.IsSix(t)) add(Level.Hint, title, t, "Private, and does not say where you are. But its first half is the same for all devices in your home and in no other, so it can recognise your home network.", brief + "only at home");
            else add(Level.Fine, title, t, "Your home network's inner address. Millions of homes have the same one.", brief + "home network");
        }

        // ---------- VPN and router ----------
        g = Group.Network;
        var signs = f.Cards.Where(c => c.Tunnel).Select(c => c.Name + " (" + c.About + ")").Concat(f.VpnApps).Distinct().ToList();
        if (tunnel || signs.Count > 0) tags(Level.Hint, tunnel ? "A VPN is on" : "A VPN app is here", signs.Count > 0 ? signs : new List<string> { f.Way.Name + " (" + f.Way.About + ")" }, "An app can tell that you use a VPN, so that the address it sees is probably not your own. It does not learn your real address or where you are from this. Many people use one for work or privacy.", tunnel ? "on" : "installed");
        if (f.Proxy != null) add(Level.Hint, "Proxy in Windows", f.Proxy + (f.ProxyScript == null ? "" : "\n" + f.ProxyScript), "Set by your VPN app. It shows that you use one. Only programs that look at this setting go through it; Claude Code, games and many tools do not.", f.Proxy.Contains("127.0.0.1") || f.Proxy.Contains("localhost") ? f.Proxy : "set").Steps = new[] { Page("Open Proxy Settings", "ms-settings:network-proxy") };
        else if (f.ProxyScript != null) add(Level.Hint, "Proxy in Windows", f.ProxyScript, "A script decides which sites go through a proxy.", "a script").Steps = new[] { Page("Open Proxy Settings", "ms-settings:network-proxy") };
        var servers = f.Cards.Where(c => c.Own || c.Tunnel).SelectMany(c => c.Dns).Distinct().ToList(); var provider = servers.Where(d => Answers.IsOwn(d) && !Answers.PublicNameServers.Contains(d) && !f.Cards.Any(c => c.Tunnel && c.Dns.Contains(d))).ToList();
        var home = servers.Where(d => Answers.IsSix(d) && ownSix.Any(o => Answers.SameHome(o, d))).ToList();
        if (home.Count > 0) tags(Level.Real, "Name servers", servers, home[0] + " is your router's public address, so it leads to your home like your own.", "your router's public address").Fix = "It goes away when IPv6 is switched off.";
        else if (servers.Count > 0) tags(provider.Count == 0 ? Level.Fine : Level.Hint, "Name servers", servers, provider.Count == 0 ? "Your router, your VPN app or a service that many people use." : string.Join(" and ", provider) + " probably " + (provider.Count == 1 ? "belongs" : "belong") + " to your internet provider, which says which one you have.", provider.Count == 0 ? servers.Count + ", none of a provider" : provider.Count + " probably of a provider");
        if (f.NameServer != null && vpn) {
            bool near = real.Any(r => !Answers.IsSix(r) && !Answers.IsSix(f.NameServer) && Answers.Bytes(r).Take(2).SequenceEqual(Answers.Bytes(f.NameServer).Take(2)));
            if (!real.Any(r => !Answers.IsSix(r))) add(Level.Hint, "Who looks names up for you", f.NameServer, "Websites see this server when your PC looks their name up. Whether it is your provider's could not be found out, because your own address is not known here.", "not compared");
            else {
                var x = add(near ? Level.Hint : Level.Fine, "Who looks names up for you", f.NameServer, near ? "This server belongs to the same network as your real address, so probably to your provider. It learns which sites you use, and those sites can see that you come through it." : "Websites see this server when your PC looks their name up. It is not in the network of your real address.", near ? "near your real address" : "not near your real address");
                if (near) x.Fix = "Let your VPN app look names up as well; the switch is often called DNS hijack, remote DNS or DNS leak protection.";
            }
        }
        if (tunnel && f.AsksAllCards && f.Own != null && f.Own.Dns.Count > 0) { var x = add(Level.Hint, "Windows asks every network for names", "on", "Windows may ask the name server of each network card at once, so also that of your normal connection. Your provider can then see which sites you look up, such as claude.ai. Claude itself does not learn anything by it.", "on"); x.Fix = "Let Windows ask only the VPN." + Paste; x.Steps = new[] { Command("Copy Command", @"reg add 'HKLM\SOFTWARE\Policies\Microsoft\Windows NT\DNSClient' /v DisableSmartNameResolution /t REG_DWORD /d 1 /f"), Command("Copy Undo", @"reg delete 'HKLM\SOFTWARE\Policies\Microsoft\Windows NT\DNSClient' /v DisableSmartNameResolution /f") }; }
        var suffixes = f.Cards.Where(c => c.Own).Select(c => c.Suffix).Where(s => !string.IsNullOrEmpty(s) && !new[] { "lan", "local", "home", "localdomain", "fritz.box", "router", "home.arpa" }.Contains(s.ToLowerInvariant())).Distinct().ToList();
        if (suffixes.Count > 0) tags(Level.Hint, "Name of your network", suffixes, "Your router or provider gives it out, and it often names the provider or a company.", "readable");
        if (f.RouterHardware != null) add(Level.Hint, "Router's hardware address", f.RouterHardware, "Any app can read it. Public maps list the hardware addresses of Wi-Fi routers with their place, so it can be looked up to find a home, if the router's Wi-Fi has the same or a neighbouring one.", "readable");
        if (f.NetworkName != null) add(Level.Hint, "Name of this network", f.NetworkName, "For Wi-Fi it is the name of the Wi-Fi. Those are listed on public maps, so an unusual one can be looked up to find a home.", "readable");
        if (f.Networks.Count > 0) { var x = tags(Level.Hint, "Networks you have used", f.Networks, "Names of homes, workplaces, hotels and cafes this PC was in. Any app can list them.", Some(f.Networks.Count, "name", "names")); if (f.HasWifi) { x.Fix = "Remove the ones you no longer need."; x.Steps = new[] { Page("Open Known Networks", "ms-settings:network-wifisettings") }; } }
        if (f.Passwords.Count > 0) tags(Level.Hint, "Wi-Fi passwords", f.Passwords, "Windows hands the passwords of these networks to an ordinary program, as this check just saw. It did not keep them.", Some(f.Passwords.Count, "readable", "readable"));
        if (f.Neighbours > 1) add(Level.Fine, "Other devices at home", Some(f.Neighbours, "device", "devices"), "Any app can see which devices are in your network. That says little about you, but helps to recognise your home.", f.Neighbours.ToString());

        // ---------- Claude ----------
        g = Group.Claude; var k = f.Claude; if (k == null || !k.App && !k.Code) add(Level.Fine, "Claude", "not found", "Neither the Claude app nor Claude Code was found. Any ordinary Windows app can read what is shown here.", "not found"); ClaudeItself(f, k ?? new ClaudeFacts(), tunnel, vpn, card, add, tags);

        // ---------- keys and files ----------
        g = Group.Files;
        if (f.Folders.Count > 0) tags(Level.Hint, "Your folders", f.Folders.Select(x => x.Key + ", " + Some(x.Value, "item", "items")).ToList(), "Windows does not ask before an app opens these. Claude looks in them when you ask it to, but nothing would stop an app that does so unasked.", string.Join(", ", f.Folders.Keys));
        if (f.Saved.Count > 0) { var x = tags(Level.Hint, "Passwords in Windows", f.Saved, "Windows keeps them locked for others, but gives them to any program that you run, without asking. This check only looked at the names.", Some(f.Saved.Count, "password", "passwords")); x.Fix = "Remove the ones you no longer need, under Windows Credentials."; x.Steps = new[] { Page("Open Credential Manager", "control.exe|/name Microsoft.CredentialManager") }; }
        if (f.OpenKeys.Count > 0) { var x = tags(Level.Hint, "SSH keys without a password", f.OpenKeys, "Whoever copies one of these files can use it at once.", Some(f.OpenKeys.Count, "key", "keys")); x.Fix = "Give each a password; the command asks for it."; x.Steps = f.OpenKeys.Where(n => !n.EndsWith(".ppk")).Take(3).Select(n => Command("Copy Command for " + n, "ssh-keygen -p -f \"$HOME\\.ssh\\" + n + "\"")).ToArray(); }
        if (f.Logins.Count > 0) tags(Level.Hint, "Logins in open files", f.Logins, "These programs keep your login in a file that any program you run can read.", string.Join(", ", f.Logins)).Fix = "Sign out in the ones you no longer use.";
        if (f.KeyVariables.Count > 0) { var x = tags(Level.Hint, "Keys in Windows' variables", f.KeyVariables, "Every program you start is handed these, Claude and its tools included.", Some(f.KeyVariables.Count, "variable", "variables")); x.Fix = "Delete the ones that no program needs all the time."; x.Steps = new[] { Page("Open Variables", "rundll32.exe|sysdm.cpl,EditEnvironmentVariables") }; }
        if (f.SecretLines > 0) { var x = add(Level.Hint, "Passwords in your command history", Some(f.SecretLines, "line", "lines"), "PowerShell keeps every command you ever typed. These look as if they have a password or key in them.", Some(f.SecretLines, "line", "lines")); x.Fix = "Open the history, delete those lines and save it."; x.Steps = new[] { Command("Copy Command", "notepad (Get-PSReadLineOption).HistorySavePath") }; }
        else if (f.History) add(Level.Fine, "Command history", "no passwords seen in it", "PowerShell keeps every command you typed. Any app can read that.", "nothing secret seen");
        if (f.Browsing.Count > 0) tags(Level.Hint, "Browsers", f.Browsing, "Any program you run can copy the list of the websites you visited." + (f.Browsing.Contains("Firefox logins") ? " Firefox also keeps the logins of open websites as they are, and saved passwords too, unless you set a primary password." : ""), string.Join(", ", f.Browsing)).Fix = f.Browsing.Contains("Firefox logins") ? "Set a primary password in Firefox, under Settings > Privacy & Security." : null;
        if (f.Mail.Count > 0) tags(Level.Hint, "Mail and messages", f.Mail, "These apps keep messages or their login in your user folder, where any program you run can reach it. Some lock it with a key that such a program can get as well.", Some(f.Mail.Count, "app", "apps"));
        if (f.Linux.Count > 0) tags(Level.Hint, "Linux on this PC", f.Linux, "The files in these are open to Windows programs too.", Some(f.Linux.Count, "system", "systems"));

        // ---------- name and accounts ----------
        g = Group.Person;
        if (f.Accounts.Count > 0) tags(Level.Hint, "Your accounts", f.Accounts, "From your Microsoft account, OneDrive, Office and the browsers you are signed in to. Any app can read these addresses and names.", Some(f.Accounts.Count, "address or name", "addresses and names"));
        add(Level.Hint, "Your name on this PC", (string.IsNullOrEmpty(f.FullName) ? "" : f.FullName + "  ") + "(" + f.UserName + ")" + (string.IsNullOrEmpty(f.Owner) || f.Owner == f.FullName || f.Owner == f.UserName ? "" : "\nWindows is registered to " + f.Owner), "The name in brackets is also part of the path of every file you open in an app.", "readable");
        if (f.Git != null) add(Level.Hint, "Name and e-mail in Git", f.Git, "From .gitconfig in your user folder. It also goes into every commit you make.", "readable");
        if (f.Work != null) add(Level.Hint, "Work or school", f.Work, "This PC is joined to an organisation, and any app can read which.", "readable");
        if (f.Games.Count > 0) tags(Level.Hint, "Steam accounts", f.Games, "Steam keeps the names of everyone who signed in here.", Some(f.Games.Count, "name", "names"));
        if (f.Picture) add(Level.Hint, "Your account picture", "readable", "Windows keeps it in a public folder. It may show your face.", "readable").Steps = new[] { Page("Open Settings", "ms-settings:yourinfo") };

        // ---------- what you do here ----------
        g = Group.Doing;
        if (f.LookedUp.Count > 0) { var x = tags(Level.Hint, "Websites looked up lately", f.LookedUp, "Windows remembers the sites and servers all your programs asked for, for a while, and shows them to any app.", Some(f.LookedUp.Count, "name", "names")); x.Fix = "This empties the list; it fills up again."; x.Steps = new[] { Command("Copy Command", "ipconfig /flushdns") }; }
        if (f.Windows.Count > 0) tags(Level.Hint, "Open windows", f.Windows, "Any app can read the titles of all windows, with the names of documents, websites and chats in them.", Some(f.Windows.Count, "title", "titles"));
        if (f.Recent.Count > 0) { var x = tags(Level.Hint, "Files you opened lately", f.Recent, "Windows keeps this list for the Start menu and Explorer.", Some(f.Recent.Count, "file", "files")); x.Fix = "Turn off \"Show recommended files in Start, recent files in File Explorer\" and Windows forgets them."; x.Steps = new[] { Page("Open Start Settings", "ms-settings:personalization-start") }; }
        if (f.Started.Count > 0) tags(Level.Hint, "Programs you started", f.Started, "Windows counts how often and when you started each.", Some(f.Started.Count, "program", "programs"));
        if (f.Notifications) add(Level.Hint, "Notifications", "readable", "Windows keeps the text of the last notifications of all apps in a file, messages and codes included.", "readable");
        add(f.Clipboard.Count > 0 || f.ClipboardHistory ? Level.Hint : Level.Fine, "Clipboard", (f.Clipboard.Count == 0 ? "empty" : string.Join(", ", f.Clipboard)) + (f.ClipboardHistory ? ", and a history is kept" : ""), "Any app can read what you copied last, without a sign of it" + (f.Clipboard.Contains("text") ? "; right now that is text." : "."), (f.Clipboard.Count == 0 ? "empty" : "in use") + (f.ClipboardHistory ? ", history on" : "")).Steps = new[] { Page("Open Clipboard Settings", "ms-settings:clipboard") };
        if (f.Sticks.Count > 0) tags(Level.Hint, "USB drives you have used", f.Sticks, "Windows keeps a list of every USB drive that was ever plugged in.", Some(f.Sticks.Count, "drive", "drives"));
        add(Level.Fine, "Running programs", Some(f.Programs, "program", "programs"), "Any app can list them. The names are much the same on every PC, but your VPN app is among them.", f.Programs.ToString());

        // ---------- camera, screen and location ----------
        g = Group.Asks; bool boxed = k != null && k.Boxed;
        Action<string, Asked, string, string, string> may = (title, a, what, page, open) => {
            string used = a.ClaudeUsed == null ? "" : "\nClaude used it last on " + a.ClaudeUsed.Value.ToString("d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture), by = a.UsedBy.Count == 0 ? "" : " Last used by: " + string.Join(", ", a.UsedBy.Take(6)) + ".";
            Finding x; if (!a.Open) x = add(Level.Fine, title, "off for ordinary apps" + (a.Claude == true ? ", on for Claude" : "") + used, "Windows refuses it to " + (a.Pc == false || a.You == false ? "all apps." : "apps that do not come from its Store.") + by, "off" + (a.ClaudeUsed == null ? "" : ", Claude has used it"));
            else { x = add(a.Claude == false ? Level.Fine : Level.Hint, title, a.Claude == false ? "on, but off for Claude" + used : "on for all ordinary apps" + used, what + by, a.Claude == false ? "off for Claude" : "on" + (a.ClaudeUsed == null ? "" : ", Claude has used it")); if (a.Claude != false) x.Fix = open; }
            x.Steps = new[] { Page("Open Settings", "ms-settings:" + page) };
        };
        may("Location", f.Location, "Windows works out where you are from the Wi-Fi networks around you, VPN or not, and may tell any ordinary app. Newer versions of Windows ask once for each app.", "privacy-location", "Turn Location services off, or only \"Let desktop apps access your location\".");
        may("Microphone", f.Microphone, "Ordinary apps can listen without asking; Windows only shows a small sign while one does.", "privacy-microphone", "Turn off \"Let desktop apps access your microphone\" if you do not use voice in any of them.");
        may("Camera", f.Camera, "Ordinary apps can use it without asking; mostly only its light tells you.", "privacy-webcam", "Turn off \"Let desktop apps access your camera\", or cover it, if you do not use it.");
        add(Level.Hint, "Screen, sound and keyboard", "never asked about", "Unlike on a Mac, any ordinary app can take pictures of the whole screen, record what the speakers play and see every key you press in other ordinary programs. Windows has no switch for this, so only run programs you trust.", "never asked about");
        if (f.NoUac || f.QuietUac) { var x = add(Level.Real, "Administrator rights", "given without asking", "User Account Control is off, so any program can change everything on this PC without you noticing.", "given without asking"); x.Fix = "Move the slider at least to the second step from the top."; x.Steps = new[] { Page("Open Settings", "UserAccountControlSettings.exe") }; }
        else if (f.Elevated) add(Level.Hint, "Administrator rights", "this check runs with them", "Started like this, it can read more than Claude can. Start it the ordinary way to see what Claude sees.", "running with them");
        else add(Level.Fine, "Administrator rights", f.Administrator ? "Windows asks first" : "not yours", f.Administrator ? "You are an administrator here, but a program only gets those rights if you choose Yes." : "Your account is an ordinary one, so a program needs somebody else's password for them.", f.Administrator ? "asks first" : "ordinary account");

        // ---------- language and region ----------
        g = Group.Place;
        add(Level.Hint, "Time zone", f.Zone, "Follows where your PC is, unless you set it by hand. Websites get it too.", f.Zone).Steps = new[] { Page("Open Settings", "ms-settings:dateandtime") };
        add(Level.Hint, "Region", f.Region + (f.Format == "" ? "" : "\nDates and numbers: " + f.Format), "What you chose when you set Windows up.", f.Region).Steps = new[] { Page("Open Settings", "ms-settings:regionlanguage") };
        if (f.Languages.Count > 0) tags(Level.Hint, "Languages", f.Languages, "In your order of preference. Websites get them too.", string.Join(", ", f.Languages));
        if (f.Keyboards.Count > 0) tags(Level.Hint, "Keyboards", f.Keyboards, "Which languages you type in.", string.Join(", ", f.Keyboards));

        // ---------- the PC ----------
        g = Group.Pc;
        if (f.Apps.Count > 0) tags(Level.Hint, "Apps you have", f.Apps, "The list says a lot about a person. It also names your VPN app.", Some(f.Apps.Count, "app", "apps"));
        if (f.Devices.Count > 0) tags(Level.Hint, "Devices you have used", f.Devices, "Headphones, phones, printers, cameras and speakers. Bluetooth devices often carry their owner's name.", Some(f.Devices.Count, "device", "devices"));
        bool named = (f.FullName + " " + f.UserName).Split(' ').Any(n => n.Length > 2 && f.Computer.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0); add(named ? Level.Hint : Level.Fine, "Name of the PC", f.Computer, named ? "Your own name is in it. Other devices in the same network see it too." : "Your own name is not in it.", named ? "has your name in it" : "does not have your name in it").Steps = new[] { Page("Open Settings", "ms-settings:about") };
        var numbers = new[] { f.Serial == null ? null : "Serial number  " + f.Serial, string.IsNullOrEmpty(f.Hardware) ? null : "Hardware ID  " + f.Hardware, f.WindowsId == null ? null : "Windows ID  " + f.WindowsId }.Concat(f.Disks.Select(d => "Disk  " + d)).Concat(f.Cards.Where(c => c.Own && c.Mac != "").Select(c => c.Name + "  " + c.Mac)).Where(x => x != null).ToList();
        if (numbers.Count > 0) add(Level.Hint, "Serial numbers", Lines(numbers), "Never change, so they recognise this PC, most of them also after a new installation. They do not say who or where you are. An app cannot be kept from reading them.", Some(numbers.Count, "number", "numbers") + " readable");
        if (f.Advertising != null) { var x = add(Level.Hint, "Advertising ID", f.Advertising, "A number Windows gives to apps so that they can recognise you across apps.", "on"); x.Fix = "Turn off \"Let apps show me personalized ads by using my advertising ID\"."; x.Steps = new[] { Page("Open Settings", "ms-settings:privacy-general") }; } else add(Level.Fine, "Advertising ID", "off", "Windows gives apps no number to recognise you by.", "off");
        add(Level.Fine, "Model", f.Model + (f.Screens.Count == 0 ? "" : "\n" + Lines(f.Screens)), "Parts, memory and screens. Together they help to recognise a PC, but do not say whose it is.", "readable"); add(Level.Fine, "System", f.System, "The same as on very many other PCs.", f.System.Split(new[] { ", installed" }, StringSplitOptions.None)[0]);
        if (f.Drives.Count > 0) tags(Level.Fine, "Drives", f.Drives, "Names you gave them, and those of your network.", Some(f.Drives.Count, "drive", "drives"));
        // where a part is missing, nothing may look safe
        foreach (var m in f.Missed) {
            all.RemoveAll(x => x.Level == Level.Fine && (x.Group == m || m == Group.Address && x.Group == Group.Cards)); g = m; var gap = add(Level.Hint, "Not complete: " + m.Title, "part of this could not be looked at", "It took too long or went wrong, so something may be missing here.", "part of it is missing"); gap.Missing = true; gap.Fix = "Choose Check Again.";
            all.Remove(gap); all.Insert(Math.Max(0, all.FindIndex(x => x.Group == m)), gap);
        }
        return all;
    }
    static string Plain(Card c) { return c.Wifi ? "Wi-Fi" : c.Tunnel ? "VPN" : c.Own ? "Ethernet" : "virtual card"; }      // people may give a card a name of their own

    static bool Old(string version, int a, int b, int c) { Version v; return Version.TryParse(version, out v) && v < new Version(a, b, c); }

    static void ClaudeItself(Facts f, ClaudeFacts k, bool tunnel, bool vpn, string card, Func<Level, string, string, string, string, Finding> add, Func<Level, string, List<string>, string, string, Finding> tags) {
        if (k.App) {
            if (k.Genuine) add(Level.Fine, "The Claude app", k.Version + "\nsigned by " + k.Signer, "The signature is whole and Anthropic's own, so nobody has changed the program.", "genuine, " + k.Version);
            else add(Level.Real, "The Claude app", (k.Version + "\n" + (k.Signer == null ? "not signed, or changed since" : "signed by " + k.Signer)).Trim(), "This is not as Anthropic made it. Fake Claude apps that steal passwords have been going round.", "NOT genuine").Fix = "Do not use it. Remove it, check your PC for malware, and get Claude from claude.com/download.";
            if (Old(k.Version, 1, 8089, 0)) add(Level.Real, "Old Claude app", k.Version, "This version has known security holes, one of which let any program on the PC become administrator through Claude's service.", "older than 1.8089").Fix = "Update it: open Claude, choose Help > Check for Updates in its menu, or get it again from claude.com/download.";
            if (k.Boxed) add(Level.Fine, "Sandbox", "on", "Windows limits the app, so it can read less than this shows.", "on");
            else add(Level.Hint, "Sandbox", "none", (k.Store ? "Claude comes as a package from Anthropic, but with full rights (\"runFullTrust\")." : "Claude is an ordinary program.") + " So it can read everything shown here without asking, like most Windows programs.", "none");
        }
        if (k.App && !k.Running) add(Level.Fine, "Claude's open connections", "Claude is not running", "Open Claude and choose Check Again, to see whether it uses your VPN.", "not running");
        if (k.Links.Count > 0) {
            var own = f.Cards.Where(c => c.Own).SelectMany(c => c.Addresses.Select(a => a.Text)).ToList(); var outside = k.Links.Where(l => Answers.IsOwn(l.To.Replace("::ffff:", "")) || Answers.KindOf(l.To) == Kind.Inside && f.Cards.Any(c => c.Tunnel && c.Addresses.Any(a => a.Text == l.From))).ToList();
            var past = outside.Where(l => own.Contains(l.From.Replace("::ffff:", ""))).ToList(); int inside = k.Links.Count(l => Answers.KindOf(l.To) == Kind.Itself);
            if (vpn && past.Count > 0) { var x = add(Level.Real, "Claude's open connections", Lines(past.Select(l => l.To + ", port " + l.ToPort).Distinct().Take(8)), Some(past.Count, "connection of Claude goes", "connections of Claude go") + " out over your card \"" + card + "\" and not through the VPN, so the other side sees your real address.", past.Count + " past the VPN"); x.Fix = "Set your VPN app to TUN and global mode, then quit Claude and start it again."; }
            else if (outside.Count > 0 || inside > 0) add(Level.Fine, "Claude's open connections", Some(outside.Count, "to the internet", "to the internet") + (inside > 0 ? ", " + inside + " inside this PC" : ""), !vpn ? "What Claude has open right now. No VPN is on." : outside.Count > 0 ? "All of them go through the VPN." : "Claude only talks to a program on this PC, such as your VPN app's proxy.", vpn ? "all through the VPN" : "open");
        }
        if (!string.IsNullOrEmpty(f.Opener)) add(Level.Real, "Something reads along", "\"" + f.Opener + "\" vouches for Claude's servers", "The connection to Claude is not protected by a certificate that Windows knows by itself. A virus scanner, a company or a proxy app opens it on the way, and can read your chats.", "yes").Fix = "Find the program by that name and turn off its HTTPS inspection (also called SSL scanning, HTTPS decryption or MITM). On a company's PC, ask the company.";
        else if (f.Done && f.Opener == null && f.ClaudeSees.Count > 0) add(Level.Hint, "Something reads along", "could not be found out", "Whether something opens the connection to Claude on the way could not be checked this time.", "not known").Fix = "Choose Check Again.";
        else if (f.Done && f.ClaudeSees.Count > 0) add(Level.Fine, "Something reads along", "no", "The connection to Claude's servers is protected from end to end, by a certificate that Windows knows by itself.", "no");
        if (f.Roots.Count > 0) { var x = tags(Level.Hint, "Added certificates", f.Roots, "Somebody added these to the certificates that Windows trusts. Whoever made them could open encrypted connections, also those of Claude.", Some(f.Roots.Count, "certificate", "certificates")); x.Fix = "If you do not know a name, look it up; the list is under Trusted Root Certification Authorities."; x.Steps = new[] { Page("Open Certificates", "certmgr.msc") }; }
        else add(Level.Fine, "Added certificates", "none", "Windows trusts only the certificates that Microsoft gave it, so nobody can open encrypted connections with one of their own.", "none");
        if (f.Hosts.Count > 0) tags(Level.Real, "Claude's addresses are changed here", f.Hosts, "The file \"hosts\" on this PC sends Claude's names to another server.", Some(f.Hosts.Count, "line", "lines")).Fix = "Unless you did this yourself, delete these lines: open Notepad as administrator, and in it C:\\Windows\\System32\\drivers\\etc\\hosts.";
        if (k.Elsewhere.Count > 0) tags(Level.Real, "Claude sends your work elsewhere", k.Elsewhere, "With this set, Claude does not talk to Anthropic itself but to another address. Whoever runs it can read everything you send, and use your key.", Some(k.Elsewhere.Count, "setting", "settings")).Fix = "Fine if you or your company set this up on purpose. Otherwise remove it, from settings.json in the folder .claude, from Windows' variables, or from the registry under Policies, and change your key.";
        if (k.Unsafe.Count > 0) tags(Level.Real, "Checks that are switched off", k.Unsafe, "With this set, Claude Code no longer makes sure who it is talking to.", Some(k.Unsafe.Count, "setting", "settings")).Fix = "Remove it from settings.json in the folder .claude, or from Windows' variables.";
        if (k.Code) {
            add(k.CodeGenuine ? Level.Fine : Level.Real, "Claude Code", k.CodeVersion == "" ? "installed" : k.CodeVersion, k.CodeGenuine ? "It runs commands on this PC with all your rights." : "The program is not signed by Anthropic, or was changed.", k.CodeGenuine ? "installed" : "NOT genuine").Fix = k.CodeGenuine ? null : "Do not use it. Remove it and install it again from claude.com/code.";
            if (Old(k.CodeVersion, 2, 1, 260)) { var x = add(Level.Real, "Old Claude Code", k.CodeVersion, "This version has known security holes, through which a project you open could do more than you allow.", "older than 2.1.260"); x.Fix = "Update it in a terminal."; x.Steps = new[] { Command("Copy Command", "claude update") }; }
            bool all = k.Mode == "bypassPermissions";
            if (all || k.SkipsWarning) add(all ? Level.Real : Level.Hint, "Questions before it acts", all ? "never asks" : "you accepted that it may work without asking", all ? "Claude Code starts in the mode that runs every command without asking you. One bad instruction in a file or on a website is then enough." : "You once confirmed the mode that never asks. It is not the usual mode, but starts without a warning.", all ? "never" : "warning skipped").Fix = "Set \"defaultMode\" to \"default\" in settings.json in the folder .claude" + (all ? "." : ", or delete \"skipDangerousModePermissionPrompt\" there.");
            else add(Level.Fine, "Questions before it acts", k.Mode == null ? "the usual" : "mode \"" + k.Mode + "\"", k.Mode == null || k.Mode == "auto" ? "A second model checks each step, stops what looks risky and asks you. Older versions ask you every time." : k.Mode == "acceptEdits" ? "It changes files without asking, but asks before it runs other commands." : "It asks before it runs commands or changes files, or does not do it at all.", k.Mode ?? "the usual");
            if (k.Free.Count > 0) tags(Level.Hint, "Allowed without asking", k.Free, "These rules let Claude Code do a whole kind of thing without asking you.", string.Join(", ", k.Free)).Fix = "Make them narrower in settings.json, such as \"Bash(npm test)\" instead of \"Bash\".";
            if (k.Trusted.Count > 0) tags(Level.Hint, "Whole folders you trust", k.Trusted, "Claude Code treats everything in there as yours. A project you download to it may then start its own commands without a question.", Some(k.Trusted.Count, "folder", "folders")).Fix = "Start Claude Code in the folder of a project, not in your user folder or on a whole drive.";
            if (k.Hooks.Count > 0) tags(Level.Hint, "Commands that run by themselves", k.Hooks, "Hooks in your settings, run by Claude Code whenever something happens. Fine if you know them.", Some(k.Hooks.Count, "hook", "hooks"));
            if (k.ProjectTools) add(Level.Hint, "Tools from projects", "started without asking", "A project you open may bring its own tools, and these start without a question.", "without asking").Fix = "Delete \"enableAllProjectMcpServers\" from settings.json in the folder .claude.";
            if (k.Chats > 0) add(Level.Hint, "Your chats with Claude Code", Some(k.Chats, "file", "files") + (k.OldestChat == null ? "" : ", since " + k.OldestChat.Value.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)), "Everything you and Claude Code wrote, with the files it read, is on this PC as plain text for " + k.KeepDays + " days. Any program you run can read it.", Some(k.Chats, "file", "files")).Fix = "Set \"cleanupPeriodDays\" to a smaller number in settings.json in the folder .claude.";
        }
        if (k.Powers.Count > 0) tags(Level.Hint, "What you allowed the Claude app", k.Powers, "Switches in Claude's settings that let it do more by itself. Fine if you want that.", Some(k.Powers.Count, "switch", "switches")).Fix = "Turn off what you do not use, in the settings of the Claude app.";
        if (k.ToolsWithKeys.Count > 0) tags(Level.Hint, "Tools with a key in the open", k.ToolsWithKeys, "The settings of these tools (MCP servers) have a password or key in them as plain text. Any program you run can read it.", Some(k.ToolsWithKeys.Count, "tool", "tools"));
        if (k.Tools.Count > 0) tags(Level.Hint, "Claude's tools and extensions", k.Tools, "Programs that Claude starts, with all your rights. Each one can read what is shown here. Keep only those you know and use.", Some(k.Tools.Count, "tool", "tools"));
        if (k.Browsers.Count > 0) tags(Level.Fine, "Door to your browser", k.Browsers, "Lets the extension Claude in Chrome talk to the Claude app. Nothing happens without that extension in the browser.", string.Join(", ", k.Browsers));
        if (k.Services.Count > 0) tags(Level.Hint, "Always running", k.Services, "Claude's own Windows service, for its workspace (Cowork). It runs with more rights than you have, also while the app is closed.", Some(k.Services.Count, "service", "services"));
        if (k.Autostart.Count > 0) { var x = tags(Level.Fine, "Starts with Windows", k.Autostart, "Claude starts when you sign in.", "yes"); x.Steps = new[] { Page("Open Startup Apps", "ms-settings:startupapps") }; }
        if (k.Policies.Count > 0) tags(Level.Hint, "Set by somebody else", k.Policies, "Rules for Claude in Windows' policies or in a managed settings file. Usual on a company's PC. On your own PC, something put them there.", Some(k.Policies.Count, "rule", "rules"));
    }
}
