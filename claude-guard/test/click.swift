// Clicks or presses a key, for tests. click 0.5 0.7: a place on the screen, as parts of its width and height. click in APP -80 -30:
// a place in APP's window, from its right and lower edge. click key 36: Return
import CoreGraphics
import Foundation
let a = CommandLine.arguments
if a[1] == "key" { for down in [true, false] { CGEvent(keyboardEventSource: nil, virtualKey: CGKeyCode(a[2])!, keyDown: down)?.post(tap: .cghidEventTap); usleep(80_000) }; exit(0) }
var place = CGPoint.zero
if a[1] == "in" {
    let all = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
    guard let w = all.first(where: { $0[kCGWindowOwnerName as String] as? String == a[2] && $0[kCGWindowLayer as String] as? Int == 0 }), let b = CGRect(dictionaryRepresentation: w[kCGWindowBounds as String] as! CFDictionary) else { print("no window of \(a[2])"); exit(1) }
    place = CGPoint(x: b.maxX + Double(a[3])!, y: b.maxY + Double(a[4])!); print("window \(b), click at \(place)")
} else { let screen = CGDisplayBounds(CGMainDisplayID()); place = CGPoint(x: screen.width * Double(a[1])!, y: screen.height * Double(a[2])!) }
for kind in [CGEventType.mouseMoved, .leftMouseDown, .leftMouseUp] { CGEvent(mouseEventSource: nil, mouseType: kind, mouseCursorPosition: place, mouseButton: .left)?.post(tap: .cghidEventTap); usleep(120_000) }
