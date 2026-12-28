// Whether anything may pass to your VPN app right now. It asks again and again which address Claude's servers see, and shuts at once when
// your VPN does not answer, when that address is your real one, or when you have not said that it is your VPN's.
using System;
using System.Collections.Generic;
using System.Linq;

enum Why { Open, NotLooked, NoVpn, Real, New }
class Gate {
    readonly Func<string, Seen> see; readonly Func<string, bool> real, confirmed; readonly Func<long> now; readonly object one = new object(); long last = long.MinValue / 2; int turn;
    public Why State = Why.NotLooked; public string Address = ""; public Seen Last; public readonly List<Seen> New = new List<Seen>(); public event Action<Why> Changed = delegate { };
    public const int Fresh = 4000; static readonly string[] First = { "claude.ai", "api.anthropic.com" }, Rest = { "claude.com", "checkip.amazonaws.com", "myip.ipip.net" };
    /// `see`: which address a website sees through your VPN, or null. `real`: whether an address is your own. `confirmed`: whether you said it is your VPN's
    public Gate(Func<string, Seen> see, Func<string, bool> real, Func<string, bool> confirmed, Func<long> now) { this.see = see; this.real = real; this.confirmed = confirmed; this.now = now; }
    /// Null, or why nothing may pass. Never goes by an answer that is older than a few seconds
    public string Open() { if (now() - last > Fresh) Look(); return Text(State); }
    public static string Text(Why w) { return w == Why.Open ? null : w == Why.NoVpn ? "your VPN does not answer, so there is no internet for Claude" : w == Why.Real ? "your VPN app would let Claude out with your real address" : w == Why.New ? "your VPN has an address that you have not confirmed" : "your VPN has not been looked at yet"; }
    /// Looks now. Several at once wait for the same answer
    public Why Look(bool all = false) {
        long asked = now(); Why was; lock (one) {
            if (!all && last > asked) return State; var seen = new List<Seen>(); foreach (string s in First) { var x = see(s); if (x != null) seen.Add(x); if (x != null && !all) break; }
            // the others in turn: some VPN apps send some websites around the VPN
            turn++; if (seen.Count > 0) foreach (string s in all ? Rest : turn % 3 == 0 ? new[] { Rest[turn / 3 % Rest.Length] } : new string[0]) { var x = see(s); if (x != null) seen.Add(x); }
            was = State; State = Judge(seen); last = now();
        }
        if (State != was) Changed(State); return State;      // not while others wait
    }
    Why Judge(List<Seen> seen) {
        New.Clear(); if (seen.Count == 0) { Last = null; return Why.NoVpn; } Last = seen[0]; Address = seen[0].Address; if (seen.Any(s => real(s.Address))) return Why.Real;
        foreach (var s in seen.Where(s => !confirmed(s.Address))) if (!New.Any(x => Same(x.Address, s.Address))) New.Add(s); return New.Count > 0 ? Why.New : Why.Open;
    }
    /// A VPN gives out many IPv6 addresses with the same first half
    public static bool Same(string a, string b) { return a == b || Answers.IsSix(a) && Answers.SameHome(a, b); }
    /// Something changed in the network, or in what you confirmed: the last answer no longer counts
    public void Doubt() { last = long.MinValue / 2; }
}
