// Whether anything may pass to your VPN app right now. It asks websites which address they see, and shuts at once when your VPN does not
// answer, when that address is your real one, or when you have not said that it is your VPN's.
// It does not rely on looking in time: every new connection has to wait for an answer that was asked for after it was begun (Sure). One
// that has passed cannot change its address any more, so there is no moment between two looks in which something could slip out.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

enum Why { Open, NotLooked, NoVpn, Real, New }
class Gate {
    /// Big ones that everybody uses, asked first and in turn. Only when they see a VPN's address that you confirmed are Claude's own servers asked, so that
    /// not even a question of Claude Guard itself shows them your real one. Between two questions the VPN can be lost, so the way to Claude's servers is begun
    /// first and stays silent until a big one, asked after that, has seen your VPN (Still). The others from time to time: some VPN apps send some websites around the VPN, most often those in China
    public static readonly string[] Big = { "www.cloudflare.com", "checkip.amazonaws.com", "api.ipify.org" }, Claude = { "claude.ai", "api.anthropic.com" }, Rest = { "myip.ipip.net", "ipinfo.io", "api.bilibili.com", "claude.com" };
    static bool Theirs(string site) { return Claude.Contains(site) || site == "claude.com"; }
    /// What a look came to. Never changed, so that nobody sees half of one
    class Result { public Why Why = Why.NotLooked; public long Begun = long.MinValue, Ended = long.MinValue; public int Doubts = -1; public string Who; public List<Seen> Said = new List<Seen>(), New = new List<Seen>(); public Seen Last; }

    readonly Func<string, Func<bool>, Seen> see; readonly Func<string, bool> real, confirmed; readonly Func<long> now; readonly Func<string> behind; readonly object one = new object(); volatile Result last = new Result(); int doubts, turn, rest, spin; public event Action<Why> Changed = delegate { };
    public const int Fresh = 4000;
    public Why State { get { return last.Why; } } public Seen Last { get { return last.Last; } } public List<Seen> New { get { return last.New; } } public List<Seen> Said { get { return last.Said; } }
    /// How long ago the last look began
    public long Age { get { long b = last.Begun; return b == long.MinValue ? long.MaxValue : now() - b; } }
    /// `see`: which address a website sees through your VPN, or null. With a question as well, that is asked once the way to the website stands, and after a no nothing is said to it. `real`: whether an address is your own. `confirmed`: whether you said it is your VPN's.
    /// `behind`: which program is at your VPN app's port right now, or null
    public Gate(Func<string, Func<bool>, Seen> see, Func<string, bool> real, Func<string, bool> confirmed, Func<long> now, Func<string> behind = null) { this.see = see; this.real = real; this.confirmed = confirmed; this.now = now; this.behind = behind ?? (() => "it"); }

    /// Null, or why nothing may pass. Never lets anything pass by an answer that is older than a few seconds, counted from the question
    public string Open() { var l = last; return Text(Counts(l) && now() - (l.Why == Why.Open ? l.Begun : l.Ended) <= Fresh ? l.Why : Look()); }
    /// The same, by a question that is asked only now. For a connection that was just begun: whatever way your VPN app chose for it, the answer is newer
    public string Sure() { return Text(Look(false, true)); }
    /// Whether the last look still says something: nothing changed in the network since, and the same program is at the port
    public bool Counts() { return Counts(last); }
    bool Counts(Result l) { return l.Doubts == Volatile.Read(ref doubts) && l.Who != null && l.Who == Behind(); }
    string Behind() { try { return behind(); } catch (Exception) { return null; } }
    public static string Text(Why w) { return w == Why.Open ? null : w == Why.NoVpn ? "your VPN does not answer, so there is no internet for Claude" : w == Why.Real ? "your VPN app would let Claude out with your real address" : w == Why.New ? "your VPN has an address that you have not confirmed" : "your VPN has not been looked at yet"; }

