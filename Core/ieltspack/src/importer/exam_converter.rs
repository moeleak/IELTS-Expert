use std::collections::{BTreeMap, HashMap, HashSet};
use std::fmt::{self, Display};
use std::ops::Range;
use std::sync::LazyLock;

use anyhow::{Context, Result, bail};
use ielts_core::Num;
use ielts_core::model::{
    AnswerOption, Block, ExamUnit, Explanation, ExplanationKind, Inline, MatchingContent,
    ParagraphRole, Passage, Question, QuestionBody, QuestionGroup, Subject, Transcript,
    TranscriptSegment, TranscriptSentence, TranscriptWord, block_blanks,
};
use ielts_core::text::characters::lowercased;
use regex::Regex;

use super::html_converter::HtmlConverter;
use super::passage_builder::BuiltPassage;
use super::raw_data::{
    RawAnalysis, RawAnswers, RawArticle, RawExam, RawGroup, RawOption, RawQuestion,
};
use super::text::{collapse, last_number, trimmed};
use super::{ImportReport, media_path, passage_builder, subject};

/// An exam with everything that belongs to it.
pub struct ConvertedExam {
    pub unit: ExamUnit,
    pub transcript: Option<Transcript>,
    /// Path inside the pack → path under `data/assets`.
    pub media: BTreeMap<String, String>,
    pub report: ImportReport,
}

/// Combines a raw exam and its answers.
pub fn convert(
    raw: &RawExam,
    answers: &RawAnswers,
    title_zh: Option<String>,
) -> Result<ConvertedExam> {
    let mut keys = HashMap::new();
    for answer in &answers.details {
        let key = keys.entry(answer.question_id.as_str());
        key.or_insert(answer.right_answer.as_str());
    }
    let converter = ExamConverter {
        name: format!("{} ({})", raw.title, raw.id),
        answers: keys,
        html: HtmlConverter::default(),
        report: ImportReport::default(),
        media: BTreeMap::new(),
    };
    converter.run(raw, title_zh)
}

struct ExamConverter<'a> {
    name: String,
    /// The accepted answers of each question.
    answers: HashMap<&'a str, &'a str>,
    html: HtmlConverter,
    report: ImportReport,
    media: BTreeMap<String, String>,
}

/// What the questions of an exam refer to.
#[derive(Clone, Copy)]
struct Source<'a> {
    passage: Option<&'a BuiltPassage>,
    /// The indexes of all sentences.
    sentences: &'a HashSet<Num>,
}

