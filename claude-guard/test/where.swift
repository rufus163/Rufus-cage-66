// What macOS tells a program about time zone, region and language, one per line
import AppKit
func global(_ k: String, _ u: CFString) -> String { CFPreferencesCopyValue(k as CFString, kCFPreferencesAnyApplication, u, kCFPreferencesAnyHost).map { "\($0)".replacingOccurrences(of: "\n", with: "").replacingOccurrences(of: "  ", with: "") } ?? "-" }
func link(_ p: String) -> String { var r = [CChar](repeating: 0, count: 1024); return readlink(p, &r, 1023) > 0 ? String(cString: r) : "refused (\(errno))" }
var t = time(nil), l = tm(); localtime_r(&t, &l)
print("zone: \(TimeZone.current.identifier) \(NSTimeZone.system.identifier) \(CFTimeZoneGetName(CFTimeZoneCopySystem())!) \(String(cString: l.tm_zone)) \(l.tm_gmtoff / 3600)")
print("region: \(Locale.current.identifier) \(Locale.autoupdatingCurrent.identifier) \(CFLocaleGetIdentifier(CFLocaleCopyCurrent())!.rawValue)")
print("languages: \(Locale.preferredLanguages.joined(separator: " "))")
print("default: \(UserDefaults.standard.string(forKey: "AppleLocale") ?? "-") \(UserDefaults.standard.stringArray(forKey: "AppleLanguages") ?? [])")
print("set: \(global("AppleLocale", kCFPreferencesCurrentUser)) \(global("AppleLanguages", kCFPreferencesCurrentUser))")
print("city: \(global("com.apple.TimeZonePref.Last_Selected_City", kCFPreferencesAnyUser)) \(global("com.apple.preferences.timezone.selected_city", kCFPreferencesAnyUser))")
print("link: \(link("/etc/localtime"))"); for p in [NSHomeDirectory() + "/Library/Preferences/.GlobalPreferences.plist", "/Library/Preferences/.GlobalPreferences.plist", "/var/log/install.log"] { print("file: \(p) \(FileManager.default.contents(atPath: p) != nil ? "READ" : "no")") }
let app = NSApplication.shared; app.setActivationPolicy(.prohibited); print("dark: \(app.effectiveAppearance.name.rawValue) \(UserDefaults.standard.string(forKey: "AppleInterfaceStyle") ?? "-")")
