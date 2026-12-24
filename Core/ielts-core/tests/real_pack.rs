//! Reads everything in a real question pack. Packs never go to the repository or to GitHub Actions, so run this on your own computer:
//!
//! `PACK_PATH=<pack> cargo test -p ielts-core --test real_pack -- --ignored --nocapture`

use std::collections::HashMap;
use std::fs::File;
use std::io::Read;

use ielts_core::PackError;
use ielts_core::format::{PackEntryKind, PackReader, PackWriter, path};
use ielts_core::grading::grade;
use ielts_core::model::{
    Catalog, ExamUnit, PackManifest, RecallDocument, SpellingSet, Subject, Transcript, WritingTask,
    json,
};
use ielts_core::practice::AudioFormat;
use serde::Serialize;
use serde::de::DeserializeOwned;

fn pack() -> std::path::PathBuf {
    std::env::var_os("PACK_PATH")
        .expect("PACK_PATH isn't set")
        .into()
}

async fn open() -> PackReader {
    PackReader::open_file(pack()).await.unwrap()
}

async fn copy<T>(reader: &PackReader, path: &str) -> Result<Vec<u8>, PackError>
where
    T: DeserializeOwned + Serialize + Send + 'static,
{
    Ok(json::write(&reader.decode::<T>(path).await?))
}

/// Writing what was read has to give the same bytes, or a field was lost or misunderstood.
#[tokio::test]
#[ignore = "needs a real question pack"]
async fn every_document_is_written_as_it_was_read() {
    let reader = open().await;
    let mut count = 0;
    for entry in reader.index().entries() {
        if entry.kind != PackEntryKind::Json {
            continue;
        }
        let name = entry.path.as_str();
        let folder = name.split_once('/').map_or(name, |(folder, _)| folder);
        let copy = match folder {
            path::MANIFEST => copy::<PackManifest>(&reader, name).await,
            path::CATALOG => copy::<Catalog>(&reader, name).await,
            "units" => copy::<ExamUnit>(&reader, name).await,
            "transcripts" => copy::<Transcript>(&reader, name).await,
            "writing" => copy::<WritingTask>(&reader, name).await,
            "spelling" => copy::<SpellingSet>(&reader, name).await,
            "recall" => copy::<RecallDocument>(&reader, name).await,
            _ => panic!("unknown document {name}"),
        };
        assert!(
            copy.unwrap() == reader.data(name).await.unwrap(),
            "{name} changed"
        );
        count += 1;
    }
    println!("{count} documents");
    assert!(count > 1);
}

#[tokio::test]
#[ignore = "needs a real question pack"]
async fn accepted_answers_get_full_marks() {
    let reader = open().await;
    let mut questions = 0;
    for summary in reader.catalog().await.unwrap().exams {
        let unit = reader.exam(&summary.id).await.unwrap();
        assert_eq!(unit.questions().count() as isize, summary.question_count);
        let pick = |choose: fn(&[String]) -> Option<String>| {
            let answers = unit.questions();
            let answers = answers.map(|question| (question.number, choose(&question.answers)));
            answers
                .map(|(number, answer)| (number, answer.unwrap()))
                .collect::<HashMap<_, _>>()
        };
        for responses in [
            pick(|answers| answers.first().cloned()),
            pick(|answers| answers.last().map(|answer| answer.to_uppercase() + " ")),
        ] {
            let grade = grade(&unit.groups, &responses);
            assert_eq!(grade.correct(), grade.total(), "{}", unit.id);
        }
        questions += summary.question_count;
    }
    println!("{questions} questions");
    assert_eq!(reader.manifest().counts.questions, questions);
}

#[tokio::test]
#[ignore = "needs a real question pack"]
async fn every_sound_has_a_duration() {
    let reader = open().await;
    let mut durations = HashMap::new();
    for entry in reader.index().entries() {
        if entry.kind == PackEntryKind::Audio {
            let data = reader.data(&entry.path).await.unwrap();
            let format = AudioFormat::read(&data);
            let duration = format.map_or(0.0, |format| format.duration);
            assert!(duration > 0.1, "{}", entry.path);
            durations.insert(entry.path.as_str(), duration);
        }
    }
    // The transcript ends with the recording.
    for exam in reader.catalog().await.unwrap().exams {
        if exam.subject != Subject::Listening {
            continue;
        }
        let audio = reader.exam(&exam.id).await.unwrap().audio.unwrap();
        let transcript = reader.transcript(&exam.id).await.unwrap();
        let end = transcript.sentences().map(|sentence| sentence.end).max();
        let (end, duration) = (end.unwrap() as f64 / 1000.0, durations[audio.as_str()]);
        assert!(
            duration > end - 1.0,
            "{} ends at {end}, but the sound at {duration}",
            exam.id
        );
    }
    println!("{} sounds", durations.len());
}

/// This needs as much space in the temporary folder as the pack.
#[tokio::test]
#[ignore = "needs a real question pack"]
async fn writing_all_entries_again_gives_the_same_pack() {
    let reader = open().await;
    let directory = tempfile::tempdir().unwrap();
    let copy = directory.path().join("copy.ieltspack");
    let mut writer = PackWriter::new(&copy).unwrap();
    let mut entries: Vec<_> = reader.index().entries().iter().collect();
    entries.sort_by_key(|entry| (entry.offset, entry.length));
    for entry in entries {
        if entry.offset >= reader.header().tail_offset {
            writer.begin_tail();
        }
        let data = reader.data(&entry.path).await.unwrap();
        writer.add(&data, &entry.path, entry.kind).unwrap();
    }
    assert_eq!(writer.finish().unwrap(), *reader.header());

    let (mut original, mut copy) = (File::open(pack()).unwrap(), File::open(copy).unwrap());
    let (mut expected, mut actual) = (vec![0; 1 << 20], vec![0; 1 << 20]);
    let mut rest = reader.header().file_length as usize;
    while rest > 0 {
        let count = rest.min(expected.len());
        original.read_exact(&mut expected[..count]).unwrap();
        copy.read_exact(&mut actual[..count]).unwrap();
        assert!(
            expected[..count] == actual[..count],
            "{rest} bytes before the end"
        );
        rest -= count;
    }
}
