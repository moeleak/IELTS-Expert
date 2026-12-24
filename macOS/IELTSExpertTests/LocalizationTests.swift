import Foundation
@testable import IELTSExpert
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
}
