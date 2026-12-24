use std::collections::{BTreeMap, HashMap, HashSet};
use std::io::{self, Write};
use std::thread;

use anyhow::{Context, Result, bail};
use ielts_core::format::{PackHeader, PackReader, path};
use ielts_core::grading::grade;
use ielts_core::model::{Catalog, ExamUnit, Subject};
use ielts_core::{Num, PackError};
use tokio::task::JoinSet;

use crate::arguments::Arguments;

pub async fn info(mut arguments: Arguments) -> Result<()> {
    let reader = PackReader::open_file(arguments.required("pack")?).await?;
    let (header, manifest) = (reader.header(), reader.manifest());
    println!(
        "{}  version {}  format {}.{}  {}",
        manifest.title,
        manifest.content_version,
        PackHeader::CURRENT_MAJOR,
        header.minor,
        manifest.pack_id
    );
    let entries = reader.index().entries();
    println!(
        "created {}, {} bytes, {} entries",
        manifest.created_at,
        header.file_length,
        entries.len()
    );
    let mut folders: BTreeMap<_, (usize, u64)> = BTreeMap::new();
    for entry in entries {
        let folder = entry.path.split('/').next().unwrap_or_default();
        let (count, length) = folders.entry(folder).or_default();
        *count += 1;
        *length += entry.length;
    }
    for (name, (count, length)) in folders {
        println!("  {name}  {count} entries, {length} bytes");
    }
    Ok(())
}

pub async fn extract(mut arguments: Arguments) -> Result<()> {
    let reader = PackReader::open_file(arguments.required("pack")?).await?;
    let data = reader
        .data(&arguments.required("path in the pack")?)
        .await?;
    match arguments.option("-o") {
        Some(output) => {
            std::fs::write(output, data).with_context(|| format!("can’t write {output}"))?;
        }
        None => io::stdout().write_all(&data)?,
    }
    Ok(())
}

/// Checks the CRC of every entry, decodes all JSON and verifies references.
pub async fn verify(mut arguments: Arguments) -> Result<()> {
    let reader = PackReader::open_file(arguments.required("pack")?).await?;
    check_content(&reader).await?;

    let mut references = References::new(&reader);
    let questions = references.check(&reader.catalog().await?).await?;
    let problems = references.problems;
    if !problems.is_empty() {
        let count = problems.len();
        let first = &problems[..count.min(30)];
        bail!(
            "Verification failed with {count} problems:\n{}",
            first.join("\n")
        );
    }
    let count = reader.index().entries().len();
    println!("Verified: {count} entries, {questions} questions");
    Ok(())
}

async fn check_content(reader: &PackReader) -> Result<()> {
    let workers = thread::available_parallelism().map_or(2, |count| count.get().max(2));
    let mut tasks = JoinSet::new();
    for worker in 0..workers {
        let reader = reader.clone();
        tasks.spawn(async move {
            let entries = reader.index().entries().iter();
            for entry in entries.skip(worker).step_by(workers) {
                reader.data(&entry.path).await?;
            }
            Ok::<_, PackError>(())
        });
    }
    while let Some(result) = tasks.join_next().await {
        result??;
    }
    Ok(())
}

struct References<'a> {
    reader: &'a PackReader,
    used: HashSet<String>,
    problems: Vec<String>,
}

impl<'a> References<'a> {
    fn new(reader: &'a PackReader) -> Self {
        let used = [path::MANIFEST, path::CATALOG].map(String::from);
        Self {
            reader,
            used: used.into(),
            problems: Vec::new(),
        }
    }

    fn add(&mut self, path: impl Into<String>, owner: &str) {
        let path = path.into();
        if self.reader.index().get(&path).is_none() {
            self.report(format!("{owner} refers to {path}, which doesn’t exist"));
        }
        self.used.insert(path);
    }

    fn report(&mut self, problem: String) {
        self.problems.push(problem);
    }

