// Asks macOS for one permission, as Claude does the first time, and writes down what comes of it: Asks --what=microphone --out=FILE
import AVFoundation
import Cocoa
import Contacts
import EventKit
import Speech
import UserNotifications

func word(_ n: String) -> String { CommandLine.arguments.first { $0.hasPrefix("--\(n)=") }.map { String($0.dropFirst(n.count + 3)) } ?? "" }
let what = word("what"), file = word("out"), began = Date()
func say(_ s: String) { let l = String(format: "%.1f s: ", Date().timeIntervalSince(began)) + s + "\n"; if let h = FileHandle(forWritingAtPath: file) { h.seekToEndOfFile(); h.write(Data(l.utf8)); try? h.close() } else { try? l.write(toFile: file, atomically: true, encoding: .utf8) } }
func media(_ m: AVMediaType) { say("before: \(AVCaptureDevice.authorizationStatus(for: m).rawValue)"); AVCaptureDevice.requestAccess(for: m) { say("answer: \($0), now \(AVCaptureDevice.authorizationStatus(for: m).rawValue)") } }
let app = NSApplication.shared; app.setActivationPolicy(.regular)
DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) {
    app.activate(ignoringOtherApps: true); say("asks")
    switch what {
    case "microphone": media(.audio)
    case "camera": media(.video)
    case "speech": say("before: \(SFSpeechRecognizer.authorizationStatus().rawValue)"); SFSpeechRecognizer.requestAuthorization { say("answer: \($0.rawValue)") }
    case "notifications": UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound]) { say("answer: \($0) \($1.map { "\($0)" } ?? "")") }
    case "contacts": CNContactStore().requestAccess(for: .contacts) { say("answer: \($0) \($1.map { "\($0.localizedDescription)" } ?? "")") }
    case "calendar": if #available(macOS 14, *) { EKEventStore().requestFullAccessToEvents { say("answer: \($0) \($1.map { "\($0.localizedDescription)" } ?? "")") } }
    case "screen": say("before: \(CGPreflightScreenCaptureAccess())"); say("answer: \(CGRequestScreenCaptureAccess())")
    case "documents": DispatchQueue.global().async { do { say("answer: \(try FileManager.default.contentsOfDirectory(atPath: NSHomeDirectory() + "/Documents").count) files") } catch { say("answer: \(error.localizedDescription)") } }
    case "finder": DispatchQueue.global().async { var e: NSDictionary?; let r = NSAppleScript(source: "tell application \"Finder\" to count windows")?.executeAndReturnError(&e); say("answer: \(r?.stringValue ?? "") \(e?[NSAppleScript.errorMessage] ?? "")") }
    default: say("what?")
    }
}
app.run()
