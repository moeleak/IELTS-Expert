// swift-tools-version: 6.2
import PackageDescription

/// `make core` puts the library in Rust here.
let products = "\(Context.packageDirectory)/../../build/core"

#if os(Linux)
/// The shared library, which is found again when the tests run.
let library: [LinkerSetting] = [.unsafeFlags(["-L\(products)/debug", "-Xlinker", "-rpath", "-Xlinker", "\(products)/debug"])]
#else
/// The static library, one for this Mac and one for all, and what it needs from the system.
let library: [LinkerSetting] = [
    .unsafeFlags(["-L\(products)/debug"], .when(configuration: .debug)),
    .unsafeFlags(["-L\(products)/release"], .when(configuration: .release)),
    .linkedFramework("CoreFoundation"),
    .linkedFramework("Security"),
    .linkedFramework("SystemConfiguration"),
]
#endif

let package = Package(
    name: "IELTSCore",
    platforms: [.macOS(.v15)],
    products: [.library(name: "IELTSCore", targets: ["IELTSCore"])],
    targets: [
        .systemLibrary(name: "IELTSCoreFFI"),
        // Written by a generator, which doesn't support the checks of Swift 6 yet.
        .target(
            name: "IELTSCoreBindings", dependencies: ["IELTSCoreFFI"], swiftSettings: [.swiftLanguageMode(.v5)],
            linkerSettings: [.linkedLibrary("ielts_core")] + library),
        // Like in the app, everything belongs to the main actor unless it says otherwise.
        .target(name: "IELTSCore", dependencies: ["IELTSCoreBindings"], swiftSettings: [.defaultIsolation(MainActor.self)]),
        .testTarget(name: "IELTSCoreTests", dependencies: ["IELTSCore"], swiftSettings: [.defaultIsolation(MainActor.self)]),
    ]
)
