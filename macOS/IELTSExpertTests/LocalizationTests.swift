import Foundation
@testable import IELTSExpert
import IELTSPackKit
import Testing

@MainActor
struct LocalizationTests {
    @Test func bothLanguagesAreInTheApp() {
        #expect(Set(Bundle.main.localizations).isSuperset(of: ["en", "zh-Hans"]))
        #expect(Bundle.main.developmentLocalization == "en")
    }

    /// The same matching that macOS uses to pick a language when the app starts.
    @Test(arguments: [(["en-GB"], "en"), (["zh-Hans-CN", "en-CN"], "zh-Hans"), (["fr-FR", "zh-Hans-FR"], "zh-Hans"), (["fr-FR"], "en")])
    func theSystemLanguageDecides(preferred: [String], expected: String) {
        #expect(Bundle.preferredLocalizations(from: Bundle.main.localizations, forPreferences: preferred).first == expected)
    }

    @Test(arguments: ["Localizable", "PackError", "InfoPlist"])
    func everyTableIsTranslated(table: String) throws {
        let url = try #require(Bundle.main.url(forResource: table, withExtension: "strings", subdirectory: nil, localization: "zh-Hans"))
        let strings = try #require(NSDictionary(contentsOf: url) as? [String: String])
        #expect(!strings.isEmpty)
        #expect(strings.values.allSatisfy { !$0.isEmpty })
    }

    /// Messages of the core library are looked up by their English text, so every one of them needs an entry.
    @Test(arguments: [
        PackError.notAPack, .unsupportedVersion(major: 9, minor: 1), .corrupted("the data is truncated"), .checksumMismatch(path: "a"), .entryNotFound("a"), .invalidPath("a"), .duplicatePath("a"),
        .io("a"), .rangeNotSupported, .remoteChanged, .http(status: 500), .network("the connection was interrupted"), .appUpdateRequired(version: "9.0"),
    ])
    func packErrorsHaveAChineseText(error: PackError) throws {
        let url = try #require(Bundle.main.url(forResource: "PackError", withExtension: "strings", subdirectory: nil, localization: "zh-Hans"))
        let strings = try #require(NSDictionary(contentsOf: url) as? [String: String])
        let message = error.localizedDescription
        let matches = strings.keys.contains { key in
            let parts = key.components(separatedBy: "%@")
            return message.hasPrefix(parts[0]) && message.hasSuffix(parts.last ?? "")
        }
        #expect(matches || strings.values.contains(message), "\(message)")
    }
}
