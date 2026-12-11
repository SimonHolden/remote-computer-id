// Remote Computer ID for macOS: tiny always-on-top label + menu bar icon that
// identifies the Mac you are looking at (handy over Screen Sharing / ARD).
// Single file, built with swiftc by mac/build.sh; no Xcode project needed.

import Cocoa
import CoreText
import CryptoKit
import SystemConfiguration

let kAppName = "Remote Computer ID"
let kLabel = "com.sintech.remotecomputerid"

// ------------------------------------------------------------------ colours
extension NSColor {
    convenience init?(hex: String) {
        var h = hex.trimmingCharacters(in: .whitespaces)
        if h.hasPrefix("#") { h.removeFirst() }
        if h.count == 3 { h = h.map { "\($0)\($0)" }.joined() }
        guard h.count == 6, let v = UInt32(h, radix: 16) else { return nil }
        self.init(srgbRed: CGFloat((v >> 16) & 0xFF) / 255,
                  green: CGFloat((v >> 8) & 0xFF) / 255,
                  blue: CGFloat(v & 0xFF) / 255, alpha: 1)
    }

    var hex: String {
        let c = usingColorSpace(.sRGB) ?? self
        func b(_ x: CGFloat) -> Int { max(0, min(255, Int((x * 255).rounded()))) }
        return String(format: "#%02X%02X%02X", b(c.redComponent), b(c.greenComponent), b(c.blueComponent))
    }
}

// ------------------------------------------------------------------ settings
// Same settings.ini format as the Windows version, so one file can serve both.
struct Settings {
    var text = "{COMPUTERNAME}\n{USERNAME} | {IP}"
    var position = "BottomRight"
    var margin = 12
    var fontName = "System"
    var fontSize: CGFloat = 16
    var bold = true
    var foreColor: NSColor = .white
    var backColor: NSColor = NSColor(srgbRed: 200 / 255, green: 30 / 255, blue: 30 / 255, alpha: 1)
    var opacity = 50
    var clickThrough = true
    var onlyInRemote = false
    var allScreens = true
    var visible = true
    var autoUpdate = true
    var iconText = "" // menu bar icon; blank = first letter of the computer name

    static let positions = ["TopLeft", "TopCenter", "TopRight", "BottomLeft", "BottomCenter", "BottomRight"]
    static let positionNames = ["Top left", "Top centre", "Top right", "Bottom left", "Bottom centre", "Bottom right"]

    // Per-user settings win; a machine-wide file in /Library acts as the default.
    static var userURL: URL {
        FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Library/Application Support/RemoteComputerID/settings.ini")
    }
    static let machineURL = URL(fileURLWithPath: "/Library/Application Support/RemoteComputerID/settings.ini")

    static func load() -> Settings {
        var s = Settings()
        let url = FileManager.default.fileExists(atPath: userURL.path) ? userURL : machineURL
        guard let data = try? Data(contentsOf: url) else { return s }
        let content = String(data: data, encoding: .utf8) ?? String(data: data, encoding: .isoLatin1) ?? ""
        for raw in content.components(separatedBy: .newlines) {
            let line = raw.replacingOccurrences(of: "\u{FEFF}", with: "").trimmingCharacters(in: .whitespaces)
            guard let eq = line.firstIndex(of: "="), eq != line.startIndex,
                  !line.hasPrefix("#"), !line.hasPrefix(";"), !line.hasPrefix("[") else { continue }
            let k = line[..<eq].trimmingCharacters(in: .whitespaces).lowercased()
            let v = line[line.index(after: eq)...].trimmingCharacters(in: .whitespaces)
            switch k {
            case "text": s.text = v.replacingOccurrences(of: "\\n", with: "\n")
            case "position":
                if let p = positions.first(where: { $0.caseInsensitiveCompare(v) == .orderedSame }) { s.position = p }
            case "margin": if let n = Int(v) { s.margin = n }
            case "fontname": if !v.isEmpty { s.fontName = v }
            case "fontsize": if let n = Double(v) { s.fontSize = CGFloat(n) }
            case "bold": s.bold = parseBool(v)
            case "forecolor": if let c = NSColor(hex: v) { s.foreColor = c }
            case "backcolor": if let c = NSColor(hex: v) { s.backColor = c }
            case "opacity": if let n = Int(v) { s.opacity = n }
            case "clickthrough": s.clickThrough = parseBool(v)
            case "onlyinremote": s.onlyInRemote = parseBool(v)
            case "allscreens": s.allScreens = parseBool(v)
            case "visible": s.visible = parseBool(v)
            case "autoupdate": s.autoUpdate = parseBool(v)
            case "icontext": s.iconText = clipIcon(v)
            default: break
            }
        }
        return s
    }

    static let iconMax = 3

    // Up to three characters (as the user sees them, so an emoji counts as one).
    static func clipIcon(_ v: String) -> String {
        String(v.trimmingCharacters(in: .whitespacesAndNewlines).prefix(iconMax))
    }

    func iconLabel(computerName name: String) -> String {
        let t = Settings.clipIcon(iconText)
        if !t.isEmpty { return t }
        return name.isEmpty ? "?" : String(name.prefix(1)).uppercased()
    }

    static func parseBool(_ v: String) -> Bool {
        ["1", "true", "yes", "on"].contains(v.lowercased())
    }

    func save() {
        func b(_ x: Bool) -> String { x ? "True" : "False" }
        let lines = [
            "; Remote Computer ID settings. Use \\n for a new line in Text.",
            "; Tokens: {COMPUTERNAME} {HOSTNAME} {USERNAME} {DOMAIN} {IP} {TAILSCALE} {OS} {SESSION} {SCREEN} {SCREENS} and %ENV_VARS%",
            "Text=" + text.replacingOccurrences(of: "\r", with: "").replacingOccurrences(of: "\n", with: "\\n"),
            "Position=" + position,
            "Margin=\(margin)",
            "FontName=" + fontName,
            "FontSize=" + String(format: "%g", Double(fontSize)),
            "Bold=" + b(bold),
            "ForeColor=" + foreColor.hex,
            "BackColor=" + backColor.hex,
            "Opacity=\(opacity)",
            "ClickThrough=" + b(clickThrough),
            "OnlyInRemote=" + b(onlyInRemote),
            "AllScreens=" + b(allScreens),
            "Visible=" + b(visible),
            "AutoUpdate=" + b(autoUpdate),
            "IconText=" + iconText,
        ]
        do {
            try FileManager.default.createDirectory(at: Settings.userURL.deletingLastPathComponent(),
                                                    withIntermediateDirectories: true)
            try (lines.joined(separator: "\n") + "\n").write(to: Settings.userURL, atomically: true, encoding: .utf8)
        } catch {
            let a = NSAlert()
            a.messageText = "Could not save settings"
            a.informativeText = error.localizedDescription
            a.runModal()
        }
    }

