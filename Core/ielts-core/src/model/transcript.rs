use std::fmt;

use serde::de::{self, IgnoredAny, SeqAccess, Visitor};
use serde::{Deserialize, Deserializer, Serialize, Serializer};

use super::json::number;
use crate::Num;

/// A transcript with word timings in milliseconds.
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
pub struct Transcript {
    pub segments: Vec<TranscriptSegment>,
}

impl Transcript {
    pub fn sentences(&self) -> impl Iterator<Item = &TranscriptSentence> {
        self.segments.iter().flat_map(|segment| &segment.sentences)
    }
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
pub struct TranscriptSegment {
    #[serde(deserialize_with = "number")]
    pub speaker: Num,
    pub sentences: Vec<TranscriptSentence>,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
pub struct TranscriptSentence {
    #[serde(deserialize_with = "number")]
    pub index: Num,
    pub text: String,
    #[serde(deserialize_with = "number")]
    pub start: Num,
    #[serde(deserialize_with = "number")]
    pub end: Num,
    pub words: Vec<TranscriptWord>,
}

/// There are more than 200,000 words in the pack; `["text", start, end]` arrays save space.
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct TranscriptWord {
    pub text: String,
    pub start: Num,
    pub end: Num,
}

impl Serialize for TranscriptWord {
    fn serialize<S: Serializer>(&self, serializer: S) -> Result<S::Ok, S::Error> {
        (&self.text, self.start, self.end).serialize(serializer)
    }
}

impl<'de> Deserialize<'de> for TranscriptWord {
    fn deserialize<D: Deserializer<'de>>(json: D) -> Result<Self, D::Error> {
        json.deserialize_seq(WordVisitor)
    }
}

struct WordVisitor;

impl<'de> Visitor<'de> for WordVisitor {
    type Value = TranscriptWord;

    fn expecting(&self, formatter: &mut fmt::Formatter) -> fmt::Result {
        formatter.write_str("a word with its start and end")
    }

    fn visit_seq<A: SeqAccess<'de>>(self, mut fields: A) -> Result<Self::Value, A::Error> {
        let text = fields.next_element()?;
        let text = text.ok_or_else(|| de::Error::invalid_length(0, &self))?;
        let mut time = |position| {
            let time = fields.next_element::<i32>()?;
            let time = time.ok_or_else(|| de::Error::invalid_length(position, &self))?;
            Num::try_from(time).map_err(de::Error::custom)
        };
        let (start, end) = (time(1)?, time(2)?);
        // Later versions may add more fields.
        while fields.next_element::<IgnoredAny>()?.is_some() {}
        Ok(TranscriptWord { text, start, end })
    }
}

#[cfg(test)]
mod tests {
    use serde_json::from_str;

    use super::*;
    use crate::model::json;

    const JSON: &str = r#"{"segments":[{"sentences":[{"end":30,"index":0,"start":0,"text":"Hi there","words":[["Hi",1,20],["there",21,30]]}],"speaker":1}]}"#;

    #[test]
    fn words_are_short_lists() {
        let transcript: Transcript = from_str(JSON).unwrap();
        assert_eq!(String::from_utf8(json::write(&transcript)).unwrap(), JSON);
        let sentences: Vec<_> = transcript.sentences().collect();
        let there = TranscriptWord {
            text: "there".into(),
            start: 21,
            end: 30,
        };
        assert_eq!(sentences.len(), 1);
        assert_eq!(sentences[0].words[1], there);
    }

    #[test]
    fn words_need_all_their_times() {
        let is_read = |word| from_str::<Transcript>(&JSON.replace(r#"["Hi",1,20]"#, word)).is_ok();
        assert!(is_read(r#"["Hi",1,20,{"later":1},2]"#));
        for word in [
            "[]",
            r#"["Hi"]"#,
            r#"["Hi",1]"#,
            r#"["Hi",1,null]"#,
            r#"["Hi",1,"20"]"#,
            "[1,1,20]",
            r#"{"text":"Hi"}"#,
            "null",
        ] {
            assert!(!is_read(word), "{word}");
        }
    }
}
