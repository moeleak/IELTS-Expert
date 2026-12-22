import Foundation
import IELTSPackKit

/// Creates a small sample pack with original content that covers every question kind, for development and UI tests without the real data.
enum SampleCommand {
    static func run(_ arguments: inout Arguments) throws {
        let output = URL(fileURLWithPath: try arguments.required("output file"))
        try write(to: output)
        print("Created \(output.path)")
    }

    static func write(to output: URL) throws {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.sortedKeys, .withoutEscapingSlashes]
        let writer = try PackWriter(destination: output)
        func add(_ value: some Encodable, _ path: String) throws { try writer.add(try encoder.encode(value), path: path, kind: .json) }

        let exams = readings + listenings
        for (index, unit) in listenings.enumerated() { try writer.add(tone(seconds: 8, frequency: 330 + 55 * Double(index)), path: unit.audio!, kind: .audio) }
        try writer.add(tone(seconds: 2, frequency: 262), path: intro, kind: .audio)
        try writer.add(tone(seconds: 2, frequency: 196), path: outro, kind: .audio)
        try writer.add(Data(base64Encoded: mapImage, options: .ignoreUnknownCharacters)!, path: map, kind: .image)
        for item in spelling.items { try writer.add(tone(seconds: 1, frequency: 392), path: item.sentenceAudio!, kind: .audio) }
        for unit in listenings { try add(transcript, PackPath.transcript(unit.id)) }
        for unit in exams { try add(unit, PackPath.exam(unit.id)) }
        for task in writing { try add(task, PackPath.writing(task.id)) }
        try add(spelling, PackPath.spelling(spelling.id))
        try add(recall, PackPath.recall(recall.id))

