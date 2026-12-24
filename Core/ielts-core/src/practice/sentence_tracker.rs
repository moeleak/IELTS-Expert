use crate::Num;
use crate::model::TranscriptSentence;

/// The sentence that is playing at a time in seconds. A pause belongs to the sentence before it; nothing before the first one.
pub fn sentence_at<'a>(
    sentences: impl IntoIterator<Item = &'a TranscriptSentence>,
    time: f64,
) -> Option<&'a TranscriptSentence> {
    let time = milliseconds(time);
    let started = sentences.into_iter();
    started.filter(|sentence| sentence.start <= time).last()
}

/// 2002 / 1000.0 * 1000 is a little less than 2002, which would belong to the sentence before.
pub(super) fn milliseconds(time: f64) -> Num {
    (time * 1000.0).round_ties_even() as Num
}
