//! Runs the finished tool. The Makefile and GitHub Actions depend on its options, its output and its exit codes.

use std::ffi::OsStr;
use std::fs;
use std::path::Path;
use std::process::{Command, Output};

use ielts_core::format::PackReader;
use ielts_core::model::Subject;
use serde_json::{Value, json};

fn ieltspack(arguments: impl IntoIterator<Item = impl AsRef<OsStr>>) -> Output {
    let mut command = Command::new(env!("CARGO_BIN_EXE_ieltspack"));
    command.args(arguments).output().unwrap()
}

/// Returns what the tool printed.
fn success(arguments: impl IntoIterator<Item = impl AsRef<OsStr>>) -> String {
    let output = ieltspack(arguments);
    let error = String::from_utf8(output.stderr).unwrap();
    assert!(output.status.success() && error.is_empty(), "{error}");
    String::from_utf8(output.stdout).unwrap()
}

fn failure(arguments: impl IntoIterator<Item = impl AsRef<OsStr>>) -> String {
    let output = ieltspack(arguments);
    assert_eq!(output.status.code(), Some(1));
    assert!(output.stdout.is_empty());
    String::from_utf8(output.stderr).unwrap()
}

#[test]
fn wrong_usage_is_explained() {
    let usage = failure([""; 0]);
    assert!(usage.starts_with("Usage:\n  ieltspack build <data directory> -o <output directory>"));
    assert_eq!(failure(["unknown"]), usage);
    for (arguments, message) in [
        (&["build"][..], "Missing argument: data directory"),
        (&["build", "data"], "Missing option: -o"),
        (
            &["build", "data", "-o", "build"],
            "Missing option: --version",
        ),
        (&["sample"], "Missing argument: output file"),
        (&["info"], "Missing argument: pack"),
        (&["verify"], "Missing argument: pack"),
        (&["extract"], "Missing argument: pack"),
    ] {
        assert_eq!(failure(arguments), format!("{message}\n{usage}"));
    }
    let error = failure(["build", "data", "-o", "build", "--version", "next"]);
    assert!(error.starts_with("The version must be numbers separated by dots"));
}

