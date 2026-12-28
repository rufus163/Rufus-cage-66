// The window: categories on the left, what each gives away on the right, in the manner of Loupe. FlowLayout is Loupe's (MIT).
import AppKit
import Network
import SwiftUI

extension Level {
    var symbol: String { switch self { case .real: return "exclamationmark.octagon.fill"; case .hint: return "eye.fill"; case .mine: return "person.crop.circle.badge.checkmark"; case .fine: return "checkmark.circle.fill" } }
    var color: Color { switch self { case .real: return .red; case .hint: return .orange; case .mine: return .blue; case .fine: return .green } }
}
extension Category {
    var symbol: String {
        switch self {
        case .connection: return "globe"; case .cards: return "list.bullet.rectangle"; case .network: return "network"; case .wall: return "door.left.hand.open"; case .claude: return "app.badge"
        case .files: return "key"; case .person: return "person.crop.circle"; case .place: return "character.bubble"; case .mac: return "laptopcomputer"
        }
    }
}

@MainActor final class Model: ObservableObject {
    @Published private(set) var all: [Finding] = []
    @Published private(set) var busy = false
    @Published var page: Page? = .summary
    private var before: [String] = []      // your own addresses, seen while no VPN was on. Only kept in memory, as Claude could read a file
    private var again = false, changes: NWPathMonitor?, soon: Task<Void, Never>?

    func run() async {
        if busy { again = true; return }
        busy = true
        repeat { again = false; all = findings(await look()) } while again
        busy = false
    }
    private func look() async -> Facts {
        if option("--demo") != nil { return demo }
        let without = !vpnIsOn(); var f = await Facts.gather()
        if without, !hasVPN(f), !vpnIsOn() { before = unique((f.claudeSees + f.othersSee + f.around).map(\.address) + [f.six].compactMap { $0 }) }
        f.before = before; return f
    }
    /// Looks again by itself when the network changes, such as a VPN going on or off
    func follow() {
        let monitor = NWPathMonitor(); changes = monitor; var first = true
        monitor.pathUpdateHandler = { [weak self] _ in
            Task { @MainActor in
                if first { first = false; return }
                guard let self else { return }
                self.soon?.cancel(); self.soon = Task { try? await Task.sleep(nanoseconds: 1_500_000_000); if !Task.isCancelled { await self.run() } }
            }
        }
        monitor.start(queue: .main)
    }
    func of(_ c: Category) -> [Finding] { all.filter { $0.category == c }.sorted { $0.level < $1.level } }
    func worst(_ c: Category) -> Level? { all.filter { $0.category == c }.map(\.level).min() }
}
enum Page: Hashable { case summary, category(Category) }