impl ExamConverter<'_> {
    fn run(mut self, raw: &RawExam, title_zh: Option<String>) -> Result<ConvertedExam> {
        let subject = subject(&raw.channel).filter(|subject| *subject != Subject::Writing);
        let (Some(subject), [part]) = (subject, raw.parts.as_slice()) else {
            bail!("{}: unknown subject or part", self.name);
        };
        let number = last_number(&part.label);
        let number = number.with_context(|| format!("{}: unknown subject or part", self.name))?;
        let article = part.article_json.as_deref();
        let article = article.with_context(|| format!("{}: no passage", self.name))?;
        let article: RawArticle = serde_json::from_str(article)
            .with_context(|| format!("{}: can’t read the passage", self.name))?;

        let (mut passage, mut transcript, mut audio) = (None, None, None);
        let groups;
        if subject == Subject::Reading {
            let titles = [&part.title, &article.title].into_iter().flatten();
            let mut titles = titles.map(|title| trimmed(title));
            let title = titles.find(|title| !title.is_empty());
            let title = title.unwrap_or(trimmed(&raw.title));
            let built = passage_builder::build(&article.segments, part.article.as_deref(), title);
            let paragraphs = built.passage.paragraphs.iter();
            let sentences = paragraphs.flat_map(|paragraph| &paragraph.sentences);
            let source = Source {
                passage: Some(&built),
                sentences: &sentences.filter_map(|sentence| sentence.index).collect(),
            };
            groups = self.groups(&part.groups, source)?;
            passage = Some(self.without_spoilers(built.passage, &groups));
        } else {
            let url = part.audio_url.as_deref();
            let url = url.with_context(|| format!("{}: no audio", self.name))?;
            audio = Some(self.add_media(url)?);
            let sentences = article
                .segments
                .iter()
                .flat_map(|segment| &segment.sentences);
            let source = Source {
                passage: None,
                sentences: &sentences.map(|sentence| sentence.index).collect(),
            };
            groups = self.groups(&part.groups, source)?;
            transcript = Some(convert_transcript(&article));
        }
        let unit = ExamUnit {
            id: raw.id.clone(),
            subject,
            title: trimmed(&raw.title).into(),
            title_zh,
            part: number,
            instructions: self.html.inlines_from(&part.description),
            passage,
            audio,
            groups,
        };
        self.report.absorb(self.html);
        Ok(ConvertedExam {
            unit,
            transcript,
            media: self.media,
            report: self.report,
        })
    }

    fn groups(&mut self, groups: &[RawGroup], source: Source) -> Result<Vec<QuestionGroup>> {
        let groups = groups.iter().map(|group| self.group(group, source));
        groups.collect()
    }

    fn group(&mut self, group: &RawGroup, source: Source) -> Result<QuestionGroup> {
        let content = self.html.blocks_from(&group.content_html);
        self.check_blanks(group, &content);
        let shared = options(&group.options);
        let shared = shared.or_else(|| {
            group
                .questions
                .iter()
                .find_map(|question| options(&question.options))
        });
        let shared = shared.unwrap_or_default();
        let headings = group
            .questions
            .iter()
            .all(|question| question.heading_paragraph_index.is_some());
        let mut questions = Vec::new();
        for raw in &group.questions {
            let mut question = self.question(raw, &group.kind, &shared, source)?;
            if let Some(passage) = source.passage.filter(|_| headings) {
                question.paragraph = self.heading_paragraph(raw, passage);
            }
            questions.push(question);
        }

        let image = match group.image_url.as_str() {
            "" => None,
            url => Some(self.add_media(url)?),
        };
        let body = match group.kind.as_str() {
            COMPLETION => QuestionBody::Completion { content, image },
            SINGLE_CHOICE => QuestionBody::SingleChoice {
                judgement: shared
                    .iter()
                    .any(|option| option.text.to_uppercase() == "NOT GIVEN"),
            },
            "multiple-choice" => QuestionBody::MultiChoice {
                stem: self.shared_prompt(group)?,
                options: shared,
            },
            "matching" => QuestionBody::Matching {
                content: MatchingContent {
                    content,
                    options: shared,
                    reusable: group.reuse.as_deref() == Some("1"),
                    headings,
                    image,
                },
            },
            "map" => QuestionBody::Labelling {
                image,
                options: shared,
            },
            kind => bail!("{}: unknown question kind {kind}", self.name),
        };
        let clean = |text: &str| Some(collapse(text)).filter(|text| !text.is_empty());
        Ok(QuestionGroup {
            id: group.id.clone(),
            range: group.q_range.clone(),
            instructions: self.html.inlines_from(&group.description),
            title: clean(&group.title),
            subtitle: clean(&group.subtitle),
            body,
            questions,
        })
    }

    fn check_blanks(&mut self, group: &RawGroup, content: &[Block]) {
        let blanks = block_blanks(content);
        if group.kind == COMPLETION && blanks.is_empty() {
            self.problem(&group.q_range, "no blanks");
        }
        let numbers = group
            .questions
            .iter()
            .filter_map(|question| question.q_number.parse().ok());
        let mut numbers: Vec<Num> = numbers.collect();
        numbers.sort_unstable();
        let mut sorted = blanks.clone();
        sorted.sort_unstable();
        if !content.is_empty() && sorted != numbers {
            self.problem(
                &group.q_range,
                format_args!("the blanks {blanks:?} don’t match the question numbers"),
            );
        }
    }

    /// The questions of a multiple-choice question all repeat its prompt.
    fn shared_prompt(&mut self, group: &RawGroup) -> Result<Vec<Inline>> {
        let mut prompts = group.questions.iter().map(|question| &question.question);
        match prompts.next() {
            Some(first) if prompts.all(|prompt| collapse(prompt) == collapse(first)) => {
                Ok(self.html.inlines_from(first))
            }
            _ => bail!(
                "{}: the prompts of a multiple-choice question differ",
                self.name
            ),
        }
    }

    fn question(
        &mut self,
        question: &RawQuestion,
        kind: &str,
        shared: &[AnswerOption],
        source: Source,
    ) -> Result<Question> {
        let number = question.q_number.parse();
        let number = number.with_context(|| {
            format!(
                "{}: invalid question number {}",
                self.name, question.q_number
            )
        })?;
        let mut own = Vec::new();
        let answers = match kind {
            COMPLETION => self.written_answers(question),
            SINGLE_CHOICE => {
                own = options(&question.options).unwrap_or_else(|| shared.to_owned());
                self.chosen_answer(question, &own)
            }
            _ => self.chosen_answer(question, shared),
        };
        Ok(Question {
            id: question.id.clone(),
            number,
            prompt: self.html.inlines_from(&question.question),
            options: own,
            answers,
            explanations: question.analyses.iter().filter_map(explanation).collect(),
            evidence: self.evidence(question, source.sentences),
            paragraph: None,
        })
    }

    fn raw_answer(&mut self, question: &RawQuestion) -> Option<&str> {
        let answer = self.answers.get(question.id.as_str());
        let answer = answer
            .map(|answer| trimmed(answer))
            .filter(|answer| !answer.is_empty());
        if answer.is_none() {
            self.problem(question, "no answer");
        }
        answer
    }

    fn written_answers(&mut self, question: &RawQuestion) -> Vec<String> {
        let answers = self
            .raw_answer(question)
            .unwrap_or_default()
            .split('|')
            .map(collapse);
        answers.filter(|answer| !answer.is_empty()).collect()
    }

    /// Writes the answer the way the options do (the raw data has "V" for "v").
    fn chosen_answer(&mut self, question: &RawQuestion, options: &[AnswerOption]) -> Vec<String> {
        let Some(answer) = self.raw_answer(question).map(String::from) else {
            return Vec::new();
        };
        if options.iter().any(|option| option.label == answer) {
            return vec![answer];
        }
        let mut labels = options.iter().map(|option| &option.label);
        if let Some(label) = labels.find(|label| lowercased(label) == lowercased(&answer)) {
            self.fix(
                question,
                format_args!("answer {answer} changed to option {label}"),
            );
            return vec![label.clone()];
        }
        self.problem(question, format_args!("answer {answer} is not an option"));
        vec![answer]
    }

    fn heading_paragraph(&mut self, question: &RawQuestion, built: &BuiltPassage) -> Option<Num> {
        let index = question.heading_paragraph_index?;
        let position = usize::try_from(index - 1).ok();
        let position = position
            .and_then(|index| built.positions.get(index))
            .copied();
        // When the prompt says "Paragraph C", trust that letter.
        if let Some(label) = named_paragraph(&question.question)
            && let Some(named) = built
                .passage
                .paragraphs
                .iter()
                .position(|paragraph| paragraph.label.as_deref() == Some(label))
        {
            if position.is_some_and(|position| position != named) {
                self.fix(question, format_args!("heading moved to paragraph {label}"));
            }
            return Some(named as Num);
        }
        if position.is_none() {
            self.problem(question, format_args!("invalid paragraph index {index}"));
        }
        position.map(|position| position as Num)
    }

    fn evidence(&mut self, question: &RawQuestion, sentences: &HashSet<Num>) -> Option<Vec<Num>> {
        let raw = &question.sentence_index;
        let numbers: Vec<Num> = raw
            .split('-')
            .filter_map(|number| number.parse().ok())
            .collect();
        let range = *numbers.first()?..=*numbers.last()?;
        // Sentences that only held a paragraph letter were merged into its label; shrink the range to the sentences that remain.
        let kept = || sentences.iter().filter(|index| range.contains(index));
        if let (Some(first), Some(last)) = (kept().min(), kept().max()) {
            return Some(vec![*first, *last]);
        }
        self.problem(question, format_args!("invalid sentence index {raw}"));
        None
    }

    /// A few passages have subheadings that are the options of the heading question; remove them so that they don’t give the answers away.
    fn without_spoilers(&mut self, mut passage: Passage, groups: &[QuestionGroup]) -> Passage {
        let headings = groups.iter().filter_map(|group| match &group.body {
            QuestionBody::Matching { content } if content.headings => Some(&content.options),
            _ => None,
        });
        let options: Vec<_> = headings.flatten().collect();
        let paragraphs = passage.paragraphs.iter_mut();
        let notes = paragraphs.filter(|paragraph| paragraph.role == ParagraphRole::Note);
        for sentence in notes.flat_map(|paragraph| &mut paragraph.sentences) {
            let text = &sentence.text;
            let mut found = options
                .iter()
                .filter_map(|option| find_ignoring_case(text, &option.text));
            let Some(range) = found.next() else {
                continue;
            };
            self.report.fixes.push(format!(
                "{}: removed the subheading “{text}”, which is an option of the heading question",
                self.name
            ));
            let rest = [&text[..range.start], &text[range.end..]].concat();
            sentence.text = rest.trim_matches([' ', '-', '–', '—', ':', '.']).into();
        }
        passage
    }

    fn problem(&mut self, place: impl Display, text: impl Display) {
        self.report
            .problems
            .push(format!("{} {place}: {text}", self.name));
    }

    fn fix(&mut self, place: impl Display, text: impl Display) {
        self.report
            .fixes
            .push(format!("{} {place}: {text}", self.name));
    }

    fn add_media(&mut self, url: &str) -> Result<String> {
        let media = media_path::resolve(url)?;
        self.media.insert(media.path.clone(), media.source);
        Ok(media.path)
    }
}

