// swift-tools-version: 6.0
import PackageDescription

let package = Package(
    name: "IELTSPack",
    platforms: [.macOS(.v15)],
    products: [
        .library(name: "IELTSPackKit", targets: ["IELTSPackKit"]),
        .executable(name: "ieltspack", targets: ["ieltspack"]),
    ],
    targets: [
        .target(name: "IELTSPackKit"),
        .executableTarget(name: "ieltspack", dependencies: ["IELTSPackKit"]),
        .testTarget(name: "IELTSPackKitTests", dependencies: ["IELTSPackKit"]),
        .testTarget(name: "ieltspackTests", dependencies: ["ieltspack", "IELTSPackKit"]),
    ]
)
