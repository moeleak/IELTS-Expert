//! Reads the whole `data/` directory into content that can be written to a pack.

mod exam_converter;
mod html_converter;
mod html_parser;
mod import_report;
pub mod media_path;
mod passage_builder;
mod raw_data;
mod recall_parser;
mod text;

use std::collections::{BTreeMap, HashMap, HashSet};
use std::fs;
use std::path::{Path, PathBuf};

use anyhow::{Context, Result, bail};
use ielts_core::model::{
    Album, Catalog, ExamUnit, RecallDocument, SpellingItem, SpellingSet, Subject, Transcript,
    WritingCategory, WritingTask,
};
use rayon::prelude::*;
use serde::de::DeserializeOwned;

use self::exam_converter::ConvertedExam;
pub use self::import_report::ImportReport;
use self::raw_data::{
    RawAlbum, RawAlbumUnit, RawAnswers, RawArticle, RawExam, RawGuidance, RawIndex, RawIndexUnit,
    RawList, RawResponse, RawSpelling, RawWriting,
};
use self::text::{collapse, last_number, trimmed};
use crate::summary;

pub struct Importer {
    root: PathBuf,
}

/// Everything for a pack, in the order in which it is written and listed.
pub struct ImportedContent {
    pub exams: Vec<ExamUnit>,
    /// Keyed by the id of the exam.
    pub transcripts: BTreeMap<String, Transcript>,
    pub writing: Vec<WritingTask>,
    pub spelling: Vec<SpellingSet>,
    pub recall: Vec<RecallDocument>,
    pub catalog: Catalog,
    /// Path inside the pack → path under `data/assets`.
    pub media: BTreeMap<String, String>,
    pub report: ImportReport,
}

impl Importer {
    pub fn new(root: impl Into<PathBuf>) -> Self {
        Self { root: root.into() }
    }

    pub fn run(&self) -> Result<ImportedContent> {
        let index: RawIndex = self.load("catalog/units_index.json")?;
        let mut units = HashMap::new();
        for unit in &index.units {
            units.entry(unit.unit_id.as_str()).or_insert(unit);
        }
        let mut report = ImportReport::default();
        let mut media = BTreeMap::new();

        let Albums { albums, accuracy } = self.albums()?;
        let mut rank = HashMap::new();
        for id in albums.iter().flat_map(|album| &album.unit_ids) {
            let next = rank.len();
            rank.entry(id.as_str()).or_insert(next);
        }
        // Units outside of all collections come last.
        let order = |id: &str| (rank.get(id).copied().unwrap_or(usize::MAX), id.to_owned());

        let mut exams = Vec::new();
        let mut transcripts = BTreeMap::new();
        for exam in self.exams(&units)? {
            report.merge(exam.report);
            for (path, source) in exam.media {
                media.entry(path).or_insert(source);
            }
            transcripts.extend(
                exam.transcript
                    .map(|transcript| (exam.unit.id.clone(), transcript)),
            );
            exams.push(exam.unit);
        }
        exams.sort_by_cached_key(|unit| order(&unit.id));
        let mut writing = self.writing(&mut media)?;
        writing.sort_by_cached_key(|task| order(&task.id));
        let spelling = self.spelling(&mut media)?;
        let recall = self.recall(&units, &mut report)?;
        let guidance = self.guidance(&mut media)?;

        // Units in the catalog that aren't included
        let exam_ids = exams.iter().map(|unit| &unit.id);
        let drill_ids = spelling
            .iter()
            .map(|set| &set.id)
            .chain(recall.iter().map(|document| &document.id));
        let mut known: HashSet<_> = exam_ids.chain(drill_ids).collect();
        for unit in index
            .units
            .iter()
            .filter(|unit| !known.contains(&unit.unit_id))
        {
            report
                .skipped
                .push(format!("{} ({})", unit.title, unit.unit_id));
        }
        known.extend(writing.iter().map(|task| &task.id));
        for album in &albums {
            if album.unit_ids.iter().any(|id| !known.contains(id)) {
                report.problems.push(format!(
                    "Collection {} refers to a unit that doesn’t exist",
                    album.title
                ));
            }
        }

        let catalog = Catalog {
            exams: exams
                .iter()
                .map(|unit| summary::exam(unit, accuracy.get(&unit.id).copied().flatten()))
                .collect(),
            writing: writing.iter().map(summary::writing).collect(),
            spelling: spelling.iter().map(summary::spelling).collect(),
            recall: recall.iter().map(summary::recall).collect(),
            albums,
            intro_audio: guidance.get("unit_intro").cloned(),
            outro_audio: guidance.get("unit_outro").cloned(),
        };
        Ok(ImportedContent {
            exams,
            transcripts,
            writing,
            spelling,
            recall,
            catalog,
            media,
            report,
        })
    }