    fn add_all<'b>(&mut self, paths: impl IntoIterator<Item = &'b String>, owner: &str) {
        for path in paths {
            self.add(path, owner);
        }
    }

    /// Returns the number of questions.
    async fn check(&mut self, catalog: &Catalog) -> Result<Num> {
        let reader = self.reader;
        self.add_all(&catalog.intro_audio, "the catalog");
        self.add_all(&catalog.outro_audio, "the catalog");
        let mut questions = 0;
        for summary in &catalog.exams {
            let unit = reader.exam(&summary.id).await?;
            self.add(path::exam(&unit.id), "the catalog");
            self.add_all(&summary.media, &unit.title);
            questions += unit.questions().count() as Num;
            self.check_exam(&unit).await?;
        }
        for summary in &catalog.writing {
            self.add(path::writing(&summary.id), "the catalog");
            let task = reader.writing(&summary.id).await?;
            self.add_all(&task.image, &summary.title);
        }
        for summary in &catalog.spelling {
            self.add(path::spelling(&summary.id), "the catalog");
            for item in reader.spelling(&summary.id).await?.items {
                self.add_all(&item.word_audio, &summary.title);
                self.add_all(&item.sentence_audio, &summary.title);
            }
        }
        for summary in &catalog.recall {
            self.add(path::recall(&summary.id), "the catalog");
            reader.recall(&summary.id).await?;
        }
        let exams = catalog.exams.iter().map(|exam| &exam.id);
        let known: HashSet<_> = exams
            .chain(catalog.writing.iter().map(|task| &task.id))
            .collect();
        for album in &catalog.albums {
            if album.unit_ids.iter().any(|id| !known.contains(id)) {
                self.report(format!(
                    "Collection {} refers to a unit that doesn’t exist",
                    album.title
                ));
            }
        }
        for entry in reader.index().entries() {
            if !self.used.contains(&entry.path) {
                self.report(format!("Nothing refers to {}", entry.path));
            }
        }
        if questions != reader.manifest().counts.questions {
            self.report(format!(
                "The manifest doesn’t match the {questions} questions"
            ));
        }
        Ok(questions)
    }

    async fn check_exam(&mut self, unit: &ExamUnit) -> Result<()> {
        let title = &unit.title;
        self.add_all(&unit.audio, title);
        for image in unit.groups.iter().filter_map(|group| group.image()) {
            self.add(image, title);
        }
        let paragraphs = unit
            .passage
            .as_ref()
            .map_or(&[][..], |passage| &passage.paragraphs);
        let sentences: HashSet<Num> = if unit.subject == Subject::Listening {
            self.add(path::transcript(&unit.id), title);
            let transcript = self.reader.transcript(&unit.id).await?;
            transcript
                .sentences()
                .map(|sentence| sentence.index)
                .collect()
        } else {
            let sentences = paragraphs.iter().flat_map(|paragraph| &paragraph.sentences);
            sentences.filter_map(|sentence| sentence.index).collect()
        };
        for question in unit.questions() {
            let number = question.number;
            if question.answers.is_empty() {
                self.report(format!("{title} question {number} has no answer"));
            }
            if let Some(range) = question.evidence_range()
                && !(sentences.contains(&range.first) && sentences.contains(&range.last))
            {
                self.report(format!(
                    "{title} question {number} has an invalid evidence position"
                ));
            }
            if let Some(paragraph) = question.paragraph
                && !(0..paragraphs.len() as Num).contains(&paragraph)
            {
                self.report(format!(
                    "{title} question {number} has an invalid paragraph position"
                ));
            }
        }
        // Grading the correct answers must give full marks.
        let key = unit.questions().map(|question| {
            (
                question.number,
                question.answers.first().cloned().unwrap_or_default(),
            )
        });
        let correct = grade(&unit.groups, &HashMap::from_iter(key)).correct();
        let count = unit.questions().count() as Num;
        if correct != count {
            self.report(format!(
                "{title}: the correct answers only score {correct}/{count}"
            ));
        }
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use ielts_core::format::PackWriter;
    use ielts_core::model::json;
    use serde_json::{Value, json};

    use super::*;
    use crate::commands::sample;

    #[tokio::test]
    async fn every_kind_of_problem_is_found() {
        let directory = tempfile::tempdir().unwrap();
        let (sample, copy) = (
            directory.path().join("sample"),
            directory.path().join("copy"),
        );
        sample::write(&sample).unwrap();
        let reader = PackReader::open_file(&sample).await.unwrap();
        let mut writer = PackWriter::new(&copy).unwrap();
        for entry in reader.index().entries() {
            let mut data = reader.data(&entry.path).await.unwrap();
            let mut change = |change: &dyn Fn(&mut Value)| {
                let mut document = serde_json::from_slice(&data).unwrap();
                change(&mut document);
                data = json::write(&document);
            };
            match entry.path.as_str() {
                "media/sample/s2.wav" => continue,
                "catalog.json" => change(&|catalog| {
                    catalog["introAudio"] = json!("media/sample/other.wav");
                    catalog["albums"][0]["unitIDs"][0] = json!("other");
                }),
                "manifest.json" => change(&|manifest| manifest["counts"]["questions"] = json!(1)),
                "units/sample-r2.json" => change(&|unit| {
                    let questions = &mut unit["groups"][0]["questions"];
                    questions[0]["answers"] = json!([]);
                    questions[1]["evidence"] = json!([2, 99]);
                    questions[2]["paragraph"] = json!(4);
                }),
                _ => {}
            }
            writer.add(&data, &entry.path, entry.kind).unwrap();
        }
        writer.finish().unwrap();

        let verify = |pack: &std::path::Path| verify(Arguments::new([pack.display().to_string()]));
        verify(&sample).await.unwrap();
        let error = verify(&copy).await.unwrap_err().to_string();
        assert_eq!(
            error.lines().collect::<Vec<_>>(),
            [
                "Verification failed with 9 problems:",
                "the catalog refers to media/sample/other.wav, which doesn’t exist",
                "City Hives question 14 has no answer",
                "City Hives question 15 has an invalid evidence position",
                "City Hives question 16 has an invalid paragraph position",
                "City Hives: the correct answers only score 3/4",
                "Museum Words refers to media/sample/s2.wav, which doesn’t exist",
                "Collection 样例听力 refers to a unit that doesn’t exist",
                "Nothing refers to media/sample/intro.wav",
                "The manifest doesn’t match the 22 questions",
            ]
        );
    }
}
