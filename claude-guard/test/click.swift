// Clicks at a place on the screen, given as parts of its width and height: click 0.5 0.7
import CoreGraphics
import Foundation
let screen = CGDisplayBounds(CGMainDisplayID()), place = CGPoint(x: screen.width * Double(CommandLine.arguments[1])!, y: screen.height * Double(CommandLine.arguments[2])!)
for kind in [CGEventType.mouseMoved, .leftMouseDown, .leftMouseUp] { CGEvent(mouseEventSource: nil, mouseType: kind, mouseCursorPosition: place, mouseButton: .left)?.post(tap: .cghidEventTap); usleep(120_000) }