    fn albums(&self) -> Result<Albums> {
        let mut result = Albums::default();
        let lists: RawResponse<RawList<RawAlbum>> = self.load("catalog/albums.json")?;
        for raw in lists.data.list {
            let units = self.album_units("catalog", &raw)?;
            let Some(subject) = raw.channel.as_deref().and_then(subject) else {
                bail!("collection {} has an unknown subject", raw.title);
            };
            for unit in &units {
                let id = unit.id().cloned();
                result
                    .accuracy
                    .extend(id.map(|id| (id, unit.average_accuracy)));
            }
            result.albums.push(album(raw, subject, &units));
        }
        let lists: RawResponse<RawList<RawAlbum>> = self.load("writing/albums.json")?;
        for raw in lists.data.list {
            let units = self.album_units("writing", &raw)?;
            result.albums.push(album(raw, Subject::Writing, &units));
        }
        Ok(result)
    }

    fn album_units(&self, folder: &str, album: &RawAlbum) -> Result<Vec<RawAlbumUnit>> {
        let path = format!("{folder}/albums/{}.json", album.id);
        let units: RawResponse<RawList<RawAlbumUnit>> = self.load(&path)?;
        Ok(units.data.list)
    }

    /// Listening and reading, sorted by id.
    fn exams(&self, units: &HashMap<&str, &RawIndexUnit>) -> Result<Vec<ConvertedExam>> {
        let mut files = self.files("exams/listening", "json")?;
        files.extend(self.files("exams/reading", "json")?);
        let mut exams = in_parallel(&files, |file| {
            let raw: RawResponse<RawExam> = self.load(file)?;
            let raw = raw.data;
            let answers: RawAnswers = self.load(&format!("answers/{}.json", raw.id))?;
            let title_zh = units
                .get(raw.id.as_str())
                .and_then(|unit| unit.title_zh.clone());
            exam_converter::convert(&raw, &answers, title_zh)
        })?;
        exams.sort_by(|a, b| a.unit.id.cmp(&b.unit.id));
        Ok(exams)
    }

    fn writing(&self, media: &mut BTreeMap<String, String>) -> Result<Vec<WritingTask>> {
        let tasks = in_parallel(&self.files("writing/units", "json")?, |file| {
            let raw: RawResponse<RawWriting> = self.load(file)?;
            writing_task(&raw.data)
        })?;
        let tasks = tasks.into_iter().map(|(task, image)| {
            media.extend(image.map(|image| (image.path, image.source)));
            task
        });
        Ok(tasks.collect())
    }

    fn spelling(&self, media: &mut BTreeMap<String, String>) -> Result<Vec<SpellingSet>> {
        let mut audio = |url: &str| -> Result<_> {
            if url.is_empty() {
                return Ok(None);
            }
            let audio = media_path::resolve(url)?;
            media.insert(audio.path.clone(), audio.source);
            Ok(Some(audio.path))
        };
        let mut sets = Vec::new();
        for file in self.files("spelling", "json")? {
            let raw: RawResponse<RawSpelling> = self.load(&file)?;
            let raw = raw.data;
            let items = raw.items.into_iter().map(|item| {
                let mut answers = vec![item.answer_word];
                answers.extend(item.accepted_answers.unwrap_or_default());
                Ok(SpellingItem {
                    id: item.question_id,
                    number: item.number,
                    prefix: item.prompt_prefix,
                    suffix: item.prompt_suffix,
                    answers: without_duplicates(answers),
                    meaning: item.answer_gloss_zh,
                    translation: item.translation_zh,
                    word_audio: audio(&item.answer_audio_url)?,
                    sentence_audio: audio(&item.sentence_audio_url)?,
                })
            });
            sets.push(SpellingSet {
                items: items.collect::<Result<_>>()?,
                id: raw.unit_id,
                title: without_recall_suffix(&raw.unit_title).into(),
                title_zh: raw.unit_title_zh,
                part: raw.part_no.as_deref().and_then(last_number),
            });
        }
        sets.sort_by_cached_key(|set| (set.part.unwrap_or(0), set.title.clone(), set.id.clone()));
        Ok(sets)
    }

