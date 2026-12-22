import Foundation

indirect enum HTMLNode {
    case text(String)
    case element(HTMLElement)
}

struct HTMLElement {
    var tag: String
    var attributes: [String: String]
    var children: [HTMLNode]

    var style: [String: String] {
        var result: [String: String] = [:]
        for declaration in (attributes["style"] ?? "").split(separator: ";") {
            let parts = declaration.split(separator: ":", maxSplits: 1)
            guard parts.count == 2 else { continue }
            result[parts[0].trimmingCharacters(in: .whitespaces).lowercased()] = parts[1].trimmingCharacters(in: .whitespaces).lowercased()
        }
        return result
    }
}

/// Only handles the simple HTML found in the data: no scripts, and closing tags may be missing.
struct HTMLParser {
    private static let void: Set<String> = ["br", "input", "meta", "img", "hr", "col", "link"]
    /// These tags end a previous one of the same kind.
    private static let implicitlyClosed: [String: Set<String>] = ["td": ["td", "th"], "th": ["td", "th"], "tr": ["td", "th", "tr"], "li": ["li"]]

    private(set) var unknownEntities: Set<String> = []
    private var characters: [Character]
    private var position = 0
    private var stack: [HTMLElement] = [HTMLElement(tag: "#root", attributes: [:], children: [])]

    static func parse(_ html: String) -> (nodes: [HTMLNode], unknownEntities: Set<String>) {
        var parser = HTMLParser(html)
        parser.run()
        return (parser.stack[0].children, parser.unknownEntities)
    }

    private init(_ html: String) { characters = Array(html.replacingOccurrences(of: "\r\n", with: "\n")) }

    private mutating func run() {
        var text = ""
        while position < characters.count {
            if characters[position] == "<", startsTag {
                append(text: text)
                text = ""
                consumeTag()
            } else {
                text.append(characters[position])
                position += 1
            }
        }
        append(text: text)
        while stack.count > 1 { closeLast() }
    }

    /// A "<" in the text is not a tag.
    private var startsTag: Bool {
        guard position + 1 < characters.count else { return false }
        let next = characters[position + 1]
        return next == "/" || next == "!" || (next.isASCII && next.isLetter)
    }

    private mutating func consumeTag() {
        if characters[position...].starts(with: "<!--") {
            while position < characters.count, !characters[position...].starts(with: "-->") { position += 1 }
            position = min(position + 3, characters.count)
            return
        }
        var raw = ""
        var quote: Character?
        position += 1
        while position < characters.count {
            let c = characters[position]
            position += 1
            if let open = quote { if c == open { quote = nil } } else if c == "\"" || c == "'" { quote = c } else if c == ">" { break }
            raw.append(c)
        }
        if raw.hasPrefix("!") { return }
        if raw.hasPrefix("/") {
            let tag = raw.dropFirst().trimmingCharacters(in: .whitespaces).lowercased()
            guard let depth = stack.lastIndex(where: { $0.tag == tag }), depth > 0 else { return }
            while stack.count > depth { closeLast() }
            return
        }
        let name = raw.prefix { $0.isLetter || $0.isNumber }.lowercased()
        if let closes = Self.implicitlyClosed[name] {
            while let last = stack.last, closes.contains(last.tag) { closeLast() }
        }
        let attributes = raw.dropFirst(name.count).matches(of: /([A-Za-z_:][-\w:.]*)\s*(?:=\s*(?:"([^"]*)"|'([^']*)'|([^\s"'>]+)))?/)
            .reduce(into: [String: String]()) { result, match in
                let value = match.output.2 ?? match.output.3 ?? match.output.4 ?? ""
                result[match.output.1.lowercased()] = decode(String(value))
            }
        let element = HTMLElement(tag: name, attributes: attributes, children: [])
        if Self.void.contains(name) { stack[stack.count - 1].children.append(.element(element)) } else { stack.append(element) }
    }

    private mutating func closeLast() {
        let element = stack.removeLast()
        stack[stack.count - 1].children.append(.element(element))
    }

    private mutating func append(text: String) {
        guard !text.isEmpty else { return }
        stack[stack.count - 1].children.append(.text(decode(text)))
    }

    private static let entities: [String: String] = [
        "nbsp": "\u{A0}", "amp": "&", "lt": "<", "gt": ">", "quot": "\"", "apos": "'",
        "lsquo": "‘", "rsquo": "’", "ldquo": "“", "rdquo": "”", "ndash": "–", "mdash": "—", "hellip": "…",
        "bull": "•", "middot": "·", "pound": "£", "euro": "€", "deg": "°", "times": "×", "frac12": "½", "frac14": "¼",
        "eacute": "é", "egrave": "è", "aacute": "á", "iacute": "í", "oacute": "ó", "uuml": "ü", "ouml": "ö", "auml": "ä",
        "ntilde": "ñ", "ccedil": "ç", "emsp": "\u{2003}", "ensp": "\u{2002}", "thinsp": "\u{2009}", "darr": "↓", "rarr": "→", "uarr": "↑", "larr": "←",
        "sup2": "²", "sup3": "³", "acirc": "â", "ecirc": "ê", "ocirc": "ô", "agrave": "à", "atilde": "ã", "zwnj": "", "shy": "",
    ]

    private mutating func decode(_ text: String) -> String {
        guard text.contains("&") else { return text }
        var unknown: Set<String> = []
        let result = text.replacing(/&(#[0-9]+|#[xX][0-9A-Fa-f]+|[A-Za-z][A-Za-z0-9]*);/) { match -> String in
            let name = String(match.output.1)
            if name.hasPrefix("#") {
                let digits = name.dropFirst()
                let code = digits.first == "x" || digits.first == "X" ? UInt32(digits.dropFirst(), radix: 16) : UInt32(digits)
                if let code, let scalar = Unicode.Scalar(code) { return String(Character(scalar)) }
            } else if let value = Self.entities[name] {
                return value
            }
            unknown.insert(name)
            return String(match.output.0)
        }
        unknownEntities.formUnion(unknown)
        return result
    }
}
