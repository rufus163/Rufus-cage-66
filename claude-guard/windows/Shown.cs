// What Claude is shown as its place: the time zone of Los Angeles and the region United States, each with a switch. Region and languages are kept by Windows for each
// account, so those of Claude's account are written here and yours stay as they are. The time zone is one for the whole PC, and that one is never changed either:
// programs that look at the variable TZ get it from there, which the Claude app and Claude Code do.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

static class Shown {
    public const string Zone = "America/Los_Angeles", Place = "US"; const int Nation = 244;

    /// The same language in the United States: en-SG is en-US, zh-Hans-SG is zh-Hans-US. One without a region stays as it is
    public static string Tag(string tag) {
        var m = Regex.Match(tag ?? "", @"^([A-Za-z]{2,3})(?:-([A-Za-z]{4}))?-([A-Za-z]{2}|\d{3})(?=$|[-_])"); if (!m.Success) return tag;
        string language = m.Groups[1].Value.ToLowerInvariant(), script = m.Groups[2].Value, from = m.Groups[3].Value.ToUpperInvariant();
        // Chinese is written in two ways, and without a word about it the region says which. That must not change with the region
        if (script == "" && language == "zh") script = from == "TW" || from == "HK" || from == "MO" ? "Hant" : "Hans"; return language + (script == "" ? "" : "-" + script) + "-" + Place;
    }
    public static List<string> Tags(IEnumerable<string> all) { return all.Select(Tag).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); }
    /// The same for variables such as LANG=en_SG.UTF-8
    public static string Variable(string s) { return Regex.Replace(s ?? "", @"^([a-z]{2,3})_([A-Z]{2})(?=$|[.@])", "$1_" + Place); }
    public static bool Speaks(string variable) { return Regex.IsMatch(variable, "^(LANG|LANGUAGE|LC_[A-Z]+)$", RegexOptions.IgnoreCase); }

    /// The Claude app takes its first language from the one that Windows itself speaks, and that one cannot always be had with another region. So it is told, if it has to be
    public static string Speak(string userSid) { string[] own; using (var k = Registry.Users.OpenSubKey(userSid + @"\Control Panel\Desktop")) own = k == null ? null : k.GetValue("PreferredUILanguages") as string[]; string was = own != null && own.Length > 0 ? own[0] : CultureInfo.InstalledUICulture.Name, now = Tag(was); return now == was ? "" : " --lang=" + now; }

    // how dates, numbers and money are written, as Windows itself writes them down for a region
    static readonly Dictionary<string, int> Forms = new Dictionary<string, int> { { "s1159", 0x28 }, { "s2359", 0x29 }, { "sCurrency", 0x14 }, { "sDate", 0x1D }, { "sDecimal", 0xE }, { "sGrouping", 0x10 }, { "sLanguage", 3 }, { "sList", 0xC }, { "sLongDate", 0x20 }, { "sMonDecimalSep", 0x16 }, { "sMonGrouping", 0x18 }, { "sMonThousandSep", 0x17 }, { "sNativeDigits", 0x13 }, { "sNegativeSign", 0x51 }, { "sPositiveSign", 0x50 }, { "sShortDate", 0x1F }, { "sThousand", 0xF }, { "sTime", 0x1E }, { "sTimeFormat", 0x1003 }, { "sShortTime", 0x79 }, { "sYearMonth", 0x1006 },
        { "iCalendarType", 0x1009 }, { "iCountry", 5 }, { "iCurrDigits", 0x19 }, { "iCurrency", 0x1B }, { "iDate", 0x21 }, { "iDigits", 0x11 }, { "NumShape", 0x1014 }, { "iFirstDayOfWeek", 0x100C }, { "iFirstWeekOfYear", 0x100D }, { "iLZero", 0x12 }, { "iMeasure", 0xD }, { "iNegCurr", 0x1C }, { "iNegNumber", 0x1010 }, { "iPaperSize", 0x100A }, { "iTime", 0x23 }, { "iTimePrefix", 0x1005 }, { "iTLZero", 0x25 } };
    static string Form(string tag, int what) { var b = new StringBuilder(200); return GetLocaleInfoEx(tag, what | unchecked((int)0x80000000), b, 200) > 0 ? b.ToString() : null; }

    /// Writes the region of the account `sid` anew, after yours was copied into it (see Taste)
    public static void Region(string sid) {
        var other = new Dictionary<int, int>(); int next = 0x2000;      // the numbers that Windows has for a language in a region. Those that it has none for get one of four that are free
        Func<string, int> number = tag => { int n = LocaleNameToLCID(tag, 0) & 0xffff; if (n != 0 && n != 0x1000 && n != 0xC00) return n; n = next; next += 0x400; return n; };
        using (var i = Registry.Users.CreateSubKey(sid + @"\Control Panel\International")) {
            string was = i.GetValue("LocaleName") as string ?? "en-US", now = Tag(was); if (!now.EndsWith("-" + Place)) now = "en-" + Place;
            foreach (var f in Forms) { string s = Form(now, f.Value); if (s != null) i.SetValue(f.Key, s); } i.SetValue("LocaleName", now); i.SetValue("Locale", LocaleNameToLCID(now, 0).ToString("x8")); i.DeleteValue("sCountry", false);
            using (var g = i.CreateSubKey("Geo")) { g.SetValue("Nation", "" + Nation); g.SetValue("Name", Place); }
            using (var u = i.CreateSubKey("User Profile")) {
                var tags = u.GetValue("Languages") as string[] ?? new string[0]; if (tags.Length > 0) u.SetValue("Languages", Tags(tags).ToArray(), RegistryValueKind.MultiString);
                foreach (string t in u.GetSubKeyNames()) {
                    string to = Tag(t); if (to == t) continue; int n = number(to);
                    using (var a = u.OpenSubKey(t)) using (var b = u.CreateSubKey(to)) foreach (string v in a.GetValueNames()) {
                        var m = Regex.Match(v, "^([0-9A-Fa-f]{4}):(.+)$"); if (v == "CachedLanguageName" || v == "TransientLangId") continue; if (!m.Success) { b.SetValue(v, a.GetValue(v), a.GetValueKind(v)); continue; }
                        // before the colon the language, after it the keyboard: that stays, or you could not type as you are used to
                        int from = Convert.ToInt32(m.Groups[1].Value, 16); other[from] = n; if (n >= 0x2000 && n < 0x3000) b.SetValue("TransientLangId", n); b.SetValue(n.ToString("X4") + ":" + m.Groups[2].Value, a.GetValue(v), a.GetValueKind(v)); }
                    u.DeleteSubKeyTree(t, false);
                }
            }
            i.DeleteSubKeyTree("User Profile System Backup", false);
        }
        using (var d = Registry.Users.CreateSubKey(sid + @"\Control Panel\Desktop")) foreach (string v in new[] { "PreferredUILanguages", "PreferredUILanguagesPending" }) { var tags = d.GetValue(v) as string[]; if (tags != null) d.SetValue(v, Tags(tags).ToArray(), RegistryValueKind.MultiString); }
        Keyboards(sid, other, number);
    }
    /// Keyboards are kept under the number of the language in its region. The keys themselves stay
    static void Keyboards(string sid, Dictionary<int, int> other, Func<string, int> number) {
        Func<int, int> to = n => { int x; if (other.TryGetValue(n, out x)) return x; string tag; try { tag = new CultureInfo(n).Name; } catch (ArgumentException) { return n; } string t = Tag(tag); return other[n] = t == tag ? n : number(t); };
        using (var k = Registry.Users.OpenSubKey(sid + @"\Keyboard Layout", true)) if (k != null) using (var p = k.CreateSubKey("Preload")) using (var s = k.CreateSubKey("Substitutes")) {
            foreach (string v in p.GetValueNames()) {
                string was = p.GetValue(v) as string; uint all; if (was == null || !uint.TryParse(was, NumberStyles.HexNumber, null, out all)) continue; int from = (int)(all & 0xffff), n = to(from); if (n == from) continue;
                string now = (all & 0xffff0000 | (uint)n).ToString("x8"); s.SetValue(now, s.GetValue(was) as string ?? was); s.DeleteValue(was, false); p.SetValue(v, now); } }
        using (var c = Registry.Users.OpenSubKey(sid + @"\Software\Microsoft\CTF", true)) if (c != null) Numbers(c, to);
    }
    static readonly Regex Number = new Regex("^(0x)?0000([0-9A-Fa-f]{4})$");
    static void Numbers(RegistryKey k, Func<int, int> to) {
        Func<string, string> now = s => { var m = Number.Match(s ?? ""); if (!m.Success) return s; int from = Convert.ToInt32(m.Groups[2].Value, 16), n = from == 0 ? 0 : to(from); return n == from ? s : m.Groups[1].Value + n.ToString("x8"); };
        foreach (string v in k.GetValueNames()) { var s = k.GetValue(v) as string; if (s != null && now(s) != s) k.SetValue(v, now(s)); }
        foreach (string n in k.GetSubKeyNames()) { using (var a = k.OpenSubKey(n, true)) { if (a == null) continue; Numbers(a, to); if (now(n) != n) using (var b = k.CreateSubKey(now(n))) Taste.All(a, b); } if (now(n) != n) k.DeleteSubKeyTree(n, false); }
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetLocaleInfoEx(string name, int what, StringBuilder s, int n);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int LocaleNameToLCID(string name, int flags);
}
