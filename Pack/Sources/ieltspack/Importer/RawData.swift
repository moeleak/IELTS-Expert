import Foundation

/// The structure of the raw JSON in data/, declaring only the fields in use.
struct RawResponse<T: Decodable>: Decodable { var data: T }
struct RawList<T: Decodable>: Decodable { var list: [T] }

struct RawAlbum: Decodable {
    var id: String
    var title: String
    var channel: String?
}

struct RawAlbumUnit: Decodable {
    var id: String?
    var unitId: String?
    var averageAccuracy: Double?
    var titleZh: String?
}

struct RawIndex: Decodable {
    struct Unit: Decodable {
        struct Part: Decodable { var partNo: String? }
        var unitId: String
        var channel: String
        var title: String
        var titleZh: String?
        var parts: [Part]
    }
    var units: [Unit]
}

struct RawManifestLine: Decodable {
    var unitId: String
    var title: String
    var status: String
    var exam: String
}

struct RawExam: Decodable {
    var id: String
    var channel: String
    var title: String
    var parts: [Part]

    struct Part: Decodable {
        var title: String?
        var label: String
        var description: String?
        var article: String?
        var articleJson: String?
        var audioUrl: String?
        var groups: [Group]
    }

    struct Group: Decodable {
        var id: String
        var type: String
        var questionSubtype: String?
        var qRange: String
        var description: String
        var contentHtml: String?
        var imageUrl: String?
        var title: String?
        var subtitle: String?
        var reuse: String?
        var options: [RawOption]?
        var questions: [RawQuestion]
    }

    struct RawOption: Decodable {
        var optionNum: String
        var optionContent: String?
    }

    struct RawQuestion: Decodable {
        struct Analysis: Decodable {
            var content: String
            var labelsOne: String?
            var labelsTwo: String?
        }
        var id: String
        var qNumber: String
        var question: String?
        var options: [RawOption]?
        var sentenceIndex: String?
        var headingParagraphIndex: Int?
        var analyses: [Analysis]
    }
}

struct RawArticle: Decodable {
    var title: String?
    var segments: [Segment]

    struct Segment: Decodable {
        struct Speaker: Decodable { var id: String }
        var speaker: Speaker?
        var sentences: [Sentence]
        var words: [Word]?
    }

    struct Sentence: Decodable {
        var index: Int
        var text: String
        var start: Double?
        var end: Double?
        private enum CodingKeys: String, CodingKey { case index = "sentence_index", text, start = "start_time", end = "end_time" }
    }

    struct Word: Decodable {
        var text: String
        var start: Double
        var end: Double
        var sentence: Int
        private enum CodingKeys: String, CodingKey { case text, start = "start_time", end = "end_time", sentence = "sentence_index" }
    }
}

struct RawAnswers: Decodable {
    struct Detail: Decodable {
        var questionId: String
        var rightAnswer: String
    }
    var details: [Detail]
}

struct RawWriting: Decodable {
    struct Unit: Decodable {
        var id: String
        var title: String
        var titleZh: String?
    }
    struct Part: Decodable {
        struct Asset: Decodable { var relKey: String }
        var articleJson: String
        var writingTaskType: String
        var writingTopicType: String?
        var assets: [Asset]?
    }
    var unit: Unit
    var parts: [Part]
}

struct RawSpelling: Decodable {
    struct Item: Decodable {
        var questionId: String
        var number: Int
        var promptPrefix: String?
        var promptSuffix: String?
        var answerWord: String
        var acceptedAnswers: [String]?
        var answerGlossZh: String?
        var translationZh: String?
        var answerAudioUrl: String?
        var sentenceAudioUrl: String?
    }
    var unitId: String
    var unitTitle: String
    var unitTitleZh: String?
    var partNo: String?
    var items: [Item]
}

struct RawGuidance: Decodable {
    struct Clip: Decodable {
        var slotKey: String
        var relKey: String
    }
    var clips: [Clip]
}