        writer.beginTail()
        let catalog = Catalog(
            albums: [
                Album(id: "listening", title: "样例听力", subject: .listening, unitIDs: listenings.map(\.id)),
                Album(id: "reading", title: "样例阅读", subject: .reading, unitIDs: readings.map(\.id)),
                Album(id: "writing", title: "样例写作", subject: .writing, unitIDs: writing.map(\.id)),
            ],
            exams: exams.map { unit in
                ExamSummary(
                    id: unit.id, subject: unit.subject, title: unit.title, titleZh: unit.titleZh, part: unit.part, questionCount: unit.questions.count,
                    kinds: unit.groups.map(\.kind), averageAccuracy: 60 + Double(unit.part), media: [unit.audio].compactMap { $0 } + unit.groups.compactMap(\.image))
            },
            writing: writing.map { .init(id: $0.id, title: $0.title, titleZh: $0.titleZh, task: $0.task, category: $0.category, topic: $0.topic) },
            spelling: [.init(id: spelling.id, subject: .listening, title: spelling.title, titleZh: spelling.titleZh, part: spelling.part, itemCount: spelling.items.count)],
            recall: [.init(id: recall.id, subject: .reading, title: recall.title, titleZh: recall.titleZh, part: recall.part, itemCount: recall.sections[0].entries.count)],
            introAudio: intro, outroAudio: outro)
        try add(catalog, PackPath.catalog)
        var counts = PackManifest.Counts()
        (counts.listening, counts.reading, counts.writing, counts.spelling, counts.recall) = (listenings.count, readings.count, writing.count, 1, 1)
        counts.questions = exams.reduce(0) { $0 + $1.questions.count }
        counts.media = listenings.count + 3 + spelling.items.count
        try add(
            PackManifest(packID: "ielts-expert.sample", contentVersion: "1.0", title: "样例题库", createdAt: "2026-01-01T00:00:00Z", counts: counts),
            PackPath.manifest)
        try writer.finish()
    }

    private static let intro = "media/sample/intro.wav"
    private static let outro = "media/sample/outro.wav"
    private static let map = "media/sample/map.png"

    // MARK: Reading

    private static let paragraphs: [(label: String, sentences: [String])] = [
        ("A", ["Rooftop beekeeping began as a hobby for a handful of city residents.", "Within ten years it had spread to more than forty cities."]),
        ("B", ["Honey from the city often contains pollen from a wider range of plants than honey from farmland.", "Parks, gardens and balconies all flower at different times of year."]),
        ("C", ["Not everyone welcomed the hives.", "Some neighbours worried about stings, and councils introduced a permit costing 25 dollars."]),
        ("D", ["Researchers now use the hives to measure air quality.", "Traces of metal in the wax show which streets have the heaviest traffic."]),
    ]

    private static var passage: Passage {
        var index = -1
        return Passage(title: "Bees Above the Streets", paragraphs: paragraphs.map { paragraph in
            Passage.Paragraph(label: paragraph.label, sentences: paragraph.sentences.map {
                index += 1
                return .init(index: index, text: $0)
            })
        })
    }

    private static let readings: [ExamUnit] = [
        ExamUnit(
            id: "sample-r1", subject: .reading, title: "Bees Above the Streets", titleZh: "屋顶上的蜜蜂", part: 1, instructions: [], passage: passage, audio: nil,
            groups: [
                QuestionGroup(
                    id: "r1-1", range: "Questions 1–3", instructions: [.text("Do the following statements agree with the information in the passage?")], title: nil, subtitle: nil,
                    body: .singleChoice(judgement: true),
                    questions: [
                        question(1, "Rooftop beekeeping was started by large companies.", options: judgement, ["FALSE"], evidence: 0),
                        question(2, "City honey can contain pollen from many kinds of plants.", options: judgement, ["TRUE"], evidence: 2),
                        question(3, "City honey is more expensive than farm honey.", options: judgement, ["NOT GIVEN"], evidence: 2),
                    ]),
                QuestionGroup(
                    id: "r1-2", range: "Questions 4–5", instructions: [.text("Complete the notes. Write "), .text("ONE WORD OR A NUMBER", .bold), .text(".")], title: "City hives",
                    subtitle: nil,
                    body: .completion(content: [
                        .table(.init(bordered: true, rows: [
                            [.init(blocks: [.text(.init([.text("Topic")]))], isHeader: true), .init(blocks: [.text(.init([.text("Detail")]))], isHeader: true)],
                            [.init(blocks: [.text(.init([.text("Permit")]))]), .init(blocks: [.text(.init([.text("costs "), .blank(4), .text(" dollars")]))])],
                            [.init(blocks: [.text(.init([.text("Research")]))]), .init(blocks: [.text(.init([.text("traces of "), .blank(5), .text(" in the wax")]))])],
                        ])),
                    ], image: nil),
                    questions: [question(4, "", ["25"], evidence: 5), question(5, "", ["metal"], evidence: 7)]),
            ]),
        ExamUnit(
            id: "sample-r2", subject: .reading, title: "City Hives", titleZh: "城市蜂箱", part: 2, instructions: [], passage: passage, audio: nil,
            groups: [
                QuestionGroup(
                    id: "r2-1", range: "Questions 14–17", instructions: [.text("Choose the correct heading for each paragraph.")], title: nil, subtitle: "List of Headings",
                    body: .matching(.init(
                        content: paragraphs.enumerated().map { .text(.init([.text("Paragraph \($0.element.label) "), .blank(14 + $0.offset)])) },
                        options: [
                            Option(label: "i", text: "Objections from residents"), Option(label: "ii", text: "A small pastime grows"), Option(label: "iii", text: "Bees as a scientific tool"),
                            Option(label: "iv", text: "The variety behind the flavour"), Option(label: "v", text: "How to build a hive"),
                        ], reusable: false, headings: true, image: nil)),
                    questions: [("ii", 0), ("iv", 2), ("i", 4), ("iii", 6)].enumerated().map { question(14 + $0.offset, "", [$0.element.0], evidence: $0.element.1, paragraph: $0.offset) }),
            ]),
        ExamUnit(
            id: "sample-r3", subject: .reading, title: "What the Wax Reveals", titleZh: "蜂蜡的秘密", part: 3, instructions: [], passage: passage, audio: nil,
            groups: [
                QuestionGroup(
                    id: "r3-1", range: "Questions 27–28", instructions: [.text("Which paragraph contains the following information?")], title: nil, subtitle: nil,
                    body: .labelling(image: nil, options: letters("A", "B", "C", "D")),
                    questions: [question(27, "a reference to an official charge", ["C"], evidence: 5), question(28, "a comparison of two kinds of honey", ["B"], evidence: 2)]),
                QuestionGroup(
                    id: "r3-2", range: "Questions 29–30", instructions: [.text("Choose "), .text("TWO", .bold), .text(" letters, A–D.")], title: nil, subtitle: nil,
                    body: .multiChoice(stem: [.text("Which TWO uses of the hives are mentioned?")], options: [
                        Option(label: "A", text: "producing honey"), Option(label: "B", text: "heating homes"), Option(label: "C", text: "measuring air quality"), Option(label: "D", text: "attracting birds"),
                    ]),
                    questions: [question(29, "", ["A"], evidence: 2), question(30, "", ["C"], evidence: 6)]),
            ]),
    ]

    // MARK: Listening

    private static let spoken = [
        "Good morning, city museum, how can I help?", "I would like to book a visit for my class on Friday.", "The tour costs 12 pounds and starts at the main gate.",
        "Please bring a warm jacket because the cellar is cold.",
    ]

    /// Each sentence takes 1.8 seconds, shared evenly by its words. Like real recordings, this one starts with silence.
    private static var transcript: Transcript {
        Transcript(segments: spoken.enumerated().map { index, text in
            let words = text.split(separator: " ").map(String.init)
            let (start, step) = (max(200, index * 2000), 1800 / words.count)
            let timed = words.enumerated().map { Transcript.Word(text: $0.element, start: start + $0.offset * step, end: start + ($0.offset + 1) * step) }
            return .init(speaker: index % 2, sentences: [.init(index: index, text: text, start: start, end: start + 1800, words: timed)])
        })
    }

    private static let listenings: [ExamUnit] = [
        listening(1, "Booking a Museum Visit", "预订博物馆参观", groups: [
            QuestionGroup(
                id: "l1-1", range: "Questions 1–2", instructions: [.text("Complete the form.")], title: "Visit details", subtitle: nil,
                body: .completion(content: [.text(.init([.text("Day of visit: "), .blank(1)], bullet: "•")), .text(.init([.text("Bring a warm "), .blank(2), .text(".")], bullet: "•"))], image: nil),
                questions: [question(1, "", ["Friday"], evidence: 1), question(2, "", ["jacket", "coat"], evidence: 3)]),
            QuestionGroup(
                id: "l1-2", range: "Question 3", instructions: [.text("Choose the correct letter.")], title: nil, subtitle: nil, body: .singleChoice(judgement: false),
                questions: [question(
                    3, "Where does the tour start?", options: [Option(label: "A", text: "the cellar"), Option(label: "B", text: "the main gate"), Option(label: "C", text: "the shop")], ["B"],
                    evidence: 2)]),
        ]),
        listening(2, "Museum Map", "博物馆地图", groups: [
            QuestionGroup(
                id: "l2-1", range: "Questions 11–12", instructions: [.text("Label the map.")], title: nil, subtitle: nil, body: .labelling(image: map, options: letters("A", "B", "C", "D", "E")),
                questions: [question(11, "main gate", ["B"], evidence: 2), question(12, "cellar", ["D"], evidence: 3)]),
        ]),
        listening(3, "Planning a Project", "课题计划", groups: [
            QuestionGroup(
                id: "l3-1", range: "Questions 21–22", instructions: [.text("Who will do each task?")], title: "Tasks", subtitle: "People",
                body: .matching(.init(
                    content: [.text(.init([.text("write the report "), .blank(21)])), .text(.init([.text("book the room "), .blank(22)]))],
                    options: [Option(label: "A", text: "Maria"), Option(label: "B", text: "Tom"), Option(label: "C", text: "both")], reusable: true, headings: false, image: nil)),
                questions: [question(21, "", ["A"], evidence: 0), question(22, "", ["C"], evidence: 1)]),
        ]),
        listening(4, "A Lecture on Cellars", "地窖讲座", groups: [
            QuestionGroup(
                id: "l4-1", range: "Questions 31–32", instructions: [.text("Choose "), .text("TWO", .bold), .text(" letters, A–D.")], title: nil, subtitle: nil,
                body: .multiChoice(stem: [.text("Which TWO facts about the tour are given?")], options: [
                    Option(label: "A", text: "its price"), Option(label: "B", text: "its length"), Option(label: "C", text: "its starting point"), Option(label: "D", text: "its guide"),
                ]),
                questions: [question(31, "", ["A"], evidence: 2), question(32, "", ["C"], evidence: 2)]),
        ]),
    ]

    private static func listening(_ part: Int, _ title: String, _ titleZh: String, groups: [QuestionGroup]) -> ExamUnit {
        ExamUnit(id: "sample-l\(part)", subject: .listening, title: title, titleZh: titleZh, part: part, instructions: [], passage: nil, audio: "media/sample/l\(part).wav", groups: groups)
    }

    // MARK: Other modules

    private static let writing: [WritingTask] = [
        WritingTask(
            id: "sample-w1", title: "Museum Floor Plan", titleZh: "博物馆平面图", task: 1, category: .map, topic: "建筑",
            prompt: ["The plan below shows the layout of a small museum.", "Summarise the information by selecting and reporting the main features."], image: map),
        WritingTask(
            id: "sample-w2", title: "Free Museums", titleZh: "免费博物馆", task: 2, category: .opinion, topic: "文化",
            prompt: ["Some people think that all museums should be free to enter.", "To what extent do you agree or disagree?"], image: nil),
    ]

    private static let spelling = SpellingSet(
        id: "sample-s1", title: "Museum Words", titleZh: "博物馆词汇", part: 1,
        items: [("cellar", "The ", " is cold.", "地窖", "地窖很冷。"), ("ticket", "Please show your ", ".", "门票", "请出示你的门票。"), ("guide", "Our ", " is waiting.", "导游", "我们的导游在等。")]
            .enumerated().map { index, item in
                .init(
                    id: "sample-s1-\(index + 1)", number: index + 1, prefix: item.1, suffix: item.2, answers: [item.0], meaning: item.3, translation: item.4, wordAudio: nil,
                    sentenceAudio: "media/sample/s\(index + 1).wav")
            })

    private static let recall = RecallDocument(
        id: "sample-m1", subject: .reading, title: "Lighthouse Keepers", titleZh: "灯塔看守人", part: 1,
        sections: [.init(title: "Questions 1–2", entries: [
            .init(english: "The lamp was lit every evening at dusk.", chinese: "灯每天黄昏时点亮。"), .init(english: "Keepers recorded the weather by hand.", chinese: "看守人手写记录天气。"),
        ])])

    // MARK: Helpers

    private static let judgement = ["TRUE", "FALSE", "NOT GIVEN"].map { Option(label: $0, text: $0) }

    private static func letters(_ labels: String...) -> [Option] { labels.map { Option(label: $0, text: $0) } }

    private static func question(_ number: Int, _ prompt: String, options: [Option] = [], _ answers: [String], evidence: Int, paragraph: Int? = nil) -> Question {
        Question(
            id: "sample-q\(number)", number: number, prompt: prompt.isEmpty ? [] : [.text(prompt)], options: options, answers: answers,
            explanations: [.init(kind: .analysis, text: "答案句直接给出了“\(answers[0])”对应的信息。")], evidence: [evidence, evidence], paragraph: paragraph)
    }

    /// An 8 kHz mono 16-bit WAV with a fading beep every second.
    private static func tone(seconds: Int, frequency: Double) -> Data {
        let rate = 8000
        var samples = Data(capacity: seconds * rate * 2)
        for i in 0..<(seconds * rate) {
            let time = Double(i) / Double(rate)
            let value = Int16(6000 * exp(-4 * time.truncatingRemainder(dividingBy: 1)) * sin(2 * .pi * frequency * time))
            withUnsafeBytes(of: value.littleEndian) { samples.append(contentsOf: $0) }
        }
        var wav = Data("RIFF".utf8)
        func append(_ value: some FixedWidthInteger) { withUnsafeBytes(of: value.littleEndian) { wav.append(contentsOf: $0) } }
        append(UInt32(36 + samples.count))
        wav.append(contentsOf: "WAVEfmt ".utf8)
        append(UInt32(16)); append(UInt16(1)); append(UInt16(1)); append(UInt32(rate)); append(UInt32(rate * 2)); append(UInt16(2)); append(UInt16(16))
        wav.append(contentsOf: "data".utf8)
        append(UInt32(samples.count))
        return wav + samples
    }

    private static let mapImage = """
        iVBORw0KGgoAAAANSUhEUgAAAaQAAAEECAIAAADoMteMAAAABmJLR0QA/wD/AP+gvaeTAAAM+0lEQVR4nO3da2xT9RvA8ae7dHX3Cxtxq7o4J9FE2aabGWHBFyqGKF4ILGJ0YowawRfG
        6LwmmvAGxUwXHbzQLSKbYlAkMShoZDE6J+KcIYYRBnQXZQK7MRbGylZfHGlQ2PD/H7/+2j7fz6vSnpw+J0e/+209bV2BQEAAINrF2B4AAEKB2AFQgdgBUIHYAVCB2AFQgdgBUIHYAVCB
        2AFQgdgBUIHYAVCB2AFQgdgBUIHYAVCB2AFQgdgBUIHYAVCB2AFQgdgBUIHYAVCB2AFQgdgBUIHYAVCB2AFQgdgBUIHYAVCB2AFQgdgBUIHYAVAhztB+XS6XoT2Hs0AgYHuE/wHnKPxx
        ji4iVnYAVDC1snNE1k/RmYjcn8Cco/DHObooWNkBUIHYAVCB2AFQgdgBUIHYAVCB2AFQgdgBUIHYAVCB2AFQgdgBUIHYAVCB2AFQgdgBUIHYAVCB2AFQgdgBUIHYAVCB2AFQwezHsgOI
        RP39/d3d3ceOHUtISMjNzS0oKIjcD7UPiqqV3aJFi5KTk5OTk1955RXbs+BvtbW1yefIzMwsLCxcsmTJpk2bJicnbc+Iv42NjdXU1BQXF2dnZ5eUlNx2220LFiwoLCzMysp6+OGHd+/e
        bXvAmQmYYXTn5+Xz+YI/fLxe78TERCifPfTHO3Ohmfn111+f/r/A+fPnDw4Omh4jwDm6kLa2tssvvzx4XtLT0+fMmZOfn5+QkODc43K5qqurjc5g9HijZ2XX0NAQCATS09NFpLe396uv
        vrI9Ef6hubl57xktLS0bNmwoLS0Vke+++27VqlW2p9Puxx9/rKio6O7ujouLe+KJJ/bs2TM4ONjR0XHo0KGRkZGvv/76nnvuCQQCra2ttiedAUMRNbrzc01OTubn54vI008/PW/ePBFZ
        tmxZyJ49wKphasGVXU9Pz78eOnXqVElJiYjEx8cfP37c9CSco6kMDg5eccUVIpKYmLhjx46pNmtubq6srDQ6idHjjZKV3TfffOPz+USkqqqqqqpKRLZu3TowMGB5LEzL7XYvXbpURPx+
        f3d3t+1x9Kqtre3q6hKRtWvX3nrrrVNttmDBgg0bNoRwrossSmJXX18vIkVFRdddd11lZaXH4zl16lRTU5PtuXABwT+zZmRk2J1ErcnJyXfeeUdELrvssscee2z6jd1ud0iGMiIaYjc8
        PLxlyxYRcdZ0aWlpixcvljMFRNjy+/2ffvqpiOTn51966aW2x1Fqz549R44cEZFly5bFxERDEKYSDdfZNTU1nTx5Mi4ubvny5c49VVVVH3/88S+//NLe3l5UVGR3PDh8Pt/Y2Jhze3h4
        eP/+/W+//fauXbvi4uLeeOONKLiMK0L99NNPzo2ysjK7k5gWDbFraGgQkdtvvz0nJ8e5Z+HChbNnz/7zzz8bGhreeustq9PhbxUVFefeuXjx4ueee668vDz088DhLOtEJC8vz+4kpkX8
        qvW3335zfjQ5v8M6YmNj77//fhFpbGwcHx+3NhzOkpiYmHRG8NKt7du319XVDQ0N2Z1Ns5GREedGcnKy3UlMi/jYvffeeyKSkZFx5513nn2/077+/v6tW7famQz/tG/fvhNnjI2NDQwM
        NDY2ZmVlbdy4cd68efTOlmDjRkdH7U5iWmTHzu/3b9y4UUQqKyuDiwXH9ddf7/y1zvklF+EmIyNj+fLlmzdvjomJ2bt37+rVq21PpFR2drZz4/Dhw3YnMS2yY/f5558fPXpURNavX+86
        R3t7u4js2LHj999/tz0pzq+8vLygoEBEnNfTEXrOdd0iEvFvfb2QyI7df7m4ZGJi4v333w/BMPj/eL1eEenp6bE9iFLFxcXORY6bN28OvochKkVw7Pr6+r788ksReeqpp/ZPYeHChcJv
        suHtwIEDIpKammp7EKViY2Oda4k7OzsbGxun33hiYiIkQ5lh6G1oRnfuWLNmjfMsHR0dU23z4YcfOtt8++23RocJwfFedKGZeZr3xgYCgU2bNjmP3nHHHaYn4RxN5ciRI85lW+np6bt2
        7Zpqs7a2thUrVhidxOjxRvDKzlmv3XDDDXPmzJlqm7vuuislJUV4N0UY6Ovr6z2jq6urtbX15ZdfXrFihYi4XK5nn33W9oB6ZWdnNzU1xcfHDw0N3Xzzza+++mpfX9/ZG/z666+PPvpo
        WVnZwYMHbQ15ERiKqNGdBwKB77//3nmKmpqa6bd88MEHRSQpKWlkZMTcPKaP14TQzHzBz7PzeDz19fWmxwhwji5k586dmZmZzjO6XK7CwsL58+eXlpYGr9UXkSeffNLoDGajZGq/hk/S
        I488IiKxsbGHDx+efsvt27c7w7z77rvm5uF/pKmcN3YxMTHp6emlpaXV1dUHDx40PYODc3RBAwMDzz//vPOS0dncbvfdd9+9c+dO0wMYPV5XwMzrL85bHQ3tPAxF4vFG4swzEYnHa2vm
        ffv2+Xy+/v5+j8eTm5tbVFTk8XhC8LxGj5fYXRyReLyROPNMROLxRuLMM2H0eCP4BQoA+O+IHQAViB0AFYgdABWIHQAViB0AFYgdABWIHQAViB0AFYgdABWIHQAViB0AFYgdABWIHQAV
        iB0AFYgdABWIHQAV4ozu3fncUYQzzlH44xxdFKzsAKhg6jsoACCssLIDoAKxA6ACsQOgArEDoAKxA6ACsQOgArEDoAKxA6ACsQOgArEDoAKxA6ACsQOgArEDoAKxA6ACsQOgArEDoAKx
        A6ACsQOgArEDoAKxA6ACsQOgArEDoAKxA6ACsQOgArEDoAKxA6ACsQOgArEDoELczz//bHsGADCOlR0AFYgdABWIHQAViB0AFYgdABWIHQAViB0AFYgdABWIHQAViB0AFYgdABWIHQAV
        iB0AFYgdABWIHQAViB0AFYgdABWIHQAViB0AFYgdABWIHQAViB0AFYgdABVcgUDA9gwAYBwrOwAqEDsAKhA7ACoQOwAqEDsAKhA7ACoQOwAqEDsAKhA7ACoQOwAqEDsAKhA7ACoQOwAq
        EDsAKhA7ACoQOwAqEDsAKhA7ACoQOwAqEDsAKhA7ACoQOwAqEDsAKhA7ACrEGdqvy+UytOdwFlnfOM45giqs7ACoYGpl59DzUzRyV0mcIyjByg6ACsQOgArEDoAKxA6ACsQOgArEDoAK
        xA6ACsQOgArEDoAKxA6ACsQOgArEDoAKxA6ACsQOgArEDoAKxA6ACsQOgArEDoAKxA6ACma/g8Ko2traF154IfhPl8t1ySWXpKWlZWdnz507t6ys7N57701LS7M4IRxLly794osvpt/m
        s88+u+WWW0IzD3SK4NiNj4+Pjo6efc+JEyeOHj3a2dn5ww8/rF+/fuXKlQ899NCaNWtSUlJsDQkROXny5L/O1LlOnz4dmmGgVgTHLqi5uXn27Nki4vf7h4aGfD5fS0vLRx99NDQ0tG7d
        um3btjU3N+fn59seUzuv17tly5apHr366qtDOQwUiobYFRQUeL3e4D8rKioeeOCBtWvXPvPMM+vWrevq6lq0aNHu3bsTExMtDomEhIQbb7zR9hTQK2pfoEhKSqqrq3v88cdFZO/evXV1
        dbYnAmBT1MbO8dprrzmvUdTW1tqeBYBNUR67lJSUJUuWiEhPT8+BAwdsjwPAmmj4m930ysvL6+vrRaStra2goMD2OHqNj4+3t7ef9yG3233ttdeGeB5oE/2xy8vLc24cO3bM7iTK9fT0
        FBcXn/ehvLy83t7eEM8DbaI/dsGL7I4fP253EuVcLpfb7T7vQx6PJ8TDQKHoj93IyIhzIzU11e4kyl155ZWdnZ22p4BeUf4ChYj88ccfzo2srCy7kwCwKPpj19ra6twoKSmxOwkAi6I8
        dqOjo5988omIeL3eq666yvY4AKyJ8ti99NJLg4ODIrJq1SrbswCwKWpjNz4+Xl1d/eabb4pIYWHhypUrbU8EwKZoeDW2r6/PuXH69Onh4eFDhw61tLR88MEHzv25ubnbtm1LTk62OiPE
        7/d3dHRM9eisWbNmzZoVynmgTTTErrS09Lz3x8fH33fffTU1NZmZmSEeCefq7u6+5pprpnr0xRdfXL16dSjngTbRELsgj8eTmpqak5Mzd+7cm266qbKyMicnx/ZQAMKCKxAIGNmvyyUi
        hnYehiLxeCNx5pnQdrz4l6h9gQIAzkbsAKhA7ACoQOwAqEDsAKhA7ACoQOwAqEDsAKhA7ACoQOwAqEDsAKhA7ACoQOwAqEDsAKhA7ACoQOwAqEDsAKhA7ACoYPY7KJwPwkY44xxBCVZ2
        AFQw9YU7ABBWWNkBUIHYAVCB2AFQgdgBUIHYAVCB2AFQgdgBUIHYAVCB2AFQgdgBUIHYAVCB2AFQgdgBUIHYAVCB2AFQgdgBUIHYAVCB2AFQgdgBUIHYAVCB2AFQgdgBUIHYAVCB2AFQ
        gdgBUIHYAVCB2AFQgdgBUOEvRRZWPB4snz4AAAAASUVORK5CYII=
        """
}