#[test]
fn a_pack_can_be_checked_and_read() {
    let directory = tempfile::tempdir().unwrap();
    let pack = directory.path().join("sample.ieltspack");
    assert_eq!(
        success([OsStr::new("sample"), pack.as_ref()]),
        format!("Created {}\n", pack.display())
    );
    let length = fs::metadata(&pack).unwrap().len();
    let info = success([OsStr::new("info"), pack.as_ref()]);
    let start = format!(
        "样例题库  version 1.0  format 1.0  ielts-expert.sample\ncreated 2026-01-01T00:00:00Z, {length} bytes, 27 entries\n  catalog.json  1 entries, "
    );
    assert!(info.starts_with(&start), "{info}");
    assert!(info.contains("\n  units  7 entries, "));
    assert_eq!(
        success([OsStr::new("verify"), pack.as_ref()]),
        "Verified: 27 entries, 22 questions\n"
    );

    let extract = [OsStr::new("extract"), pack.as_ref()];
    let manifest = success(extract.into_iter().chain([OsStr::new("manifest.json")]));
    assert!(
        manifest.starts_with(r#"{"contentVersion":"1.0","counts":"#),
        "{manifest}"
    );
    let copy = directory.path().join("manifest.json");
    let output = [OsStr::new("-o"), copy.as_ref(), OsStr::new("manifest.json")];
    assert_eq!(success(extract.into_iter().chain(output)), "");
    assert_eq!(fs::read_to_string(copy).unwrap(), manifest);
    let error = failure(extract.into_iter().chain([OsStr::new("other")]));
    assert_eq!(error, "Missing from the question pack: other\n");

    // The first content is a recording.
    let mut damaged = fs::read(&pack).unwrap();
    damaged[1000] ^= 1;
    fs::write(&pack, damaged).unwrap();
    let error = failure([OsStr::new("verify"), pack.as_ref()]);
    assert_eq!(
        error,
        "The question pack failed its integrity check: media/sample/l1.wav\n"
    );
}

fn write(directory: &Path, path: &str, content: impl AsRef<[u8]>) {
    let path = directory.join(path);
    fs::create_dir_all(path.parent().unwrap()).unwrap();
    fs::write(path, content).unwrap();
}

/// Made-up content in the form of the original data.
fn write_data(directory: &Path) {
    let write_json = |path: &str, value: Value| write(directory, path, value.to_string());
    let list = |items: Value| json!({"data": {"list": items}});
    let unit = |id: &str, channel: &str, title: &str| json!({"unitId": id, "channel": channel, "title": title, "titleZh": "茶", "parts": [{"partNo": "Part 3"}]});
    write_json(
        "catalog/units_index.json",
        json!({"units": [
            unit("l", "listening", "Tea Shop"), unit("r", "reading", "Tea"), unit("m", "reading", "Tea - Recall"), unit("x", "reading", "Left out"),
        ]}),
    );
    write_json(
        "catalog/albums.json",
        list(json!([{"id": "a", "title": "Album", "channel": "reading"}])),
    );
    write_json(
        "catalog/albums/a.json",
        list(json!([{"unitId": "r", "averageAccuracy": 61.5}, {"id": "l"}])),
    );
    write_json("writing/albums.json", list(json!([])));

    let exam = |id: &str, channel: &str, fields: Value| {
        let mut part = json!({
            "label": "Part 1", "articleJson": json!({"segments": [{"sentences": [{"sentence_index": 0, "text": "Tea is hot."}]}]}).to_string(),
            "groups": [{
                "id": "g", "type": "fill-in-the-blank", "qRange": "Question 1", "description": "Write <b>ONE WORD</b>.", "contentHtml": "Tea is <input placeholder='1'>.",
                "questions": [{"id": format!("{id}1"), "qNumber": "1", "sentenceIndex": "0", "analyses": [{"content": "Tea is hot."}]}],
            }],
        });
        part.as_object_mut()
            .unwrap()
            .extend(fields.as_object().unwrap().clone());
        write_json(
            &format!("exams/{channel}/{id}.json"),
            json!({"data": {"id": id, "channel": channel, "title": "Tea", "parts": [part]}}),
        );
        write_json(
            &format!("answers/{id}.json"),
            json!({"details": [{"questionId": format!("{id}1"), "rightAnswer": "hot|warm"}]}),
        );
    };
    exam("r", "reading", json!({}));
    exam(
        "l",
        "listening",
        json!({"audioUrl": "https://example.com/practice/part/1/part-exam-audio/a.mp3?x=1"}),
    );

    write_json(
        "writing/units/w.json",
        json!({"data": {"unit": {"id": "w", "title": "Tea"}, "parts": [{
            "writingTaskType": "task1_map", "assets": [{"relKey": "practice/writing/1/image/map.png"}],
            "articleJson": json!({"segments": [{"sentences": [{"sentence_index": 0, "text": "The map shows tea."}]}]}).to_string(),
        }]}}),
    );
    write_json(
        "spelling/s.json",
        json!({"data": {"unitId": "s", "unitTitle": "Tea - Recall", "partNo": "Part 1", "items": [
            {"questionId": "s1", "number": 1, "answerWord": "tea", "acceptedAnswers": ["tea", "Tea"], "sentenceAudioUrl": "practice/sentence/1/audio/s.mp3"},
        ]}}),
    );
    write(
        directory,
        "memory_links/docs/m.txt",
        "答案句\nTea is old.\n翻译\n茶很古老。\n",
    );
    write_json(
        "guidance/guidance_audios.json",
        json!({"data": {"clips": [
            {"slotKey": "unit_intro", "relKey": "practice/listening-guidance-audio/1/audio/intro.mp3"},
            {"slotKey": "unit_outro", "relKey": "practice/listening-guidance-audio/1/audio/outro.mp3"},
        ]}}),
    );
    for source in [
        "part/1/part-exam-audio/a.mp3",
        "writing/1/image/map.png",
        "sentence/1/audio/s.mp3",
        "listening-guidance-audio/1/audio/intro.mp3",
        "listening-guidance-audio/1/audio/outro.mp3",
    ] {
        write(directory, &format!("assets/practice/{source}"), source);
    }
}

#[tokio::test]
async fn data_become_a_pack() {
    let directory = tempfile::tempdir().unwrap();
    let (data, output) = (
        directory.path().join("data"),
        directory.path().join("new/build"),
    );
    write_data(&data);
    let build = [
        OsStr::new("build"),
        data.as_ref(),
        OsStr::new("-o"),
        output.as_ref(),
    ];
    let build = build
        .into_iter()
        .chain(["--version", "2026.1.2", "--min-app", "1.2"].map(OsStr::new));
    let printed = success(build.clone());

    let pack = output.join("IELTS-Expert-2026.1.2.ieltspack");
    let length = fs::metadata(&pack).unwrap().len();
    let start = format!(
        "Created {}\nlistening 1 · reading 1 · writing 1 · spelling 1 · recall 1 · questions 2 · media 5\nentries 13 · {length} bytes · tail ",
        pack.display()
    );
    assert!(printed.starts_with(&start), "{printed}");
    assert!(
        printed.ends_with(" bytes\nfixed 0 · skipped 1 · unknown tags [] · unknown entities []\n"),
        "{printed}"
    );
    let release = fs::read_to_string(output.join("latest.json")).unwrap();
    assert_eq!(
        release,
        format!(
            "{{\n  \"file\" : \"IELTS-Expert-2026.1.2.ieltspack\",\n  \"minimumAppVersion\" : \"1.2\",\n  \"packID\" : \"ielts-expert.main\",\n  \"size\" : {length},\n  \"version\" : \"2026.1.2\"\n}}"
        )
    );
    let report: Value =
        serde_json::from_slice(&fs::read(output.join("import-report.json")).unwrap()).unwrap();
    assert_eq!(
        report,
        json!({"problems": [], "fixes": [], "skipped": ["Left out (x)"], "unknownTags": [], "unknownEntities": []})
    );
    assert_eq!(
        success([OsStr::new("verify"), pack.as_ref()]),
        "Verified: 13 entries, 2 questions\n"
    );

    let reader = PackReader::open_file(&pack).await.unwrap();
    assert_eq!(reader.manifest().pack_id, "ielts-expert.main");
    let catalog = reader.catalog().await.unwrap();
    let exams: Vec<_> = catalog
        .exams
        .iter()
        .map(|exam| (exam.id.as_str(), exam.average_accuracy))
        .collect();
    // In the order of the collections
    assert_eq!(exams, [("r", Some(61.5)), ("l", None)]);
    assert_eq!(catalog.exams[1].media, ["media/part/1/a.mp3"]);
    assert_eq!(
        catalog.intro_audio.as_deref(),
        Some("media/guidance/1/intro.mp3")
    );
    assert_eq!(
        reader.data("media/writing/1/map.png").await.unwrap(),
        b"writing/1/image/map.png"
    );
    let recall = &catalog.recall[0];
    assert_eq!(
        (recall.subject, recall.title.as_str(), recall.part),
        (Subject::Reading, "Tea", Some(3))
    );
    assert_eq!(
        reader.spelling("s").await.unwrap().items[0].answers,
        ["tea", "Tea"]
    );

    // Building again changes nothing but the date.
    let first = fs::read(&pack).unwrap();
    success(build.clone());
    let second = PackReader::open_file(&pack).await.unwrap();
    for (old, new) in reader
        .index()
        .entries()
        .iter()
        .zip(second.index().entries())
    {
        assert!(
            old == new || old.path == "manifest.json",
            "{} changed",
            old.path
        );
    }
    assert_eq!(fs::metadata(&pack).unwrap().len(), first.len() as u64);

    // No pack is written while there are problems.
    fs::remove_file(&pack).unwrap();
    write(&data, "answers/r.json", r#"{"details": []}"#);
    let error = failure(build);
    assert_eq!(
        error,
        "Found 1 problems, no pack was written:\nTea (r) question 1: no answer\n"
    );
    assert!(!pack.exists());
    let report: Value =
        serde_json::from_slice(&fs::read(output.join("import-report.json")).unwrap()).unwrap();
    assert_eq!(report["problems"], json!(["Tea (r) question 1: no answer"]));
}