const COMPLETION: &str = "fill-in-the-blank";
const SINGLE_CHOICE: &str = "single-choice";

impl Display for RawQuestion {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        write!(formatter, "question {}", self.q_number)
    }
}

/// The letter in a prompt such as "Paragraph C".
fn named_paragraph(prompt: &str) -> Option<&str> {
    static NAME: LazyLock<Regex> = LazyLock::new(|| {
        Regex::new(r"(?:Paragraph|Section)\s+([A-Z])").expect("a valid expression")
    });
    let mut labels = NAME.captures_iter(prompt).filter_map(|found| found.get(1));
    let label = labels.find(|label| {
        // "C’s" and "C.D" are words of their own.
        let rest = &prompt[label.end()..];
        let rest = rest.strip_prefix(['\'', '’', '.', ':']).unwrap_or(rest);
        !rest.starts_with(|next: char| next.is_ascii_alphanumeric() || next == '_')
    });
    label.map(|label| label.as_str())
}

fn find_ignoring_case(text: &str, wanted: &str) -> Option<Range<usize>> {
    let wanted = lowercased(wanted);
    if wanted.is_empty() {
        return None;
    }
    let count = wanted.chars().count();
    text.char_indices().find_map(|(start, _)| {
        let end = text[start..]
            .char_indices()
            .nth(count)
            .map_or(text.len(), |(length, _)| start + length);
        (lowercased(&text[start..end]) == wanted).then_some(start..end)
    })
}

