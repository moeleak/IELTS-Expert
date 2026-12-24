import IELTSCore

extension QuestionGroup {
    /// The library shows this to the user only as text, but the tests look for examples of each kind.
    var kind: QuestionKind {
        switch body {
        case .completion: .completion
        case .singleChoice(let judgement): judgement ? .judgement : .singleChoice
        case .multiChoice: .multiChoice
        case .matching(let matching): matching.headings ? .headings : .matching
        case .labelling(let image, _): image == nil ? .paragraphLocating : .labelling
        }
    }
}
