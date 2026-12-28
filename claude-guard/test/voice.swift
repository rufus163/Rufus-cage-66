// Goes online with Apple's own functions, told about a proxy, as the quick dictation of the Claude app does. Then tries the same
// functions without the proxy, which must not get out, and says what they tell about this Mac's network
import Foundation
import Network
import AppKit
let proxy = URL(string: ProcessInfo.processInfo.environment["HTTPS_PROXY"] ?? "")!
func wait(_ s: Double, _ start: (@escaping (String) -> Void) -> Void) -> String { let done = DispatchSemaphore(value: 0); var said = "no answer"; start { said = $0; done.signal() }; _ = done.wait(timeout: .now() + s); return said }
func session(_ proxied: Bool) -> URLSession { let c = URLSessionConfiguration.ephemeral; c.timeoutIntervalForRequest = 8; if proxied { c.connectionProxyDictionary = ["HTTPSEnable": 1, "HTTPSProxy": proxy.host!, "HTTPSPort": proxy.port!, "HTTPEnable": 1, "HTTPProxy": proxy.host!, "HTTPPort": proxy.port!] }; return URLSession(configuration: c) }
let with = session(true), direct = session(false)
print("voice, a page: " + wait(10) { r in with.dataTask(with: URL(string: "https://example.com/")!) { _, a, e in r((a as? HTTPURLResponse).map { "works, \($0.statusCode)" } ?? "no: \((e as NSError?)?.code ?? 0)") }.resume() })
let socket = with.webSocketTask(with: URL(string: "wss://ws.postman-echo.com/raw")!); socket.resume()
print("voice, a socket: " + wait(10) { r in socket.send(.string("hi")) { e in if let e { r("no: \((e as NSError).code)") } }; socket.receive { m in if case .success = m { r("works") } } })
print("around, a page: " + wait(9) { r in direct.dataTask(with: URL(string: "https://1.1.1.1/cdn-cgi/trace")!) { d, _, e in r(d != nil && e == nil ? "gets out" : "refused, \((e as NSError?)?.code ?? 0)") }.resume() })
let monitor = NWPathMonitor(), queue = DispatchQueue(label: "path"); var path: NWPath?
_ = wait(3) { r in monitor.pathUpdateHandler = { path = $0; r("") }; monitor.start(queue: queue) }
let cards: [NWInterface?] = [nil] + (path?.availableInterfaces.map { Optional($0) } ?? []), quic = NWParameters(quic: NWProtocolQUIC.Options(alpn: ["h3"]))
for (name, make) in [("TCP", { NWParameters.tcp }), ("UDP", { NWParameters.udp }), ("QUIC", { quic })] as [(String, () -> NWParameters)] {
    for host in ["1.1.1.1", "2606:4700:4700::1111"] { for card in cards {
        let how = make().copy(); how.requiredInterface = card; how.preferNoProxies = true; let c = NWConnection(host: NWEndpoint.Host(host), port: 443, using: how)
        let said = wait(3) { r in c.stateUpdateHandler = { s in switch s { case .ready: if name == "UDP" { c.send(content: Data([0]), completion: .contentProcessed { r($0 == nil ? "gets out" : "refused") }) } else { r("gets out") }; case .failed(let e): r("refused, \(e)"); case .waiting(let e): r("refused, \(e)"); default: break } }; c.start(queue: queue) }
        print("around, \(name) to IPv\(host.contains(":") ? 6 : 4)\(card.map { " over \($0.name)" } ?? ""): \(said)"); c.cancel()
    } }
}
print("knows: network \(path.map { "\($0.status)" } ?? "?"), kinds \(path?.availableInterfaces.map { "\($0.type)" }.joined(separator: " ") ?? "?"), addresses of routers \(path?.gateways.count ?? 0)")
let tap = CGEvent.tapCreate(tap: .cgSessionEventTap, place: .headInsertEventTap, options: .listenOnly, eventsOfInterest: 1 << CGEventType.flagsChanged.rawValue, callback: { _, _, e, _ in Unmanaged.passUnretained(e) }, userInfo: nil)
print("knows: keys pressed in other apps, as for a double tap of a key: \(tap != nil ? "may listen" : "may not")")