    func resolvedFont() -> NSFont {
        let size = max(4, fontSize)
        if fontName.caseInsensitiveCompare("System") != .orderedSame {
            let fm = NSFontManager.shared
            if let f = fm.font(withFamily: fontName, traits: bold ? .boldFontMask : [], weight: 5, size: size) { return f }
            if let f = fm.font(withFamily: fontName, traits: [], weight: 5, size: size) { return f }
        }
        return NSFont.systemFont(ofSize: size, weight: bold ? .bold : .regular)
    }
}

// ------------------------------------------------------------------ tokens
enum Tokens {
    static let tokenRx = try! NSRegularExpression(pattern: "\\{(\\w+)\\}")
    static let envRx = try! NSRegularExpression(pattern: "%([A-Za-z_][A-Za-z0-9_]*)%")
    static let screenRx = try! NSRegularExpression(pattern: "\\{SCREEN(S)?\\}", options: .caseInsensitive)

    static func replace(_ rx: NSRegularExpression, in text: String,
                        _ f: (NSTextCheckingResult, NSString) -> String) -> String {
        let ns = text as NSString
        var out = ""
        var last = 0
        for m in rx.matches(in: text, range: NSRange(location: 0, length: ns.length)) {
            out += ns.substring(with: NSRange(location: last, length: m.range.location - last))
            out += f(m, ns)
            last = m.range.location + m.range.length
        }
        return out + ns.substring(from: last)
    }

    // Per-display tokens, applied after expand: {SCREEN} = this display's
    // number (1 is the main display), {SCREENS} = how many there are.
    static func forScreen(_ text: String, number: Int, count: Int) -> String {
        replace(screenRx, in: text) { m, _ in m.range(at: 1).location != NSNotFound ? "\(count)" : "\(number)" }
    }

    // A line that only held tokens which came out empty (such as {TAILSCALE}
    // while Tailscale is off) is dropped rather than left as a gap.
    static func expand(_ text: String) -> String {
        text.components(separatedBy: "\n").compactMap { line -> String? in
            let out = expandLine(line)
            let blank = { (s: String) in s.trimmingCharacters(in: .whitespaces).isEmpty }
            return blank(out) && !blank(line) ? nil : out
        }.joined(separator: "\n")
    }

    private static func expandLine(_ text: String) -> String {
        let env = ProcessInfo.processInfo.environment
        let t = replace(envRx, in: text) { m, ns in
            let name = ns.substring(with: m.range(at: 1))
            return env[name] ?? env[name.uppercased()] ?? ns.substring(with: m.range)
        }
        return replace(tokenRx, in: t) { m, ns in
            switch ns.substring(with: m.range(at: 1)).uppercased() {
            case "COMPUTERNAME": return computerName
            case "HOSTNAME": return hostName
            case "USERNAME": return NSUserName()
            case "DOMAIN": return domain
            case "IP": return ips()
            case "TAILSCALE": return tailscaleIP()
            case "OS": return osName
            case "SESSION": return isRemote() ? "Remote" : "Console"
            default: return ns.substring(with: m.range)
            }
        }
    }

    static var computerName: String {
        (SCDynamicStoreCopyComputerName(nil, nil) as String?) ?? Host.current().localizedName ?? "Mac"
    }

    static var hostName: String {
        (SCDynamicStoreCopyLocalHostName(nil) as String?) ?? ProcessInfo.processInfo.hostName
    }

    // Closest Mac equivalent of a Windows domain: the network's DNS domain.
    static var domain: String {
        if let dns = SCDynamicStoreCopyValue(nil, "State:/Network/Global/DNS" as CFString) as? [String: Any] {
            if let d = dns["DomainName"] as? String, !d.isEmpty { return d }
            if let d = (dns["SearchDomains"] as? [String])?.first, !d.isEmpty { return d }
        }
        return "WORKGROUP"
    }

    static let osName: String = {
        let v = ProcessInfo.processInfo.operatingSystemVersion
        var s = "macOS \(v.majorVersion).\(v.minorVersion)"
        if v.patchVersion > 0 { s += ".\(v.patchVersion)" }
        return s
    }()

    // Interfaces that have a router (gateway), from the network configuration.
    static func gatewayInterfaces() -> Set<String> {
        var result = Set<String>()
        let pattern = "State:/Network/Service/[^/]+/IPv4" as CFString
        guard let keys = SCDynamicStoreCopyKeyList(nil, pattern) as? [String] else { return result }
        for key in keys {
            guard let v = SCDynamicStoreCopyValue(nil, key as CFString) as? [String: Any],
                  let name = v["InterfaceName"] as? String,
                  let router = v["Router"] as? String, !router.isEmpty else { continue }
            result.insert(name)
        }
        return result
    }

    // IPv4 addresses of active interfaces. Like the Windows version, only those
    // with a gateway are shown when there are any; the primary one comes first.
    static func ips() -> String {
        let primary = (SCDynamicStoreCopyValue(nil, "State:/Network/Global/IPv4" as CFString)
                       as? [String: Any])?["PrimaryInterface"] as? String
        let gateways = gatewayInterfaces()
        let skip = ["lo", "utun", "awdl", "llw", "bridge", "anpi", "gif", "stf", "vmnet", "ap"]
        var first: [String] = [], gw: [String] = [], rest: [String] = []
        var head: UnsafeMutablePointer<ifaddrs>?
        guard getifaddrs(&head) == 0 else { return "no IP" }
        defer { freeifaddrs(head) }
        var p = head
        while let ifa = p {
            p = ifa.pointee.ifa_next
            let flags = Int32(ifa.pointee.ifa_flags)
            guard let sa = ifa.pointee.ifa_addr, sa.pointee.sa_family == UInt8(AF_INET),
                  flags & IFF_UP != 0, flags & IFF_RUNNING != 0, flags & IFF_LOOPBACK == 0 else { continue }
            let name = String(cString: ifa.pointee.ifa_name)
            if skip.contains(where: { name.hasPrefix($0) }) { continue }
            var addr = sa.withMemoryRebound(to: sockaddr_in.self, capacity: 1) { $0.pointee.sin_addr }
            var buf = [CChar](repeating: 0, count: Int(INET_ADDRSTRLEN))
            guard inet_ntop(AF_INET, &addr, &buf, socklen_t(INET_ADDRSTRLEN)) != nil else { continue }
            let ip = String(cString: buf)
            if ip.hasPrefix("169.254.") || (first + gw + rest).contains(ip) { continue }
            if name == primary { first.append(ip) }
            else if gateways.contains(name) { gw.append(ip) }
            else { rest.append(ip) }
        }
        let all = first.isEmpty && gw.isEmpty ? rest : first + gw
        return all.isEmpty ? "no IP" : all.joined(separator: ", ")
    }

