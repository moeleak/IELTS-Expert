import AppKit

// measure <rounds> <app>...: time until the window is there, processor time and memory of each app
func processorTime(_ pid: pid_t) -> Double {
    var usage = rusage_info_v4()
    _ = withUnsafeMutablePointer(to: &usage) { $0.withMemoryRebound(to: rusage_info_t?.self, capacity: 1) { proc_pid_rusage(pid, RUSAGE_INFO_V4, $0) } }
    var base = mach_timebase_info()
    mach_timebase_info(&base)
    return Double(usage.ri_user_time + usage.ri_system_time) * Double(base.numer) / Double(base.denom) / 1e6
}

func footprint(_ pid: pid_t) -> Double {
    var usage = rusage_info_v4()
    _ = withUnsafeMutablePointer(to: &usage) { $0.withMemoryRebound(to: rusage_info_t?.self, capacity: 1) { proc_pid_rusage(pid, RUSAGE_INFO_V4, $0) } }
    return Double(usage.ri_phys_footprint) / 1e6
}

func hasWindow(_ pid: pid_t) -> Bool {
    let windows = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
    return windows.contains { window in
        guard (window[kCGWindowOwnerPID as String] as? pid_t) == pid, let bounds = window[kCGWindowBounds as String] as? [String: Double] else { return false }
        return bounds["Height"] ?? 0 > 400
    }
}

let rounds = Int(CommandLine.arguments[1])!
let apps = Array(CommandLine.arguments.dropFirst(2))
var results: [String: [[Double]]] = [:]
for round in 0...rounds {
    for app in apps {
        let process = Process()
        process.executableURL = URL(fileURLWithPath: app + "/Contents/MacOS/IELTS Expert")
        process.standardError = FileHandle.nullDevice
        let start = ContinuousClock.now
        try process.run()
        while !hasWindow(process.processIdentifier), ContinuousClock.now - start < .seconds(30) { usleep(2000) }
        let shown = (ContinuousClock.now - start) / .milliseconds(1)
        sleep(4)
        let begin = processorTime(process.processIdentifier)
        sleep(6)
        let end = processorTime(process.processIdentifier)
        let row = [shown, begin, end - begin, footprint(process.processIdentifier)]
        process.terminate()
        process.waitUntilExit()
        // The first start of each one is slower, because the system checks the app.
        if round > 0 { results[app, default: []].append(row) } else { print("first", app, row.map { Int($0) }) }
    }
}
for app in apps {
    let rows = results[app]!
    let medians = (0..<4).map { column in rows.map { $0[column] }.sorted()[rows.count / 2] }
    print(app, "window ms, processor ms until 4 s after it, processor ms in 6 s without use, memory MB:", medians.map { ($0 * 10).rounded() / 10 })
    print(rows.map { Int($0[0]) })
}
