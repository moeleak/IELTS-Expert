import Foundation

struct ByteReader {
    private let data: Data
    private var position: Data.Index

    init(_ data: Data) {
        self.data = data
        self.position = data.startIndex
    }

    var isAtEnd: Bool { position == data.endIndex }

    mutating func integer<T: FixedWidthInteger & UnsignedInteger>(_: T.Type = T.self) throws -> T {
        var value: T = 0
        for (shift, byte) in try bytes(MemoryLayout<T>.size).enumerated() {
            value |= T(byte) << T(shift * 8)
        }
        return value
    }

    mutating func bytes(_ count: Int) throws -> Data {
        guard count >= 0, data.endIndex - position >= count else { throw PackError.corrupted("the data is truncated") }
        defer { position += count }
        return data[position..<(position + count)]
    }
}

extension Data {
    mutating func appendLittleEndian<T: FixedWidthInteger>(_ value: T) {
        Swift.withUnsafeBytes(of: value.littleEndian) { append(contentsOf: $0) }
    }
}