    // Tailscale's IPv4 address: 100.64.0.0/10 on a VPN tunnel (utun) interface.
    // Checking only tunnels avoids mobile carriers that use the same range.
    // Empty when Tailscale isn't connected.
    static func tailscaleIP() -> String {
        var head: UnsafeMutablePointer<ifaddrs>?
        guard getifaddrs(&head) == 0 else { return "" }
        defer { freeifaddrs(head) }
        var p = head
        while let ifa = p {
            p = ifa.pointee.ifa_next
            let flags = Int32(ifa.pointee.ifa_flags)
            guard let sa = ifa.pointee.ifa_addr, sa.pointee.sa_family == UInt8(AF_INET),
                  flags & IFF_UP != 0, flags & IFF_RUNNING != 0,
                  String(cString: ifa.pointee.ifa_name).hasPrefix("utun") else { continue }
            let a = UInt32(bigEndian: sa.withMemoryRebound(to: sockaddr_in.self, capacity: 1) { $0.pointee.sin_addr.s_addr })
            if a >> 22 == (100 << 2 | 1) { // 100.64.0.0/10
                return "\(a >> 24).\(a >> 16 & 0xFF).\(a >> 8 & 0xFF).\(a & 0xFF)"
            }
        }
        return ""
    }

    // "Remote" while someone is connected with Screen Sharing / Apple Remote
    // Desktop (launchd only runs screensharingd during a session), or when this
    // login session is not the one on the physical console.
    static func isRemote() -> Bool {
        if let d = CGSessionCopyCurrentDictionary() as? [String: Any],
           let onConsole = d[kCGSessionOnConsoleKey] as? Bool, !onConsole { return true }
        return processRunning("screensharingd")
    }

    static func processRunning(_ target: String) -> Bool {
        var mib: [Int32] = [CTL_KERN, KERN_PROC, KERN_PROC_ALL, 0]
        var size = 0
        guard sysctl(&mib, u_int(mib.count), nil, &size, nil, 0) == 0, size > 0 else { return false }
        let stride = MemoryLayout<kinfo_proc>.stride
        var procs = [kinfo_proc](repeating: kinfo_proc(), count: size / stride + 32)
        size = procs.count * stride
        guard sysctl(&mib, u_int(mib.count), &procs, &size, nil, 0) == 0 else { return false }
        for i in 0..<(size / stride) {
            var comm = procs[i].kp_proc.p_comm
            let name = withUnsafeBytes(of: &comm) { String(decoding: $0.prefix(while: { $0 != 0 }), as: UTF8.self) }
            if name == target { return true }
        }
        return false
    }
}

// ------------------------------------------------------------------ open at login
// A LaunchAgent plist, the same one install.sh writes. /Library/LaunchAgents
// (all users) is managed by install.sh; the menu only toggles the per-user one.
enum LoginItem {
    static var userPlist: URL {
        FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/LaunchAgents/\(kLabel).plist")
    }
    static let allUsersPlist = URL(fileURLWithPath: "/Library/LaunchAgents/\(kLabel).plist")

    static var isAllUsers: Bool { FileManager.default.fileExists(atPath: allUsersPlist.path) }
    static var isEnabled: Bool { isAllUsers || FileManager.default.fileExists(atPath: userPlist.path) }

    static func set(_ on: Bool) throws {
        if !on { try? FileManager.default.removeItem(at: userPlist); return }
        let exe = Bundle.main.executablePath ?? CommandLine.arguments[0]
        let plist: [String: Any] = [
            "Label": kLabel,
            "ProgramArguments": [exe],
            "RunAtLoad": true,
            "ProcessType": "Interactive",
            "LimitLoadToSessionType": "Aqua",
        ]
        try FileManager.default.createDirectory(at: userPlist.deletingLastPathComponent(), withIntermediateDirectories: true)
        try PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0).write(to: userPlist)
    }
}

// ------------------------------------------------------------------ updates
// Updates come only from this repo's GitHub releases, and a download is only
// installed if it matches the SHA-256 published in the release's SHA256SUMS.txt.
struct UpdateError: LocalizedError {
    let message: String
    init(_ message: String) { self.message = message }
    var errorDescription: String? { message }
}

struct UpdateInfo {
    let tag: String
    let zipURL: URL
    let sumsURL: URL
}

enum Updater {
    static let repo = "SimonHolden/remote-computer-id"
    static let zipAsset = "RemoteComputerID-mac.zip"
    static let sumsAsset = "SHA256SUMS.txt"
    static let downloadPrefix = "https://github.com/\(repo)/releases/download/"

    static var current: String {
        Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "0"
    }

    // "v1.2.3" -> [1, 2, 3, 0]
    static func parse(_ v: String) -> [Int] {
        let s = v.hasPrefix("v") || v.hasPrefix("V") ? String(v.dropFirst()) : v
        var parts = s.split(separator: ".").map { Int($0.prefix(while: { $0.isNumber })) ?? 0 }
        while parts.count < 4 { parts.append(0) }
        return parts
    }

