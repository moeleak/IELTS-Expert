import Foundation
import IELTSPackKit

@main
struct CLI {
    static let usage = """
        用法：
          ieltspack build <data 目录> -o <输出目录> --version <题库版本> [--min-app <最低 App 版本>]
          ieltspack sample <输出文件>
          ieltspack info <题库包>
          ieltspack verify <题库包>
          ieltspack extract <题库包> <包内路径> [-o <文件>]
        """

    static func main() async {
        var arguments = Arguments(Array(CommandLine.arguments.dropFirst()))
        do {
            switch arguments.next() {
            case "build": try await BuildCommand.run(&arguments)
            case "sample": try SampleCommand.run(&arguments)
            case "info": try await InfoCommand.run(&arguments)
            case "verify": try await VerifyCommand.run(&arguments)
            case "extract": try await ExtractCommand.run(&arguments)
            default: throw UsageError(message: usage)
            }
        } catch {
            let message = (error as? UsageError)?.message ?? (error as? LocalizedError)?.errorDescription ?? "\(error)"
            FileHandle.standardError.write(Data((message + "\n").utf8))
            exit(1)
        }
    }
}

struct UsageError: Error { var message: String }

struct Arguments {
    private var positional: [String] = []
    private var options: [String: String] = [:]

    init(_ raw: [String]) {
        var iterator = raw.makeIterator()
        while let argument = iterator.next() {
            if argument.hasPrefix("-") { options[argument] = iterator.next() ?? "" } else { positional.append(argument) }
        }
        positional.reverse()
    }

    mutating func next() -> String? { positional.popLast() }

    mutating func required(_ name: String) throws -> String {
        guard let value = next() else { throw UsageError(message: "缺少参数：\(name)\n\(CLI.usage)") }
        return value
    }

    func option(_ name: String) -> String? { options[name] }

    func requiredOption(_ name: String) throws -> String {
        guard let value = options[name], !value.isEmpty else { throw UsageError(message: "缺少选项：\(name)\n\(CLI.usage)") }
        return value
    }
}