    fn recall(
        &self,
        units: &HashMap<&str, &RawIndexUnit>,
        report: &mut ImportReport,
    ) -> Result<Vec<RecallDocument>> {
        let mut documents = Vec::new();
        for file in self.files("memory_links/docs", "txt")? {
            let id = Path::new(&file)
                .file_stem()
                .unwrap_or_default()
                .to_string_lossy();
            let unit = units.get(id.as_ref());
            let Some((unit, subject)) = unit.and_then(|unit| Some((unit, subject(&unit.channel)?)))
            else {
                bail!("recall document {id} is not in the catalog");
            };
            let text = fs::read_to_string(self.root.join(&file))
                .with_context(|| format!("can’t read {file}"))?;
            let sections = recall_parser::parse(&text);
            if sections.is_empty() {
                report
                    .problems
                    .push(format!("recall document {} ({id}): no content", unit.title));
            }
            let part = unit.parts.first().and_then(|part| part.part_no.as_deref());
            documents.push(RecallDocument {
                id: id.into(),
                subject,
                title: without_recall_suffix(&unit.title).into(),
                title_zh: unit.title_zh.clone(),
                part: part.and_then(last_number),
                sections,
            });
        }
        documents.sort_by_cached_key(|document| {
            let part = document.part.unwrap_or(0);
            (
                document.subject,
                part,
                document.title.clone(),
                document.id.clone(),
            )
        });
        Ok(documents)
    }

    /// The opening and closing audio of mock exams.
    fn guidance(&self, media: &mut BTreeMap<String, String>) -> Result<HashMap<String, String>> {
        let guidance: RawResponse<RawGuidance> = self.load("guidance/guidance_audios.json")?;
        let mut paths = HashMap::new();
        for clip in guidance.data.clips {
            let audio = media_path::resolve(&clip.rel_key)?;
            media.insert(audio.path.clone(), audio.source);
            paths.insert(clip.slot_key, audio.path);
        }
        Ok(paths)
    }

    fn load<T: DeserializeOwned>(&self, path: &str) -> Result<T> {
        let read =
            || Ok::<_, anyhow::Error>(serde_json::from_slice(&fs::read(self.root.join(path))?)?);
        read().with_context(|| format!("can’t read {path}"))
    }

    /// The files of a folder with this extension, sorted by name. The paths start at the root.
    fn files(&self, folder: &str, extension: &str) -> Result<Vec<String>> {
        let context = || format!("can’t read {folder}");
        let mut files = Vec::new();
        for entry in fs::read_dir(self.root.join(folder)).with_context(context)? {
            let name = entry.with_context(context)?.file_name();
            if Path::new(&name)
                .extension()
                .is_some_and(|found| found == extension)
            {
                files.push(format!("{folder}/{}", name.to_string_lossy()));
            }
        }
        files.sort_unstable();
        Ok(files)
    }
}

#[derive(Default)]
struct Albums {
    albums: Vec<Album>,
    /// Keyed by the id of the unit.
    accuracy: HashMap<String, Option<f64>>,
}

/// Uses all processor cores. The results, and the error if there are several, are the same in every run.
fn in_parallel<T: Send>(
    files: &[String],
    convert: impl Fn(&String) -> Result<T> + Send + Sync,
) -> Result<Vec<T>> {
    let results: Vec<_> = files.par_iter().map(convert).collect();
    results.into_iter().collect()
}