/// `None` if there are no options.
fn options(raw: &Option<Vec<RawOption>>) -> Option<Vec<AnswerOption>> {
    let raw = raw.as_deref().filter(|raw| !raw.is_empty())?;
    let options = raw.iter().map(|option| AnswerOption {
        label: trimmed(&option.option_num).into(),
        text: collapse(&option.option_content),
    });
    Some(options.collect())
}

fn explanation(raw: &RawAnalysis) -> Option<Explanation> {
    let text = trimmed(&raw.content);
    if text.is_empty() {
        return None;
    }
    let labels = [&raw.labels_one, &raw.labels_two];
    let is_labelled = |word| labels.into_iter().any(|label| label.contains(word));
    let kind = if is_labelled("干扰") {
        ExplanationKind::Trap
    } else if is_labelled("句子") {
        ExplanationKind::Quote
    } else {
        ExplanationKind::Analysis
    };
    Some(Explanation {
        kind,
        text: text.into(),
    })
}

fn convert_transcript(article: &RawArticle) -> Transcript {
    let milliseconds = |seconds: f64| (seconds * 1000.0).round() as Num;
    let mut speakers = HashMap::new();
    let segments = article.segments.iter().map(|segment| {
        let id = segment.speaker.as_ref().map_or("", |speaker| &speaker.id);
        let next = speakers.len() as Num + 1;
        let speaker = *speakers.entry(id).or_insert(next);
        let mut words: HashMap<Num, Vec<TranscriptWord>> = HashMap::new();
        for word in segment
            .words
            .iter()
            .flatten()
            .filter(|word| !word.text.trim().is_empty())
        {
            words
                .entry(word.sentence)
                .or_default()
                .push(TranscriptWord {
                    text: word.text.clone(),
                    start: milliseconds(word.start),
                    end: milliseconds(word.end),
                });
        }
        let sentences = segment.sentences.iter().map(|sentence| {
            let words = words.get(&sentence.index).cloned().unwrap_or_default();
            let (first, last) = (words.first(), words.last());
            TranscriptSentence {
                index: sentence.index,
                text: collapse(&sentence.text),
                start: sentence
                    .start
                    .map(milliseconds)
                    .or(first.map(|word| word.start))
                    .unwrap_or(0),
                end: sentence
                    .end
                    .map(milliseconds)
                    .or(last.map(|word| word.end))
                    .unwrap_or(0),
                words,
            }
        });
        TranscriptSegment {
            speaker,
            sentences: sentences.collect(),
        }
    });
    Transcript {
        segments: segments.collect(),
    }
}