    static func request(_ url: URL) -> URLRequest {
        var r = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 120)
        r.setValue("RemoteComputerID-Updater", forHTTPHeaderField: "User-Agent")
        return r
    }

    static func fetch(_ url: URL) async throws -> Data {
        let (data, resp) = try await URLSession.shared.data(for: request(url))
        guard let http = resp as? HTTPURLResponse, http.statusCode == 200 else {
            throw UpdateError("GitHub replied with an error (\((resp as? HTTPURLResponse)?.statusCode ?? 0)).")
        }
        return data
    }

    // nil when there's nothing newer, or the newest release isn't fully published yet.
    static func check() async throws -> UpdateInfo? {
        var r = request(URL(string: "https://api.github.com/repos/\(repo)/releases/latest")!)
        r.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept")
        let (data, resp) = try await URLSession.shared.data(for: r)
        guard (resp as? HTTPURLResponse)?.statusCode == 200,
              let root = try JSONSerialization.jsonObject(with: data) as? [String: Any],
              let tag = root["tag_name"] as? String else { throw UpdateError("Unexpected reply from GitHub.") }
        guard parse(current).lexicographicallyPrecedes(parse(tag)) else { return nil }

        var zip: URL?, sums: URL?
        for a in root["assets"] as? [[String: Any]] ?? [] {
            guard let name = a["name"] as? String, let s = a["browser_download_url"] as? String,
                  s.hasPrefix(downloadPrefix), let u = URL(string: s) else { continue }
            if name == zipAsset { zip = u } else if name == sumsAsset { sums = u }
        }
        guard let zip, let sums else { return nil }
        return UpdateInfo(tag: tag, zipURL: zip, sumsURL: sums)
    }

    // Downloads, verifies and swaps in the new app. Returns the installed app's URL.
    static func install(_ u: UpdateInfo) async throws -> URL {
        let target = Bundle.main.bundleURL
        if target.path.contains("/AppTranslocation/") {
            throw UpdateError("macOS is running \(kAppName) from a temporary location. Drag it into your Applications folder, open it from there and try again.")
        }

        let zipData = try await fetch(u.zipURL)
        let sumsData = try await fetch(u.sumsURL)
        let expected = String(decoding: sumsData, as: UTF8.self)
            .split(whereSeparator: \.isNewline)
            .compactMap { line -> String? in
                let p = line.split(whereSeparator: { $0 == " " || $0 == "\t" || $0 == "*" })
                return p.count == 2 && p[1] == zipAsset ? p[0].lowercased() : nil
            }.first
        guard let expected else { throw UpdateError("The release has no checksum for \(zipAsset).") }
        let actual = SHA256.hash(data: zipData).map { String(format: "%02x", $0) }.joined()
        guard actual == expected else {
            throw UpdateError("The download didn't match its published checksum, so it wasn't installed.")
        }

        let fm = FileManager.default
        let work = fm.temporaryDirectory.appendingPathComponent("RemoteComputerID-update-\(UUID().uuidString)")
        try fm.createDirectory(at: work, withIntermediateDirectories: true)
        let zipFile = work.appendingPathComponent(zipAsset)
        try zipData.write(to: zipFile)
        let unpacked = work.appendingPathComponent("unpacked")
        try run("/usr/bin/ditto", ["-x", "-k", zipFile.path, unpacked.path])
        guard let newApp = try fm.contentsOfDirectory(at: unpacked, includingPropertiesForKeys: nil)
                .first(where: { $0.pathExtension == "app" }) else {
            throw UpdateError("The download didn't contain the app.")
        }
        try? run("/usr/bin/xattr", ["-dr", "com.apple.quarantine", newApp.path])

        do {
            _ = try fm.replaceItemAt(target, withItemAt: newApp)
        } catch {
            // Installed for all users (owned by root): ask for an administrator password.
            try await replaceAsAdmin(target: target, with: newApp)
        }
        try? fm.removeItem(at: work)
        return target
    }

    @MainActor
    static func replaceAsAdmin(target: URL, with newApp: URL) throws {
        func q(_ s: String) -> String { "'" + s.replacingOccurrences(of: "'", with: "'\\''") + "'" }
        let cmd = "/bin/rm -rf \(q(target.path)) && /usr/bin/ditto \(q(newApp.path)) \(q(target.path))"
        let escaped = cmd.replacingOccurrences(of: "\\", with: "\\\\").replacingOccurrences(of: "\"", with: "\\\"")
        var err: NSDictionary?
        NSAppleScript(source: "do shell script \"\(escaped)\" with administrator privileges")?.executeAndReturnError(&err)
        if let err {
            throw UpdateError(err[NSAppleScript.errorMessage] as? String ?? "Administrator permission is needed to update.")
        }
    }

    static func run(_ tool: String, _ args: [String]) throws {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: tool)
        p.arguments = args
        try p.run()
        p.waitUntilExit()
        if p.terminationStatus != 0 {
            throw UpdateError("\(URL(fileURLWithPath: tool).lastPathComponent) failed (\(p.terminationStatus)).")
        }
    }

    // Opens the new copy through Launch Services (so it outlives this process even
    // when launchd started us), then quits. The new copy waits for our lock.
    @MainActor
    static func relaunch(_ app: URL) {
        try? run("/usr/bin/open", ["-n", app.path, "--args", "--after-update"])
        NSApp.terminate(nil)
    }
}

// ------------------------------------------------------------------ drawing helpers
enum Draw {
    // Outline of a string, so it can be centred on its actual ink bounds.
    static func textPath(_ s: String, font: NSFont) -> CGPath? {
        let line = CTLineCreateWithAttributedString(NSAttributedString(string: s, attributes: [.font: font]))
        let path = CGMutablePath()
        for run in CTLineGetGlyphRuns(line) as! [CTRun] {
            let n = CTRunGetGlyphCount(run)
            var glyphs = [CGGlyph](repeating: 0, count: n)
            var pos = [CGPoint](repeating: .zero, count: n)
            CTRunGetGlyphs(run, CFRange(location: 0, length: 0), &glyphs)
            CTRunGetPositions(run, CFRange(location: 0, length: 0), &pos)
            let attrs = CTRunGetAttributes(run) as NSDictionary
            guard let f = attrs[kCTFontAttributeName as String] else { continue }
            let runFont = f as! CTFont
            for i in 0..<n {
                if let g = CTFontCreatePathForGlyph(runFont, glyphs[i], nil) {
                    path.addPath(g, transform: CGAffineTransform(translationX: pos[i].x, y: pos[i].y))
                } else {
                    // No outline but visible (a colour emoji is a bitmap): can't be drawn as a path.
                    var gl = glyphs[i], r = CGRect.zero
                    CTFontGetBoundingRectsForGlyphs(runFont, .default, &gl, &r, 1)
                    if !r.isEmpty { return nil }
                }
            }
        }
        return path.isEmpty ? nil : path
    }

    // Centres the text's ink in rect, shrinking it if needed to fit within `fit`.
    static func centred(_ s: String, font: NSFont, in rect: NSRect, color: NSColor, fit: NSSize? = nil) {
        guard let ctx = NSGraphicsContext.current?.cgContext else { return }
        func place(_ b: CGRect) {
            var k: CGFloat = 1
            if let fit, b.width > 0, b.height > 0 { k = min(1, fit.width / b.width, fit.height / b.height) }
            ctx.translateBy(x: rect.midX, y: rect.midY)
            ctx.scaleBy(x: k, y: k)
            ctx.translateBy(x: -b.midX, y: -b.midY)
        }
        ctx.saveGState()
        defer { ctx.restoreGState() }
        if let path = textPath(s, font: font) {
            place(path.boundingBoxOfPath)
            ctx.addPath(path)
            ctx.setFillColor(color.cgColor)
            ctx.fillPath()
        } else {
            // Colour emoji and the like: draw as text, centred on its image bounds.
            let line = CTLineCreateWithAttributedString(NSAttributedString(string: s, attributes: [
                .font: font, .foregroundColor: color]))
            ctx.textMatrix = .identity
            let b = CTLineGetImageBounds(line, ctx)
            guard !b.isNull, !b.isEmpty else { return }
            place(b)
            ctx.textPosition = .zero
            CTLineDraw(line, ctx)
        }
    }

