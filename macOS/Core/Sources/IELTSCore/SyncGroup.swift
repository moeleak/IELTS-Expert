/// The library, with the types that the views show.
@_exported import IELTSCoreBindings

/// A class for the interface around an object of the library.
protocol Synced: AnyObject {
    /// Copies the state of the object when its revision has grown.
    func sync()
}

extension Synced {
    /// Assigning a property redraws every view that reads it, even when the value stays the same.
    func update<Value: Equatable>(_ property: ReferenceWritableKeyPath<Self, Value>, to value: Value) {
        if self[keyPath: property] != value { self[keyPath: property] = value }
    }
}

/// The records and the exercises that are open. A call to one of them can change the others too: the end of a recording submits a mock exam, which adds a record and mistakes.
/// So after every call all of them look for changes.
final class SyncGroup {
    private struct Member {
        weak var object: (any Synced)?
    }

    private var members: [Member] = []
    var count: Int { members.count }

    func add(_ objects: (any Synced)?...) { members += objects.compactMap { $0 }.map(Member.init) }

    /// Also forgets those that nobody uses any more.
    func remove(_ objects: (any Synced)?...) {
        members.removeAll { member in member.object == nil || objects.contains { $0 === member.object } }
    }

    /// Calls the library and shows what has changed.
    @discardableResult
    func change<Result>(_ call: () throws -> Result) rethrows -> Result {
        defer { sync() }
        return try call()
    }

    func sync() {
        for member in members { member.object?.sync() }
    }
}
