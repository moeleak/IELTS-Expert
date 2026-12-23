import Foundation
import Testing
@testable import IELTSCore

struct LibraryTests {
    @Test func theLibraryAnswers() async throws {
        #expect(clockText(seconds: 61) == "1:01")
        await #expect(throws: PackError.self) { _ = try await LibraryContent(contentsOf: URL(filePath: "/nowhere/missing.ieltspack")) }
    }
}