    // App icon for the bundle, rendered by build.sh via --render-icon.
    static func renderAppIcon(to file: String) {
        let px = 1024
        let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: px, pixelsHigh: px, bitsPerSample: 8,
                                   samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
                                   colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
        let body = NSRect(x: 100, y: 100, width: 824, height: 824)
        Settings().backColor.setFill()
        NSBezierPath(roundedRect: body, xRadius: 185, yRadius: 185).fill()
        centred("ID", font: NSFont.systemFont(ofSize: 440, weight: .heavy), in: body, color: .white)
        NSGraphicsContext.restoreGraphicsState()
        try? rep.representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: file))
    }
}

// ------------------------------------------------------------------ overlay window
@MainActor
final class OverlayView: NSView {
    var attributed = NSAttributedString()
    var pad = NSSize.zero
    var fill: NSColor = .red
    weak var app: AppController?

    override func draw(_ dirtyRect: NSRect) {
        fill.setFill()
        NSBezierPath(roundedRect: bounds, xRadius: 4, yRadius: 4).fill()
        attributed.draw(with: bounds.insetBy(dx: pad.width, dy: pad.height),
                        options: [.usesLineFragmentOrigin, .usesFontLeading])
    }

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    override func mouseDown(with event: NSEvent) {
        if event.modifierFlags.contains(.control) { rightMouseDown(with: event) }
        else if event.clickCount == 2 { app?.showSettings() }
    }

    override func rightMouseDown(with event: NSEvent) {
        if let m = app?.menu { NSMenu.popUpContextMenu(m, with: event, for: self) }
    }
}

@MainActor
final class Overlay {
    let screen: NSScreen
    let number: Int
    let panel: NSPanel
    let view = OverlayView()
    private(set) var text = ""
    private var s = Settings()

    init(screen: NSScreen, number: Int, app: AppController) {
        self.screen = screen
        self.number = number
        panel = NSPanel(contentRect: NSRect(x: 0, y: 0, width: 10, height: 10),
                        styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.title = kAppName
        panel.isFloatingPanel = true
        panel.level = .statusBar
        // Every Space, including full-screen apps; not in Mission Control or Cmd-`.
        panel.collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle, .fullScreenAuxiliary]
        panel.hidesOnDeactivate = false
        panel.canHide = false
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.isReleasedWhenClosed = false
        panel.becomesKeyOnlyIfNeeded = true
        panel.contentView = view
        view.app = app
    }

    func apply(_ settings: Settings, text newText: String) {
        s = settings
        text = newText
        view.fill = s.backColor
        panel.alphaValue = CGFloat(max(10, min(100, s.opacity))) / 100
        panel.ignoresMouseEvents = s.clickThrough
        relayout()
    }

    func setText(_ newText: String) {
        guard newText != text else { return }
        text = newText
        relayout()
    }

    private func relayout() {
        let font = s.resolvedFont()
        let para = NSMutableParagraphStyle()
        para.alignment = s.position.hasSuffix("Center") ? .center : s.position.hasSuffix("Right") ? .right : .left
        let str = NSAttributedString(string: text.isEmpty ? " " : text,
                                     attributes: [.font: font, .foregroundColor: s.foreColor, .paragraphStyle: para])
        let lineHeight = ceil(font.ascender - font.descender + font.leading)
        let pad = NSSize(width: max(4, round(lineHeight * 0.6)), height: max(2, round(lineHeight * 0.3)))
        let r = str.boundingRect(with: NSSize(width: 100_000, height: 100_000),
                                 options: [.usesLineFragmentOrigin, .usesFontLeading])
        let w = ceil(r.width) + pad.width * 2, h = ceil(r.height) + pad.height * 2
        let vf = screen.visibleFrame // excludes the menu bar and Dock
        let m = CGFloat(s.margin)
        let x = s.position.hasSuffix("Left") ? vf.minX + m
              : s.position.hasSuffix("Right") ? vf.maxX - w - m
              : vf.minX + (vf.width - w) / 2
        // A bottom Dock is a centred strip, so the bottom corners sit beside it,
        // centred on its icons; only bottom centre needs to clear it.
        let dockBand = vf.minY - screen.frame.minY
        let y: CGFloat
        if s.position.hasPrefix("Top") { y = vf.maxY - h - m }
        else if s.position == "BottomCenter" { y = vf.minY + m }
        else if dockBand > h { y = screen.frame.minY + (dockBand - h) / 2 }
        else { y = screen.frame.minY + m }
        view.attributed = str
        view.pad = pad
        panel.setFrame(NSRect(x: round(x), y: round(y), width: w, height: h), display: true)
        view.needsDisplay = true
    }

    func show() { panel.orderFrontRegardless() }
    func close() { panel.orderOut(nil); panel.close() }
}

// ------------------------------------------------------------------ menu bar / app controller
@MainActor
final class AppController: NSObject, NSApplicationDelegate, NSMenuDelegate {
    var s = Settings.load()
    var statusItem: NSStatusItem!
    let menu = NSMenu()
    var miShow: NSMenuItem!, miAll: NSMenuItem!, miLogin: NSMenuItem!, miUpdate: NSMenuItem!
    var overlays: [Overlay] = []
    var timer: Timer?
    var updateTimer: Timer?
    var available: UpdateInfo?
    var updating = false
    var ticks = 0
    var remote = false
    var settingsWC: SettingsWindowController?