struct Root: View {
    @ObservedObject var model: Model
    @State private var copied = false
    var body: some View {
        NavigationSplitView {
            List(selection: $model.page) {
                Section { SummaryLabel(model: model).tag(Page.summary).padding(.vertical, 4) }
                Section("What Claude can see and do") {
                    ForEach(Category.allCases) { c in CategoryLabel(category: c, level: model.worst(c)).tag(Page.category(c)).padding(.vertical, 3) }
                }
            }.navigationSplitViewColumnWidth(min: 270, ideal: 310, max: 420)
        } detail: {
            Group {
                switch model.page ?? .summary {
                case .summary: Summary(model: model)
                case .category(let c): Detail(category: c, items: model.of(c))
                }
            }.frame(minWidth: 420)
        }
        .toolbar {
            ToolbarItem { if model.busy { ProgressView().controlSize(.small) } }
            ToolbarItem { Button { Task { await model.run() } } label: { Label("Check Again", systemImage: "arrow.clockwise") }.disabled(model.busy).help("Check again. It also does so by itself when your network or VPN changes") }
            ToolbarItem {
                Button {
                    NSPasteboard.general.clearContents(); NSPasteboard.general.setString(report(model.all), forType: .string); copied = true
                    Task { try? await Task.sleep(nanoseconds: 1_500_000_000); copied = false }
                } label: { Label(copied ? "Copied" : "Copy Report", systemImage: copied ? "checkmark" : "doc.on.doc") }.disabled(model.all.isEmpty).help("Copy a report without your addresses, names, keys and serial number")
            }
        }
    }
}
struct Tile: View {
    let symbol: String, color: Color
    var body: some View {
        Image(systemName: symbol).font(.system(size: 15, weight: .semibold)).foregroundColor(color).frame(width: 34, height: 34)
            .background(color.opacity(0.15), in: RoundedRectangle(cornerRadius: 9, style: .continuous))
            .background(Color(nsColor: .controlBackgroundColor), in: RoundedRectangle(cornerRadius: 9, style: .continuous)).accessibilityHidden(true)      // so that it shows on a selected row
    }
}
struct SummaryLabel: View {
    @ObservedObject var model: Model
    var body: some View {
        let worst = model.all.map(\.level).min { a, b in a < b }
        HStack(spacing: 11) {
            Tile(symbol: worst == .real ? "exclamationmark.shield.fill" : "checkmark.shield.fill", color: model.all.isEmpty ? .gray : worst == .real ? .red : .green)
            VStack(alignment: .leading, spacing: 1) {
                Text("Summary").font(.headline)
                Text(model.all.isEmpty ? "Checking..." : verdict(model.all)).font(.caption).foregroundColor(.secondary).lineLimit(2)
            }
        }
    }
}
struct CategoryLabel: View {
    let category: Category, level: Level?
    var body: some View {
        HStack(spacing: 11) {
            Tile(symbol: category.symbol, color: level?.color ?? .gray)
            VStack(alignment: .leading, spacing: 1) {
                Text(category.title).font(.headline)
                Text(category.subtitle).font(.caption).foregroundColor(.secondary).lineLimit(2)
            }
        }.accessibilityElement(children: .combine).accessibilityValue(level?.title ?? "")
    }
}
struct Card: View {
    let finding: Finding; var brief = false
    @State private var everything = false
    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 10) {
            Image(systemName: finding.level.symbol).foregroundColor(finding.level.color).accessibilityLabel(finding.level.title)
            VStack(alignment: .leading, spacing: 5) {
                Text(finding.title).font(.subheadline.weight(.semibold))
                if finding.tags.isEmpty { Text(finding.value).font(.system(.callout, design: .monospaced)).textSelection(.enabled).fixedSize(horizontal: false, vertical: true) }
                else {
                    let most = brief ? 6 : 30, shown = everything ? finding.tags : Array(finding.tags.prefix(most))
                    FlowLayout(spacing: 6) {
                        ForEach(shown, id: \.self) { Text($0).font(.system(.caption, design: .monospaced)).padding(.horizontal, 8).padding(.vertical, 4).background(.quaternary, in: Capsule()) }
                        if shown.count < finding.tags.count { Button("\(finding.tags.count - shown.count) more") { everything = true }.buttonStyle(.link).font(.caption).padding(.vertical, 4) }
                    }
                }
                Text(finding.why).font(.footnote).foregroundColor(.secondary).fixedSize(horizontal: false, vertical: true)
                if let fix = finding.fix { Label(fix, systemImage: "wrench.and.screwdriver").font(.footnote).textSelection(.enabled).fixedSize(horizontal: false, vertical: true).padding(.top, 2) }
                if let action = finding.action { ActionButton(action: action) }
            }
            Spacer(minLength: 0)
        }.padding(14).frame(maxWidth: .infinity, alignment: .leading)
            .background(Color(nsColor: .controlBackgroundColor), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
            .overlay(RoundedRectangle(cornerRadius: 12, style: .continuous).strokeBorder(.quaternary))
            .contextMenu { Button("Copy") { NSPasteboard.general.clearContents(); NSPasteboard.general.setString(finding.tags.isEmpty ? finding.value : finding.tags.joined(separator: ", "), forType: .string) } }
    }
}
struct ActionButton: View {
    let action: Action
    @State private var copied = false
    var body: some View {
        switch action {
        case .copy(let command):
            HStack(alignment: .firstTextBaseline, spacing: 8) {
                Text(command).font(.system(.caption, design: .monospaced)).textSelection(.enabled).fixedSize(horizontal: false, vertical: true).padding(.horizontal, 8).padding(.vertical, 5).background(.quaternary, in: RoundedRectangle(cornerRadius: 6))
                Button(copied ? "Copied" : "Copy") {
                    NSPasteboard.general.clearContents(); NSPasteboard.general.setString(command, forType: .string); copied = true
                    Task { try? await Task.sleep(nanoseconds: 1_500_000_000); copied = false }
                }.controlSize(.small).help("Copy this command, then paste it in Terminal")
            }
        case .open(let page): Button(page.hasPrefix("http") ? "Open Website" : "Open System Settings") { if let url = URL(string: page) { NSWorkspace.shared.open(url) } }.controlSize(.small)
        }
    }
}
struct Detail: View {
    let category: Category, items: [Finding]
    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 10) {
                Text(category.subtitle).foregroundColor(.secondary).padding(.bottom, 4)
                ForEach(items) { Card(finding: $0) }
            }.padding(20)
        }.navigationTitle(category.title).id(category)
    }
}
struct Summary: View {
    @ObservedObject var model: Model
    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 10) {
                if model.all.isEmpty { ProgressView("Checking...").frame(maxWidth: .infinity).padding(.top, 120) }
                else {
                    let app = model.of(.claude).first { $0.title == "App sandbox" }
                    Text(verdict(model.all)).font(.title.bold())
                    Text(wallHere != nil ? "Started behind the wall, so this is what Claude can see and do when it is started the same way." : app == nil ? "The Claude app is not installed. Any ordinary Mac app can read this." : app!.level == .hint ? "The Claude app can read all of this without asking you." : "The Claude app runs in Apple's app sandbox, so it can read less than this.")
                        .foregroundColor(.secondary).padding(.bottom, 6)
                    ForEach([Level.real, .hint, .mine], id: \.rawValue) { level in
                        let part = model.all.filter { $0.level == level && !$0.repeated }
                        if !part.isEmpty { Text(level.title).font(.title3.bold()).padding(.top, 10); ForEach(part) { Card(finding: $0, brief: true) } }
                    }
                    Text("This is what Claude can read, not what it does read. To find your address, this asks Claude's servers, Cloudflare, Google, Amazon, ipinfo.io, myip.ipip.net and your router; nothing else leaves your Mac. Not made by Anthropic. Based on the source code of Loupe by Mysk.")
                        .font(.caption).foregroundColor(.secondary).fixedSize(horizontal: false, vertical: true).padding(.top, 12)
                }
            }.padding(20)
        }.navigationTitle("Claude Check")
    }
}
/// Puts tags in rows, as many as fit
struct FlowLayout: Layout {
    var spacing: CGFloat = 6
    private func rows(_ width: CGFloat, _ views: Subviews) -> [(views: [(Int, CGSize)], width: CGFloat, height: CGFloat)] {
        var all: [(views: [(Int, CGSize)], width: CGFloat, height: CGFloat)] = []
        for (i, v) in views.enumerated() {
            let size = v.sizeThatFits(.init(width: width, height: nil))
            if let last = all.last, last.width + spacing + size.width <= width { all[all.count - 1] = (last.views + [(i, size)], last.width + spacing + size.width, max(last.height, size.height)) }
            else { all.append(([(i, size)], size.width, size.height)) }
        }
        return all
    }
    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let all = rows(proposal.width ?? .infinity, subviews)
        return CGSize(width: all.map(\.width).max() ?? 0, height: all.map(\.height).reduce(0, +) + spacing * CGFloat(max(0, all.count - 1)))
    }
    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        var y = bounds.minY
        for row in rows(bounds.width, subviews) {
            var x = bounds.minX
            for (i, size) in row.views { subviews[i].place(at: CGPoint(x: x, y: y + (row.height - size.height) / 2), proposal: .init(size)); x += size.width + spacing }
            y += row.height + spacing
        }
    }
}

