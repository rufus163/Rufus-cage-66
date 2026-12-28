// Clicks or presses a key, for tests. click 0.5 0.7: a place on the screen, as parts of its width and height. click in APP -80 -30:
// a place in APP's window, from its right and lower edge. click key 36: Return. click scroll APP -40: the wheel, over the middle of
// APP's window, 40 lines down
import CoreGraphics
import Foundation
let a = CommandLine.arguments
if a[1] == "key" { for down in [true, false] { CGEvent(keyboardEventSource: nil, virtualKey: CGKeyCode(a[2])!, keyDown: down)?.post(tap: .cghidEventTap); usleep(80_000) }; exit(0) }
var place = CGPoint.zero
if a[1] == "in" || a[1] == "scroll" {
    let all = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
    guard let w = all.first(where: { $0[kCGWindowOwnerName as String] as? String == a[2] && $0[kCGWindowLayer as String] as? Int == 0 }), let b = CGRect(dictionaryRepresentation: w[kCGWindowBounds as String] as! CFDictionary) else { print("no window of \(a[2])"); exit(1) }
    if a[1] == "scroll" {
        CGEvent(mouseEventSource: nil, mouseType: .mouseMoved, mouseCursorPosition: CGPoint(x: b.midX, y: b.midY), mouseButton: .left)?.post(tap: .cghidEventTap); usleep(200_000)
        for _ in 0..<8 { CGEvent(scrollWheelEvent2Source: nil, units: .line, wheelCount: 1, wheel1: Int32(a[3])! / 8, wheel2: 0, wheel3: 0)?.post(tap: .cghidEventTap); usleep(60_000) }; exit(0)
    }
    place = CGPoint(x: b.maxX + Double(a[3])!, y: b.maxY + Double(a[4])!); print("window \(b), click at \(place)")
} else { let screen = CGDisplayBounds(CGMainDisplayID()); place = CGPoint(x: screen.width * Double(a[1])!, y: screen.height * Double(a[2])!) }
for kind in [CGEventType.mouseMoved, .leftMouseDown, .leftMouseUp] { CGEvent(mouseEventSource: nil, mouseType: kind, mouseCursorPosition: place, mouseButton: .left)?.post(tap: .cghidEventTap); usleep(120_000) }
