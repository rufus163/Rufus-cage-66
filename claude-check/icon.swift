// Draws the app's icon: a shield with a tick. swift icon.swift FOLDER.iconset
import AppKit
let to = CommandLine.arguments[1]; try! FileManager.default.createDirectory(atPath: to, withIntermediateDirectories: true)
func draw(_ px: Int) -> Data {
    let image = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: px, pixelsHigh: px, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    NSGraphicsContext.saveGraphicsState(); NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: image)
    let t = NSAffineTransform(); t.scale(by: CGFloat(px) / 1024); t.concat()      // drawn at 1024, with the margin that macOS icons have
    let plate = NSBezierPath(roundedRect: NSRect(x: 100, y: 100, width: 824, height: 824), xRadius: 185, yRadius: 185)
    NSGradient(starting: NSColor(srgbRed: 0.16, green: 0.62, blue: 0.62, alpha: 1), ending: NSColor(srgbRed: 0.07, green: 0.27, blue: 0.47, alpha: 1))!.draw(in: plate, angle: -90)
    let s = NSBezierPath(); s.move(to: NSPoint(x: 512, y: 790)); s.curve(to: NSPoint(x: 732, y: 710), controlPoint1: NSPoint(x: 580, y: 745), controlPoint2: NSPoint(x: 655, y: 715))
    s.line(to: NSPoint(x: 732, y: 520)); s.curve(to: NSPoint(x: 512, y: 235), controlPoint1: NSPoint(x: 732, y: 390), controlPoint2: NSPoint(x: 640, y: 290))
    s.curve(to: NSPoint(x: 292, y: 520), controlPoint1: NSPoint(x: 384, y: 290), controlPoint2: NSPoint(x: 292, y: 390)); s.line(to: NSPoint(x: 292, y: 710))
    s.curve(to: NSPoint(x: 512, y: 790), controlPoint1: NSPoint(x: 369, y: 715), controlPoint2: NSPoint(x: 444, y: 745)); s.close(); NSColor.white.setFill(); s.fill()
    let c = NSBezierPath(); c.move(to: NSPoint(x: 410, y: 520)); c.line(to: NSPoint(x: 485, y: 440)); c.line(to: NSPoint(x: 620, y: 600)); c.lineWidth = 58; c.lineCapStyle = .round; c.lineJoinStyle = .round
    NSColor(srgbRed: 0.09, green: 0.36, blue: 0.52, alpha: 1).setStroke(); c.stroke()
    NSGraphicsContext.restoreGraphicsState(); return image.representation(using: .png, properties: [:])!
}
for size in [16, 32, 128, 256, 512] { for scale in [1, 2] { try! draw(size * scale).write(to: URL(fileURLWithPath: "\(to)/icon_\(size)x\(size)\(scale == 2 ? "@2x" : "").png")) } }
