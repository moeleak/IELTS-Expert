use crate::Num;

/// One of the sounds that are played in order.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct AudioTrack {
    pub data: Vec<u8>,
    pub path: String,
    /// The unit that it belongs to; nothing for the opening and the ending of a mock exam.
    pub unit_index: Option<Num>,
}
