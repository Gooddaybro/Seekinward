// swift-tools-version: 6.0
import PackageDescription

let package = Package(
    name: "Seekinward",
    platforms: [
        .macOS(.v14)
    ],
    products: [
        .executable(name: "Seekinward", targets: ["SeekinwardApp"]),
        .executable(name: "seekinward-hook", targets: ["SeekinwardHook"]),
        .library(name: "SharedProtocol", targets: ["SharedProtocol"])
    ],
    targets: [
        .target(
            name: "SharedProtocol",
            path: "Sources/SharedProtocol"
        ),
        .executableTarget(
            name: "SeekinwardHook",
            dependencies: ["SharedProtocol"],
            path: "Sources/SeekinwardHook"
        ),
        .executableTarget(
            name: "SeekinwardApp",
            dependencies: ["SharedProtocol"],
            path: "Sources/SeekinwardApp"
        ),
        .executableTarget(
            name: "SeekinwardTests",
            dependencies: ["SharedProtocol"],
            path: "Tests/SeekinwardTests"
        )
    ]
)