#[cfg(test)]
mod tests {
    use serde_json::{Value, json};

    use super::*;

    fn converted(mut part: Value, article: &Value, answers: &Value) -> ConvertedExam {
        part["articleJson"] = article.to_string().into();
        part["label"] = "Part 2".into();
        let channel = if part["audioUrl"].is_string() {
            "listening"
        } else {
            "reading"
        };
        let raw = json!({"id": "u", "channel": channel, "title": " Tea ", "parts": [part]});
        let answers = answers.as_object().unwrap().iter();
        let details = answers.map(|(id, answer)| json!({"questionId": id, "rightAnswer": answer}));
        let answers = json!({"details": details.collect::<Vec<_>>()});
        let (raw, answers) = (serde_json::from_value(raw), serde_json::from_value(answers));
        convert(&raw.unwrap(), &answers.unwrap(), None).unwrap()
    }

    fn article(paragraphs: &[&str]) -> Value {
        let segments = paragraphs.iter().enumerate();
        let segments = segments
            .map(|(index, text)| json!({"sentences": [{"sentence_index": index, "text": text}]}));
        json!({"segments": segments.collect::<Vec<_>>()})
    }

    fn question(number: Num, fields: Value) -> Value {
        let mut question =
            json!({"id": format!("q{number}"), "qNumber": number.to_string(), "analyses": []});
        question
            .as_object_mut()
            .unwrap()
            .extend(fields.as_object().unwrap().clone());
        question
    }

    #[test]
    fn answers_are_written_like_the_options() {
        let options = json!([{"optionNum": "i ", "optionContent": "One"}, {"optionNum": "v", "optionContent": null}]);
        let group = json!({
            "id": "g", "type": "map", "qRange": "Questions 1–4", "description": "", "options": options,
            "questions": [question(1, json!({})), question(2, json!({"sentenceIndex": "0-1"})), question(3, json!({"sentenceIndex": "7"})), question(4, json!({}))],
        });
        let answers = json!({"q1": "V", "q2": " i", "q3": "x"});
        let exam = converted(
            json!({"groups": [group]}),
            &article(&["One.", "Two."]),
            &answers,
        );
        let questions: Vec<_> = exam.unit.questions().collect();
        assert_eq!(questions[0].answers, ["v"]);
        assert_eq!(questions[1].answers, ["i"]);
        assert_eq!(questions[1].evidence, Some(vec![0, 1]));
        assert_eq!(exam.unit.title, "Tea");
        assert_eq!(
            exam.report.fixes,
            [" Tea  (u) question 1: answer V changed to option v"]
        );
        assert_eq!(
            exam.report.problems,
            [
                " Tea  (u) question 3: answer x is not an option",
                " Tea  (u) question 3: invalid sentence index 7",
                " Tea  (u) question 4: no answer",
            ]
        );
    }

    #[test]
    fn blanks_have_to_match_the_questions() {
        let group = |html| {
            json!({"groups": [{
                "id": "g", "type": COMPLETION, "qRange": "1–2", "description": "", "contentHtml": html,
                "questions": [question(1, json!({})), question(2, json!({}))],
            }]})
        };
        let answers = json!({"q1": "tea| green  tea |", "q2": "x"});
        let converted = |html| converted(group(html), &article(&["One."]), &answers);
        let exam = converted("<p><input placeholder='2'> or <input placeholder=1></p>");
        assert!(exam.report.problems.is_empty());
        assert_eq!(
            exam.unit.groups[0].questions[0].answers,
            ["tea", "green tea"]
        );
        let report = converted("<p><input placeholder=2></p>").report;
        assert_eq!(
            report.problems,
            [" Tea  (u) 1–2: the blanks [2] don’t match the question numbers"]
        );
        assert_eq!(converted("").report.problems, [" Tea  (u) 1–2: no blanks"]);
    }