struct ClaudeCheckApp: App {
    @StateObject private var model = Model()
    var body: some Scene {
        Window("Claude Check", id: "main") {
            Root(model: model).frame(minWidth: 740, minHeight: 480).task {
                if let p = option("--page").flatMap(Category.init(rawValue:)) { model.page = .category(p) }
                model.follow(); await model.run()
            }
        }
        .defaultSize(width: 980, height: 720)
        .commands { CommandGroup(after: .toolbar) { Button("Check Again") { Task { await model.run() } }.keyboardShortcut("r") } }
    }
}
/// "x" of --name=x, and "" of --name. A word on its own would be taken for a file to open
func option(_ name: String) -> String? { CommandLine.arguments.first { $0 == name || $0.hasPrefix(name + "=") }.map { String($0.dropFirst(name.count + 1)) } }

#if !GUARD      // Claude Guard has all of this inside, but a window of its own
@main enum Main {
    static func main() {
        if option("--test") != nil { exit(test() ? 0 : 1) }
        if option("--text") != nil {      // in Terminal
            Task { @MainActor in print(report(findings(await Facts.gather()), full: option("--full") != nil)); exit(0) }
            RunLoop.main.run()
        }
        if option("--ways") != nil {      // one line for each way that was tried
            Task { @MainActor in for w in await tryWays() { print("\(!w.open ? "closed" : w.door.map { (wallHere?.opened ?? []).contains($0) } == true ? "mine  " : "OPEN  ") \(w.group) / \(w.name)") }; exit(0) }
            RunLoop.main.run()
        }
        if option("--commands") != nil {      // all that the window would offer to copy
            Task { @MainActor in for case .copy(let command)? in findings(await Facts.gather()).map(\.action) { print(command) }; exit(0) }
            RunLoop.main.run()
        }
        ClaudeCheckApp.main()
    }
}
#endif
