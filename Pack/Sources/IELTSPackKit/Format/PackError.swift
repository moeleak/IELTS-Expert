import Foundation

public enum PackError: Error, Equatable, Sendable {
    case notAPack
    case unsupportedVersion(major: Int, minor: Int)
    case corrupted(String)
    case checksumMismatch(path: String)
    case entryNotFound(String)
    case invalidPath(String)
    case duplicatePath(String)
    case io(String)
    /// 服务器忽略了 Range 请求，继续下去会下载整个文件。
    case rangeNotSupported
    case remoteChanged
    case http(status: Int)
    case network(String)
    case appUpdateRequired(version: String)
}

extension PackError: LocalizedError {
    public var errorDescription: String? {
        switch self {
        case .notAPack: "这不是有效的 .ieltspack 文件。"
        case .unsupportedVersion(let major, let minor): "题库包格式版本 \(major).\(minor) 过新，请先更新 App。"
        case .corrupted(let reason): "题库包已损坏：\(reason)"
        case .checksumMismatch(let path): "题库内容校验失败：\(path)"
        case .entryNotFound(let path): "题库包中没有：\(path)"
        case .invalidPath(let path): "题库包含有不合法的路径：\(path)"
        case .duplicatePath(let path): "题库包含有重复的路径：\(path)"
        case .io(let reason): "读写文件失败：\(reason)"
        case .rangeNotSupported: "题库服务器不支持分段下载。"
        case .remoteChanged: "服务器上的题库文件已变化，请重新检查更新。"
        case .http(let status): "题库服务器返回错误（HTTP \(status)）。"
        case .network(let reason): "网络连接失败：\(reason)"
        case .appUpdateRequired(let version): "这份题库需要 App \(version) 或更高版本。"
        }
    }
}