    /// Looks now. Several at once wait for the same answer, if it was asked for after they came. (A "no" is taken from an earlier question as well.) `all`: every website, whatever was known. `begun`: a connection was just begun and waits for this
    public Why Look(bool all = false, bool begun = false) {
        long came = now(); Why was, w; lock (one) {
            var l = last; if (!all && (l.Why == Why.Open ? l.Begun : l.Ended) > came && Counts(l)) return l.Why; was = l.Why; Result r = null;
            // something changed meanwhile: what was heard before that does not count
            for (int i = 0; i < 4; i++) { int d = Volatile.Read(ref doubts); string who = Behind(); r = Ask(who, d, all || !Counts(l), begun); if (d == Volatile.Read(ref doubts) && who == Behind()) break; r = new Result { Why = Why.NoVpn }; }
            r.Ended = now(); last = r; w = r.Why;
        }
        if (w != was) Changed(w); return w;      // not while others wait
    }
    /// One look. `anew`: nothing that was heard before counts, and every website is asked
    Result Ask(string who, int d, bool anew, bool begun) {
        var r = new Result { Begun = now(), Doubts = d, Who = who, Why = Why.NoVpn }; if (who == null) return r; int n = turn++; var known = new Dictionary<string, Seen>();
        if (anew) {
            Hear(known, Big.Concat(Rest.Where(s => !Theirs(s)))); if (!known.Keys.Any(Big.Contains)) return r;
            if (known.Values.All(Good)) { Hear(known, Claude.Concat(Rest.Where(Theirs))); if (known.Values.All(Good) && !known.Keys.Any(Claude.Contains)) return r; } return Judge(r, known);
        }
        foreach (var s in last.Said) known[s.Site] = s; var big = Enumerable.Range(0, Big.Length).Select(i => Big[(n + i) % Big.Length]).ToList(); var bad = known.Values.Where(s => !Good(s)).ToList();
        // those that saw something else than the big ones did, or around the VPN. They are asked each time until they see something good. Should one no longer answer, what it saw still counts
        var odd = bad.Where(s => !Big.Contains(s.Site) && !bad.Any(x => Big.Contains(x.Site) && Same(x.Address, s.Address))).ToList(); r.Said = odd;
        // where nobody waits, a big one is asked before the way to Claude's servers is even begun. For a connection that waits, the one in between has to do: such a connection has begun its own way already
        if (!(begun && last.Why == Why.Open) && !Hear(known, big.Take(1)) && !Hear(known, big.Skip(1))) return r; Hear(known, bad.Where(s => Big.Contains(s.Site) && known[s.Site] == s).Select(s => s.Site)); if (!known.Values.Where(s => Big.Contains(s.Site)).All(Good)) return Judge(r, known);
        foreach (var s in bad.Where(s => !Big.Contains(s.Site) && !odd.Contains(s))) known.Remove(s.Site); foreach (bool theirs in new[] { false, true }) { Hear(known, odd.Select(s => s.Site).Where(s => Theirs(s) == theirs)); if (!known.Values.Where(s => theirs || !Theirs(s.Site)).All(Good)) return Judge(r, known); }
        // after anything was wrong, it only opens again once every website was asked
        if (last.Why != Why.Open) return Ask(who, d, true, begun);
        for (int i = 0; i < Claude.Length; i++) { var silent = new Silent(); if (Hear(known, new[] { Claude[(n + i) % Claude.Length] }, silent) || !known.Values.All(Good)) return Judge(r, known); if (silent.Yes) return r; } return r;
    }
    class Silent { public volatile bool Yes; }
    /// Whether it is still your VPN, asked of the big ones right now. What they see is known from then on
    bool Still(Dictionary<string, Seen> known, Silent silent) {
        int n = Interlocked.Increment(ref spin) & 0xFFFF; var big = Enumerable.Range(0, Big.Length).Select(i => Big[(n + i) % Big.Length]).ToList(); var got = new Dictionary<string, Seen>(); if (!Hear(got, big.Take(1)) && !Hear(got, big.Skip(1))) { if (silent != null) silent.Yes = true; return false; }
        lock (known) foreach (var s in got) known[s.Key] = s.Value; return got.Values.All(Good);
    }
    bool Good(Seen s) { return !real(s.Address) && confirmed(s.Address); }
    /// Asks these at the same time. Whether one of them answered
    bool Hear(Dictionary<string, Seen> known, IEnumerable<string> sites, Silent silent = null) {
        var all = sites.ToList(); if (all.Count == 0) return false; var got = all.Count == 1 ? new[] { Try(all[0], known, silent) } : Task.WhenAll(all.Select(s => Task.Factory.StartNew(() => Try(s, known, silent), TaskCreationOptions.LongRunning))).Result;
        bool any = false; for (int i = 0; i < all.Count; i++) if (got[i] != null) { known[all[i]] = got[i]; any = true; } return any;
    }
    Seen Try(string site, Dictionary<string, Seen> known, Silent silent) { try { return see(site, Theirs(site) ? () => Still(known, silent) : (Func<bool>)null); } catch (Exception) { return null; } }
    Result Judge(Result r, Dictionary<string, Seen> known) {
        r.Said = known.Values.ToList(); r.Last = r.Said.OrderBy(s => Claude.Contains(s.Site) ? 0 : s.Country != "" ? 1 : 2).FirstOrDefault(); r.New = new List<Seen>(); if (r.Said.Any(s => real(s.Address))) { r.Why = Why.Real; return r; }
        foreach (var s in r.Said.Where(s => !confirmed(s.Address))) if (!r.New.Any(x => Same(x.Address, s.Address))) r.New.Add(s); r.Why = r.New.Count > 0 ? Why.New : Why.Open; return r;
    }
    /// Asks one of the others, in turn, without making anybody wait. Right after a look: one of them is Claude's
    public void Also() {
        var l = last; if (l.Why != Why.Open || !Counts(l)) return; var x = new Dictionary<string, Seen>(); Hear(x, new[] { Rest[(Interlocked.Increment(ref rest) & 0xFFFF) % Rest.Length] }); if (x.Count == 0) return; bool bad;
        lock (one) { var o = last; if (!Counts(o) || o.Doubts != l.Doubts || o.Who != l.Who || o.Why != Why.Open) return; var known = o.Said.ToDictionary(s => s.Site); foreach (var s in x) known[s.Key] = s.Value; last = Judge(new Result { Begun = o.Begun, Ended = o.Ended, Doubts = o.Doubts, Who = o.Who }, known); bad = last.Why != Why.Open; }
        if (bad) Changed(State);
    }
    /// A VPN gives out many IPv6 addresses with the same first half
    public static bool Same(string a, string b) { return a == b || Answers.IsSix(a) && Answers.SameHome(a, b); }
    /// Something changed in the network, or in what you confirmed: no answer to an earlier question counts any more, not even one that is still on its way
    public void Doubt() { Interlocked.Increment(ref doubts); }
}