    func applicationDidFinishLaunching(_ notification: Notification) {
        menu.autoenablesItems = false
        let header = NSMenuItem(title: Tokens.computerName, action: nil, keyEquivalent: "")
        header.isEnabled = false
        menu.addItem(header)
        menu.addItem(.separator())
        miShow = addItem("Show Overlay", #selector(toggleShow))
        miAll = addItem("Show on All Displays", #selector(toggleAllScreens))
        addItem("Settings…", #selector(openSettings), key: ",")
        miLogin = addItem("Open at Login", #selector(toggleLogin))
        menu.addItem(.separator())
        miUpdate = addItem("Check for Updates…", #selector(updateClicked))
        menu.addItem(withTitle: "Version \(Updater.current)", action: nil, keyEquivalent: "").isEnabled = false
        addItem("Quit \(kAppName)", #selector(quit), key: "q")
        menu.delegate = self

        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        statusItem.menu = menu
        statusItem.button?.toolTip = "\(kAppName): \(Tokens.computerName)"
        updateIcon()

        let nc = NotificationCenter.default
        nc.addObserver(self, selector: #selector(environmentChanged),
                       name: NSApplication.didChangeScreenParametersNotification, object: nil)
        let wc = NSWorkspace.shared.notificationCenter
        for name in [NSWorkspace.sessionDidBecomeActiveNotification, NSWorkspace.didWakeNotification,
                     NSWorkspace.screensDidWakeNotification] {
            wc.addObserver(self, selector: #selector(environmentChanged), name: name, object: nil)
        }
        wc.addObserver(self, selector: #selector(bringToFront),
                       name: NSWorkspace.activeSpaceDidChangeNotification, object: nil)

        let t = Timer(timeInterval: 2, target: self, selector: #selector(tick), userInfo: nil, repeats: true)
        RunLoop.main.add(t, forMode: .common)
        timer = t

        // First automatic update check a minute after start, then daily.
        let ut = Timer(timeInterval: 24 * 3600, target: self, selector: #selector(autoCheck), userInfo: nil, repeats: true)
        ut.fireDate = Date().addingTimeInterval(60)
        RunLoop.main.add(ut, forMode: .common)
        updateTimer = ut

        remote = Tokens.isRemote()
        rebuild()
    }

    // Opening the app again while it runs (Finder, Spotlight) shows the settings.
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        showSettings()
        return false
    }

    @discardableResult
    private func addItem(_ title: String, _ action: Selector, key: String = "") -> NSMenuItem {
        let item = NSMenuItem(title: title, action: action, keyEquivalent: key)
        item.target = self
        menu.addItem(item)
        return item
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        miShow.state = s.visible ? .on : .off
        miAll.state = s.allScreens ? .on : .off
        miLogin.state = LoginItem.isEnabled ? .on : .off
        miLogin.isEnabled = !LoginItem.isAllUsers
        miLogin.toolTip = LoginItem.isAllUsers ? "Set for all users by install.sh" : nil
        miUpdate.title = available.map { "Install Update (\($0.tag))…" } ?? "Check for Updates…"
        miUpdate.isEnabled = !updating
    }

    // ---- updates
    @objc func autoCheck() { if s.autoUpdate { checkForUpdates(manual: false) } }

    @objc func updateClicked() {
        if let a = available { promptInstall(a) } else { checkForUpdates(manual: true) }
    }

    func alert(_ title: String, _ text: String) {
        let a = NSAlert()
        a.messageText = title
        a.informativeText = text
        activate()
        a.runModal()
    }

    func checkForUpdates(manual: Bool) {
        guard !updating else { return }
        updating = true
        Task { @MainActor in
            defer { updating = false }
            do {
                if let u = try await Updater.check() {
                    let isNew = available?.tag != u.tag
                    available = u
                    if isNew { updateIcon() } // adds a dot to the menu bar icon
                    if manual { promptInstall(u) }
                } else if manual {
                    alert("You're up to date", "\(kAppName) \(Updater.current) is the latest version.")
                }
            } catch {
                if manual { alert("Couldn't check for updates", error.localizedDescription) }
            }
        }
    }

    func promptInstall(_ u: UpdateInfo) {
        let a = NSAlert()
        a.messageText = "Update to \(u.tag)?"
        a.informativeText = "You have \(Updater.current). \(kAppName) will restart to finish updating, and your settings are kept."
        a.addButton(withTitle: "Update")
        a.addButton(withTitle: "Not Now")
        activate()
        guard a.runModal() == .alertFirstButtonReturn else { return }
        updating = true
        Task { @MainActor in
            do {
                let app = try await Updater.install(u)
                Updater.relaunch(app)
            } catch {
                updating = false
                alert("The update failed", error.localizedDescription)
            }
        }
    }

    @objc func toggleShow() { s.visible.toggle(); s.save(); rebuild() }
    @objc func toggleAllScreens() { s.allScreens.toggle(); s.save(); rebuild() }
    @objc func openSettings() { showSettings() }
    @objc func quit() { NSApp.terminate(nil) }

    @objc func toggleLogin() {
        let path = Bundle.main.bundlePath
        if !LoginItem.isEnabled && path.contains("/AppTranslocation/") {
            let a = NSAlert()
            a.messageText = "Move \(kAppName) to Applications first"
            a.informativeText = "macOS is running it from a temporary location, so it can't open at login from here. Drag it into your Applications folder, open it from there and try again."
            activate()
            a.runModal()
            return
        }
        do { try LoginItem.set(!LoginItem.isEnabled) } catch {
            let a = NSAlert(error: error)
            activate()
            a.runModal()
        }
    }

    @objc func environmentChanged() { rebuild() }
    @objc func bringToFront() { overlays.forEach { $0.show() } }

    @objc func tick() {
        let r = Tokens.isRemote()
        if r != remote { remote = r; rebuild(); return }
        bringToFront()
        ticks += 1
        if ticks % 15 == 0 && !overlays.isEmpty { // refresh tokens (IP etc.) every ~30 s
            let t = Tokens.expand(template())
            let count = NSScreen.screens.count
            for o in overlays { o.setText(Tokens.forScreen(t, number: o.number, count: count)) }
        }
    }

    // With labels on several displays, add the display number automatically
    // unless the user's text already places {SCREEN} somewhere.
    func template() -> String {
        var t = s.text
        if s.allScreens && NSScreen.screens.count > 1 && t.range(of: "{SCREEN}", options: .caseInsensitive) == nil {
            t += "\nScreen {SCREEN}"
        }
        return t
    }

    func rebuild() {
        overlays.forEach { $0.close() }
        overlays.removeAll()
        guard s.visible, !s.onlyInRemote || remote else { return }

        let text = Tokens.expand(template())
        let screens = NSScreen.screens // [0] is the main display (the one with the menu bar)
        let targets = s.allScreens ? Array(screens.enumerated()) : Array(screens.prefix(1).enumerated())
        for (i, sc) in targets {
            let o = Overlay(screen: sc, number: i + 1, app: self)
            o.apply(s, text: Tokens.forScreen(text, number: i + 1, count: screens.count))
            o.show()
            overlays.append(o)
        }
    }

    func activate() {
        if #available(macOS 14.0, *) { NSApp.activate() } else { NSApp.activate(ignoringOtherApps: true) }
    }

    func showSettings() {
        if settingsWC == nil {
            settingsWC = SettingsWindowController(settings: s, onApply: { [weak self] n in
                guard let self else { return }
                self.s = n
                self.s.save()
                self.updateIcon()
                self.rebuild()
            }, onClose: { [weak self] in self?.settingsWC = nil })
        }
        activate()
        settingsWC?.window?.center()
        settingsWC?.showWindow(nil)
        settingsWC?.window?.makeKeyAndOrderFront(nil)
    }

    func updateIcon() {
        let bg = s.backColor.withAlphaComponent(1), fg = s.foreColor.withAlphaComponent(1)
        let name = Tokens.computerName
        let letter = s.iconLabel(computerName: name)
        let badge = available != nil
        let img = NSImage(size: NSSize(width: 18, height: 18), flipped: false) { rect in
            let box = rect.insetBy(dx: 1, dy: 1)
            bg.setFill()
            NSBezierPath(roundedRect: box, xRadius: 3.5, yRadius: 3.5).fill()
            Draw.centred(letter, font: NSFont.systemFont(ofSize: 11.5, weight: .bold), in: box, color: fg,
                         fit: NSSize(width: box.width - 1.5, height: box.height - 3)) // near full width so 3 characters stay readable
            if badge { // update available: small dot in the top-right corner
                let dot = NSRect(x: rect.maxX - 7, y: rect.maxY - 7, width: 7, height: 7)
                NSColor.white.setFill()
                NSBezierPath(ovalIn: dot).fill()
                NSColor.systemBlue.setFill()
                NSBezierPath(ovalIn: dot.insetBy(dx: 1, dy: 1)).fill()
            }
            return true
        }
        img.isTemplate = false
        img.accessibilityDescription = kAppName
        statusItem.button?.image = img
        statusItem.button?.toolTip = "\(kAppName): \(name)" + (available.map { "\nUpdate available: \($0.tag)" } ?? "")
    }
}

// ------------------------------------------------------------------ settings window
@MainActor
final class SettingsWindowController: NSWindowController, NSWindowDelegate, NSTextFieldDelegate {
    private let original: Settings
    private let onApply: @MainActor (Settings) -> Void
    private let onClose: @MainActor () -> Void

    private let textScroll = NSTextView.scrollableTextView()
    private var textView: NSTextView { textScroll.documentView as! NSTextView }
    private let posPopup = NSPopUpButton()
    private let marginField = NSTextField()
    private let marginStepper = NSStepper()
    private let fontButton = NSButton(title: "", target: nil, action: nil)
    private let fgWell = NSColorWell()
    private let bgWell = NSColorWell()
    private let opacitySlider = NSSlider(value: 50, minValue: 10, maxValue: 100, target: nil, action: nil)
    private let opacityLabel = NSTextField(labelWithString: "")
    private let allScreens = NSButton(checkboxWithTitle: "Show on all displays", target: nil, action: nil)
    private let clickThrough = NSButton(checkboxWithTitle: "Click-through (mouse passes through the overlay)", target: nil, action: nil)
    private let onlyRemote = NSButton(checkboxWithTitle: "Only show during Screen Sharing sessions", target: nil, action: nil)
    private let autoUpdate = NSButton(checkboxWithTitle: "Check for updates automatically", target: nil, action: nil)
    private let iconField = NSTextField()
    private var fontName = "System", fontSize: CGFloat = 16, bold = true

    init(settings: Settings, onApply: @escaping @MainActor (Settings) -> Void, onClose: @escaping @MainActor () -> Void) {
        original = settings
        self.onApply = onApply
        self.onClose = onClose
        let w = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 500, height: 400),
                         styleMask: [.titled, .closable], backing: .buffered, defer: false)
        w.title = "\(kAppName) Settings"
        w.isReleasedWhenClosed = false
        w.level = .floating
        super.init(window: w)
        w.delegate = self
        build()
        fill(settings)
    }

    required init?(coder: NSCoder) { fatalError("not used") }

    private func label(_ s: String) -> NSTextField { NSTextField(labelWithString: s) }

    private func build() {
        guard let w = window else { return }

        let tv = textView
        tv.isRichText = false
        tv.font = NSFont.systemFont(ofSize: NSFont.systemFontSize)
        tv.isAutomaticQuoteSubstitutionEnabled = false
        tv.isAutomaticDashSubstitutionEnabled = false
        tv.isAutomaticTextReplacementEnabled = false
        tv.isAutomaticSpellingCorrectionEnabled = false
        tv.isContinuousSpellCheckingEnabled = false
        tv.allowsUndo = true
        textScroll.borderType = .bezelBorder
        textScroll.translatesAutoresizingMaskIntoConstraints = false
        textScroll.widthAnchor.constraint(equalToConstant: 360).isActive = true
        textScroll.heightAnchor.constraint(equalToConstant: 90).isActive = true

        let hint = NSTextField(wrappingLabelWithString:
            "Tokens: {COMPUTERNAME} {HOSTNAME} {USERNAME} {DOMAIN} {IP} {TAILSCALE} {OS} {SESSION} {SCREEN} {SCREENS}\nEnvironment variables such as %USER% also work.")
        hint.textColor = .secondaryLabelColor
        hint.font = NSFont.systemFont(ofSize: NSFont.smallSystemFontSize)
        hint.preferredMaxLayoutWidth = 360

        posPopup.addItems(withTitles: Settings.positionNames)

        marginField.alignment = .right
        marginField.widthAnchor.constraint(equalToConstant: 60).isActive = true
        marginField.target = self
        marginField.action = #selector(marginEdited)
        marginStepper.minValue = 0
        marginStepper.maxValue = 2000
        marginStepper.increment = 1
        marginStepper.target = self
        marginStepper.action = #selector(marginStepped)
        let marginRow = NSStackView(views: [marginField, marginStepper])
        marginRow.spacing = 4

        fontButton.bezelStyle = .rounded
        fontButton.target = self
        fontButton.action = #selector(chooseFont)

        for well in [fgWell, bgWell] {
            well.translatesAutoresizingMaskIntoConstraints = false
            well.widthAnchor.constraint(equalToConstant: 44).isActive = true
            well.heightAnchor.constraint(equalToConstant: 24).isActive = true
        }

        opacitySlider.target = self
        opacitySlider.action = #selector(opacityMoved)
        opacitySlider.widthAnchor.constraint(equalToConstant: 200).isActive = true
        opacityLabel.widthAnchor.constraint(equalToConstant: 44).isActive = true
        let opacityRow = NSStackView(views: [opacitySlider, opacityLabel])
        opacityRow.spacing = 8

        iconField.placeholderString = Settings().iconLabel(computerName: Tokens.computerName)
        iconField.alignment = .center
        iconField.widthAnchor.constraint(equalToConstant: 44).isActive = true
        iconField.toolTip = "Up to 3 characters. Leave blank for the first letter of the computer name."
        iconField.delegate = self

        let empty = NSGridCell.emptyContentView
        let grid = NSGridView(views: [
            [label("Text:"), textScroll],
            [empty, hint],
            [label("Position:"), posPopup],
            [label("Margin (pt):"), marginRow],
            [label("Font:"), fontButton],
            [label("Text colour:"), fgWell],
            [label("Background:"), bgWell],
            [label("Opacity:"), opacityRow],
            [label("Menu bar icon:"), iconField],
            [empty, allScreens],
            [empty, clickThrough],
            [empty, onlyRemote],
            [empty, autoUpdate],
        ])
        grid.rowSpacing = 10
        grid.columnSpacing = 10
        grid.column(at: 0).xPlacement = .trailing
        grid.column(at: 1).xPlacement = .leading
        grid.rowAlignment = .firstBaseline
        grid.row(at: 0).rowAlignment = .none
        grid.row(at: 0).yPlacement = .top
        for r in [5, 6] { grid.row(at: r).rowAlignment = .none; grid.row(at: r).yPlacement = .center }
        grid.row(at: 9).topPadding = 6

        let defaults = NSButton(title: "Defaults", target: self, action: #selector(resetDefaults))
        let apply = NSButton(title: "Apply", target: self, action: #selector(applyClicked))
        let cancel = NSButton(title: "Cancel", target: self, action: #selector(cancelClicked))
        cancel.keyEquivalent = "\u{1b}"
        let ok = NSButton(title: "OK", target: self, action: #selector(okClicked))
        ok.keyEquivalent = "\r"
        for b in [cancel, ok] { b.widthAnchor.constraint(greaterThanOrEqualToConstant: 80).isActive = true }
        let spacer = NSView()
        spacer.setContentHuggingPriority(.defaultLow, for: .horizontal)
        let buttons = NSStackView(views: [defaults, spacer, apply, cancel, ok])
        buttons.spacing = 8

        let outer = NSStackView(views: [grid, buttons])
        outer.orientation = .vertical
        outer.alignment = .leading
        outer.spacing = 20
        outer.edgeInsets = NSEdgeInsets(top: 20, left: 20, bottom: 20, right: 20)
        buttons.widthAnchor.constraint(equalTo: grid.widthAnchor).isActive = true

        w.contentView = outer
        w.setContentSize(outer.fittingSize)
    }

    private func fill(_ s: Settings) {
        textView.string = s.text
        posPopup.selectItem(at: Settings.positions.firstIndex(of: s.position) ?? Settings.positions.count - 1)
        setMargin(s.margin)
        opacitySlider.integerValue = max(10, min(100, s.opacity))
        opacityMoved()
        fontName = s.fontName; fontSize = s.fontSize; bold = s.bold
        fgWell.color = s.foreColor
        bgWell.color = s.backColor
        allScreens.state = s.allScreens ? .on : .off
        clickThrough.state = s.clickThrough ? .on : .off
        onlyRemote.state = s.onlyInRemote ? .on : .off
        autoUpdate.state = s.autoUpdate ? .on : .off
        iconField.stringValue = s.iconText
        updateFontButton()
    }

    private func collect() -> Settings {
        var n = original
        n.text = textView.string.replacingOccurrences(of: "\r\n", with: "\n")
        n.position = Settings.positions[max(0, posPopup.indexOfSelectedItem)]
        n.margin = max(0, min(2000, marginField.integerValue))
        n.opacity = opacitySlider.integerValue
        n.fontName = fontName; n.fontSize = fontSize; n.bold = bold
        n.foreColor = fgWell.color
        n.backColor = bgWell.color
        n.allScreens = allScreens.state == .on
        n.clickThrough = clickThrough.state == .on
        n.onlyInRemote = onlyRemote.state == .on
        n.autoUpdate = autoUpdate.state == .on
        n.iconText = Settings.clipIcon(iconField.stringValue)
        n.visible = true
        return n
    }

    private func setMargin(_ v: Int) {
        let c = max(0, min(2000, v))
        marginField.integerValue = c
        marginStepper.integerValue = c
    }

    // Keep the icon box to 3 characters as you type.
    func controlTextDidChange(_ obj: Notification) {
        if iconField.stringValue.count > Settings.iconMax { iconField.stringValue = String(iconField.stringValue.prefix(Settings.iconMax)) }
    }

    @objc private func marginEdited() { setMargin(marginField.integerValue) }
    @objc private func marginStepped() { setMargin(marginStepper.integerValue) }
    @objc private func opacityMoved() { opacityLabel.stringValue = "\(opacitySlider.integerValue)%" }

    private var currentFont: NSFont {
        var s = Settings()
        s.fontName = fontName; s.fontSize = fontSize; s.bold = bold
        return s.resolvedFont()
    }

    private func updateFontButton() {
        let size = String(format: "%g", Double(fontSize))
        fontButton.title = "\(fontName), \(size)pt\(bold ? ", bold" : "")"
    }

    @objc private func chooseFont() {
        let fm = NSFontManager.shared
        fm.target = self
        fm.action = #selector(changeFont(_:))
        fm.setSelectedFont(currentFont, isMultiple: false)
        fm.orderFrontFontPanel(self)
    }

    @objc func changeFont(_ sender: Any?) {
        guard let fm = sender as? NSFontManager else { return }
        let f = fm.convert(currentFont)
        fontSize = (f.pointSize * 10).rounded() / 10
        bold = fm.traits(of: f).contains(.boldFontMask)
        let family = f.familyName ?? "System"
        fontName = family.hasPrefix(".") ? "System" : family
        updateFontButton()
    }

    @objc private func resetDefaults() { fill(Settings()) }
    @objc private func applyClicked() { marginEdited(); onApply(collect()) }
    @objc private func okClicked() { marginEdited(); onApply(collect()); close() }
    @objc private func cancelClicked() { close() }

    func windowWillClose(_ notification: Notification) {
        fgWell.deactivate()
        bgWell.deactivate()
        NSColorPanel.shared.orderOut(nil)
        if NSFontManager.shared.target === self {
            NSFontManager.shared.target = nil
            NSFontPanel.shared.orderOut(nil)
        }
        onClose()
    }
}

// ------------------------------------------------------------------ main
let args = CommandLine.arguments
if let i = args.firstIndex(of: "--render-icon"), i + 1 < args.count {
    Draw.renderAppIcon(to: args[i + 1])
    exit(0)
}

// One instance per user: hold a lock in the per-user temp folder.
let lockFD = open(NSTemporaryDirectory() + "RemoteComputerID.lock", O_CREAT | O_RDWR, 0o600)
var haveLock = lockFD >= 0 && flock(lockFD, LOCK_EX | LOCK_NB) == 0
// Relaunched by the updater: give the old copy up to 15 s to quit and free the lock.
if !haveLock && lockFD >= 0 && args.contains("--after-update") {
    for _ in 0..<150 where !haveLock {
        usleep(100_000)
        haveLock = flock(lockFD, LOCK_EX | LOCK_NB) == 0
    }
}
if !haveLock { exit(0) }

MainActor.assumeIsolated {
    let app = NSApplication.shared
    let controller = AppController()
    app.delegate = controller
    app.setActivationPolicy(.accessory)
    app.run()
    _ = controller // app.delegate is weak; keep the controller alive
}
