use crate::Num;

/// A range of text in UTF-16 units, as stored with annotations.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, uniffi::Record)]
pub struct TextSpan {
    pub start: Num,
    pub length: Num,
}

impl TextSpan {
    pub fn new(start: Num, length: Num) -> Self {
        Self { start, length }
    }

    /// Empty when the end is before the start.
    pub fn between(start: Num, end: Num) -> Self {
        Self::new(start, end.saturating_sub(start).max(0))
    }

    pub fn end(&self) -> Num {
        self.start.saturating_add(self.length)
    }

    pub fn is_empty(&self) -> bool {
        self.length == 0
    }

    pub fn contains(&self, offset: Num) -> bool {
        (self.start..self.end()).contains(&offset)
    }

    /// The common part; empty when there is none.
    pub fn intersect(&self, other: Self) -> Self {
        Self::between(self.start.max(other.start), self.end().min(other.end()))
    }

    /// The smallest range that covers both.
    pub fn union(&self, other: Self) -> Self {
        Self::between(self.start.min(other.start), self.end().max(other.end()))
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn spans_are_combined() {
        let (first, second) = (TextSpan::new(2, 4), TextSpan::new(5, 3));
        assert_eq!(first.intersect(second), TextSpan::new(5, 1));
        assert_eq!(first.union(second), TextSpan::new(2, 6));
        assert!(first.intersect(TextSpan::new(6, 1)).is_empty());
        assert!(first.contains(2) && first.contains(5) && !first.contains(6));
        assert_eq!(TextSpan::between(5, 2), TextSpan::new(5, 0));
    }

    #[test]
    fn huge_spans_do_not_overflow() {
        let huge = TextSpan::new(1, Num::MAX);
        assert_eq!(huge.end(), Num::MAX);
        assert_eq!(huge.intersect(TextSpan::new(0, 5)), TextSpan::new(1, 4));
        assert!(TextSpan::between(Num::MAX, Num::MIN).is_empty());
    }
}