    #[test]
    fn headings_follow_the_letter_and_are_not_given_away() {
        let paragraphs = ["A Tea is old.", "B Tea is green.", "C Tea is hot."];
        let options = json!([{"optionNum": "i", "optionContent": "A hot drink"}, {"optionNum": "ii", "optionContent": "Old times"}]);
        let heading = |number, prompt, paragraph| {
            question(
                number,
                json!({"question": prompt, "headingParagraphIndex": paragraph}),
            )
        };
        let group = json!({
            "id": "g", "type": "matching", "qRange": "1–3", "description": "", "options": options,
            "questions": [heading(1, "Paragraph C", 1), heading(2, "", 1), heading(3, "", 9)],
        });
        let html = "<p>Tea</p><p>Section 1 - OLD TIMES:</p><p>A Tea is old.</p>";
        let answers = json!({"q1": "i", "q2": "ii", "q3": "i"});
        let exam = converted(
            json!({"article": html, "groups": [group]}),
            &article(&paragraphs),
            &answers,
        );
        let positions: Vec<_> = exam
            .unit
            .questions()
            .map(|question| question.paragraph)
            .collect();
        assert_eq!(positions, [Some(3), Some(1), None]);
        let passage = exam.unit.passage.unwrap();
        assert_eq!(passage.title, "Tea");
        assert_eq!(passage.paragraphs[0].sentences[0].text, "Section 1");
        assert_eq!(
            exam.report.fixes,
            [
                " Tea  (u) question 1: heading moved to paragraph C",
                " Tea  (u): removed the subheading “Section 1 - OLD TIMES:”, which is an option of the heading question",
            ]
        );
        assert_eq!(
            exam.report.problems,
            [" Tea  (u) question 3: invalid paragraph index 9"]
        );
    }

    #[test]
    fn transcripts_count_speakers_and_milliseconds() {
        let word = |text, start, end| json!({"text": text, "start_time": start, "end_time": end, "sentence_index": 0});
        let segment = |speaker: Value, words: Value| json!({"speaker": speaker, "sentences": [{"sentence_index": 0, "text": "Hi  there"}], "words": words});
        let article = json!({"segments": [
            segment(json!({"id": "x"}), json!([word("Hi", 0.0005, 1.0014), word(" ", 1.1, 1.2), word("there", 1.5, 2.0)])),
            segment(json!({"id": "y"}), json!(null)),
            segment(json!({"id": "x"}), json!([])),
        ]});
        let audio = "https://example.com/practice/part/1/part-exam-audio/a.mp3?x=1";
        let exam = converted(
            json!({"audioUrl": audio, "groups": []}),
            &article,
            &json!({}),
        );
        assert_eq!(exam.unit.audio.as_deref(), Some("media/part/1/a.mp3"));
        assert_eq!(
            exam.media["media/part/1/a.mp3"],
            "practice/part/1/part-exam-audio/a.mp3"
        );
        let segments = exam.transcript.unwrap().segments;
        let speakers: Vec<_> = segments.iter().map(|segment| segment.speaker).collect();
        assert_eq!(speakers, [1, 2, 1]);
        let sentence = &segments[0].sentences[0];
        assert_eq!(
            (sentence.text.as_str(), sentence.start, sentence.end),
            ("Hi there", 1, 2000)
        );
        assert_eq!(sentence.words.len(), 2);
        assert_eq!((sentence.words[0].start, sentence.words[0].end), (1, 1001));
        assert_eq!(
            (segments[1].sentences[0].start, segments[1].sentences[0].end),
            (0, 0)
        );
    }

    #[test]
    fn prompts_name_a_paragraph_only_with_a_single_letter() {
        for (prompt, label) in [
            ("Paragraph C", Some("C")),
            ("<b>Section  B</b>", Some("B")),
            ("Paragraph C.", Some("C")),
            ("Paragraph C-D", Some("C")),
            ("Paragraph C段", Some("C")),
            ("Paragraph CD, Section E", Some("E")),
            ("Paragraph C’s", None),
            ("Paragraph C.D", None),
            ("Paragraph C1", None),
            ("paragraph C", None),
            ("C", None),
        ] {
            assert_eq!(named_paragraph(prompt), label, "{prompt}");
        }
    }

    #[test]
    fn texts_are_found_in_any_case() {
        let found = |text, wanted| find_ignoring_case(text, wanted).map(|range| &text[range]);
        assert_eq!(found("蜜 ÉCOLE verte", "école V"), Some("ÉCOLE v"));
        assert_eq!(found("tea", "TEA"), Some("tea"));
        assert_eq!(found("tea", "teas"), None);
        assert_eq!(found("tea", ""), None);
    }
}
