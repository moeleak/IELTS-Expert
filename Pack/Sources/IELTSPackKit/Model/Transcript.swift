import Foundation

/// A transcript with word timings in milliseconds.
public struct Transcript: Codable, Hashable, Sendable {
    public var segments: [Segment]

    public init(segments: [Segment]) { self.segments = segments }

    public struct Segment: Codable, Hashable, Sendable {
        public var speaker: Int
        public var sentences: [Sentence]
        public init(speaker: Int, sentences: [Sentence]) {
            self.speaker = speaker
            self.sentences = sentences
        }
    }

    public struct Sentence: Codable, Hashable, Identifiable, Sendable {
        public var index: Int
        public var text: String
        public var start: Int
        public var end: Int
        public var words: [Word]
        public var id: Int { index }

        public init(index: Int, text: String, start: Int, end: Int, words: [Word]) {
            self.index = index
            self.text = text
            self.start = start
            self.end = end
            self.words = words
        }
    }

    public struct Word: Hashable, Sendable {
        public var text: String
        public var start: Int
        public var end: Int
        public init(text: String, start: Int, end: Int) {
            self.text = text
            self.start = start
            self.end = end
        }
    }

    public var sentences: [Sentence] { segments.flatMap(\.sentences) }
}

/// There are more than 200,000 words in the pack; `["text", start, end]` arrays save space.
extension Transcript.Word: Codable {
    public init(from decoder: any Decoder) throws {
        var c = try decoder.unkeyedContainer()
        text = try c.decode(String.self)
        start = try c.decode(Int.self)
        end = try c.decode(Int.self)
    }

    public func encode(to encoder: any Encoder) throws {
        var c = encoder.unkeyedContainer()
        try c.encode(text)
        try c.encode(start)
        try c.encode(end)
    }
}