fn subject(channel: &str) -> Option<Subject> {
    match channel {
        "listening" => Some(Subject::Listening),
        "reading" => Some(Subject::Reading),
        "writing" => Some(Subject::Writing),
        _ => None,
    }
}

fn album(raw: RawAlbum, subject: Subject, units: &[RawAlbumUnit]) -> Album {
    Album {
        id: raw.id,
        title: raw.title,
        subject,
        unit_ids: units.iter().filter_map(RawAlbumUnit::id).cloned().collect(),
    }
}

/// Returns the task and the source of its image.
fn writing_task(raw: &RawWriting) -> Result<(WritingTask, Option<media_path::MediaPath>)> {
    let title = &raw.unit.title;
    let [part] = raw.parts.as_slice() else {
        bail!("writing task {title} has an unexpected structure");
    };
    let (task, category) = match part.writing_task_type.as_str() {
        "task1_data_chart" => (1, WritingCategory::DataChart),
        "task1_map" => (1, WritingCategory::Map),
        "task1_process" => (1, WritingCategory::Process),
        "task1_diagram" => (1, WritingCategory::Diagram),
        "task2_opinion" => (2, WritingCategory::Opinion),
        "task2_discussion" => (2, WritingCategory::Discussion),
        "task2_report" => (2, WritingCategory::Report),
        "task2_mixed" => (2, WritingCategory::Mixed),
        "task2_comparison" => (2, WritingCategory::Comparison),
        "task2_advantage_disadvantage" => (2, WritingCategory::AdvantageDisadvantage),
        kind => bail!("unknown writing type {kind}"),
    };
    let article: RawArticle = serde_json::from_str(&part.article_json)
        .with_context(|| format!("can’t read the prompt of {title}"))?;
    let image = part.assets.iter().flatten().next();
    let image = image
        .map(|image| media_path::resolve(&image.rel_key))
        .transpose()?;
    if task == 1 && image.is_none() {
        bail!("Task 1 {title} has no image");
    }
    let prompt = article
        .segments
        .iter()
        .map(|segment| collapse(&segment.text()));
    let task = WritingTask {
        id: raw.unit.id.clone(),
        title: title.clone(),
        title_zh: raw.unit.title_zh.clone(),
        task,
        category,
        topic: part.writing_topic_type.clone(),
        prompt: prompt.filter(|paragraph| !paragraph.is_empty()).collect(),
        image: image.as_ref().map(|image| image.path.clone()),
    };
    Ok((task, image))
}

/// "Film - Recall" → "Film"
fn without_recall_suffix(title: &str) -> &str {
    let name = title.trim_end().strip_suffix("Recall");
    let name = name.and_then(|name| name.trim_end().strip_suffix('-'));
    trimmed(name.unwrap_or(title))
}

/// Keeps the order of first appearance.
fn without_duplicates(texts: Vec<String>) -> Vec<String> {
    let mut seen = HashSet::new();
    texts
        .into_iter()
        .filter(|text| seen.insert(text.clone()))
        .collect()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn duplicates_are_removed_in_order() {
        let texts = ["France", "the France", "France"].map(String::from);
        assert_eq!(without_duplicates(texts.into()), ["France", "the France"]);
    }

    #[test]
    fn titles_lose_the_recall_suffix() {
        for (title, expected) in [
            ("Film - Recall", "Film"),
            ("Film -Recall ", "Film"),
            (" Film ", "Film"),
            ("Film Recall", "Film Recall"),
            ("Film - Recall 2", "Film - Recall 2"),
        ] {
            assert_eq!(without_recall_suffix(title), expected);
        }
    }

    #[test]
    fn the_first_error_is_reported_in_every_run() {
        let files: Vec<_> = (0..1000).map(|number| number.to_string()).collect();
        let convert = |file: &String| {
            let number: usize = file.parse()?;
            anyhow::ensure!(number % 300 != 299, "{number}");
            Ok(number)
        };
        assert_eq!(
            in_parallel(&files[..299], convert).unwrap(),
            Vec::from_iter(0..299)
        );
        let error = in_parallel(&files, convert).unwrap_err();
        assert_eq!(error.to_string(), "299");
    }
}
