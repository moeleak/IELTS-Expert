use std::collections::BTreeSet;
use std::fs;
use std::path::PathBuf;
use std::time::SystemTime;

use anyhow::{Context, Result, bail};
use ielts_core::Num;
use ielts_core::format::{PackEntryKind, PackWriter, path};
use ielts_core::model::{ExamUnit, PackCounts, PackManifest, Subject, json};
use ielts_core::source::files::write_atomically;
use ielts_core::update::{PackRelease, SemanticVersion};
use serde::Serialize;

use crate::arguments::Arguments;
use crate::importer::{Importer, media_path};

const PACK_ID: &str = "ielts-expert.main";

pub fn run(mut arguments: Arguments) -> Result<()> {
    let build = Build {
        data: arguments.required("data directory")?.into(),
        output: arguments.required_option("-o")?.into(),
        version: arguments.required_option("--version")?.into(),
        minimum_app_version: arguments.option("--min-app").unwrap_or("1.0.0").into(),
        created_at: humantime::format_rfc3339_seconds(SystemTime::now()).to_string(),
    };
    build.run()
}

struct Build {
    data: PathBuf,
    output: PathBuf,
    version: String,
    minimum_app_version: String,
    created_at: String,
}

impl Build {
    fn run(self) -> Result<()> {
        if self.version.parse::<SemanticVersion>().is_err() {
            bail!("The version must be numbers separated by dots, such as 2026.12.22");
        }
        fs::create_dir_all(&self.output)
            .with_context(|| format!("can’t create {}", self.output.display()))?;

        let content = Importer::new(&self.data).run()?;
        let report = &content.report;
        self.write_json("import-report.json", report)?;
        if !report.problems.is_empty() {
            let count = report.problems.len();
            let first = &report.problems[..count.min(20)];
            bail!(
                "Found {count} problems, no pack was written:\n{}",
                first.join("\n")
            );
        }

        let name = format!("IELTS-Expert-{}.ieltspack", self.version);
        let file = std::path::absolute(self.output.join(&name))?;
        let mut writer = PackWriter::new(&file)?;
        for (path, source) in &content.media {
            let source = self.data.join("assets").join(source);
            let data =
                fs::read(&source).with_context(|| format!("can’t read {}", source.display()))?;
            writer.add(&data, path, media_path::kind(path))?;
        }
        for (id, transcript) in &content.transcripts {
            add_json(&mut writer, &path::transcript(id), transcript)?;
        }
        for unit in &content.exams {
            add_json(&mut writer, &path::exam(&unit.id), unit)?;
        }
        for task in &content.writing {
            add_json(&mut writer, &path::writing(&task.id), task)?;
        }
        for set in &content.spelling {
            add_json(&mut writer, &path::spelling(&set.id), set)?;
        }
        for document in &content.recall {
            add_json(&mut writer, &path::recall(&document.id), document)?;
        }

        let exams_of = |subject| {
            content
                .exams
                .iter()
                .filter(move |unit| unit.subject == subject)
        };
        let counts = PackCounts {
            listening: exams_of(Subject::Listening).count() as Num,
            reading: exams_of(Subject::Reading).count() as Num,
            writing: content.writing.len() as Num,
            spelling: content.spelling.len() as Num,
            recall: content.recall.len() as Num,
            questions: content.exams.iter().flat_map(ExamUnit::questions).count() as Num,
            media: content.media.len() as Num,
        };
        writer.begin_tail();
        add_json(&mut writer, path::CATALOG, &content.catalog)?;
        let manifest = PackManifest {
            pack_id: PACK_ID.into(),
            content_version: self.version.clone(),
            schema_version: PackManifest::CURRENT_SCHEMA,
            title: "IELTS Expert 题库".into(),
            created_at: self.created_at.clone(),
            counts,
        };
        add_json(&mut writer, path::MANIFEST, &manifest)?;
        let header = writer.finish()?;

        let release = PackRelease {
            pack_id: PACK_ID.into(),
            version: self.version.clone(),
            file: name,
            size: header.file_length,
            minimum_app_version: self.minimum_app_version.clone(),
        };
        self.write_json(PackRelease::FILE_NAME, &release)?;

        println!("Created {}", file.display());
        println!(
            "listening {} · reading {} · writing {} · spelling {} · recall {} · questions {} · media {}",
            counts.listening,
            counts.reading,
            counts.writing,
            counts.spelling,
            counts.recall,
            counts.questions,
            counts.media
        );
        println!(
            "entries {} · {} bytes · tail {} bytes",
            header.entry_count,
            header.file_length,
            header.file_length - header.tail_offset
        );
        let list = |names: &BTreeSet<String>| format!("{:?}", Vec::from_iter(names));
        println!(
            "fixed {} · skipped {} · unknown tags {} · unknown entities {}",
            report.fixes.len(),
            report.skipped.len(),
            list(&report.unknown_tags),
            list(&report.unknown_entities)
        );
        Ok(())
    }

    fn write_json(&self, name: &str, value: &impl Serialize) -> Result<()> {
        let path = self.output.join(name);
        write_atomically(&path, &json::write_pretty(value))
            .with_context(|| format!("can’t write {}", path.display()))
    }
}

pub fn add_json(writer: &mut PackWriter, path: &str, value: &impl Serialize) -> Result<()> {
    Ok(writer.add(&json::write(value), path, PackEntryKind::Json)?)
}

#[cfg(test)]
mod tests {
    use std::fs::File;
    use std::io::Read;

    use ielts_core::format::PackReader;

    use super::*;

    /// The original data and its packs never go to the repository or to GitHub Actions, so run this on your own computer after a change of the importer. The pack has to come from the same data, and the temporary folder needs space for another one:
    ///
    /// `DATA_PATH=<data directory> PACK_PATH=<pack> cargo test -p ieltspack -- --ignored`
    #[tokio::test]
    #[ignore = "needs the original data and a pack made from it"]
    async fn the_same_data_give_the_same_pack() {
        let path =
            |name| PathBuf::from(std::env::var_os(name).expect("DATA_PATH or PACK_PATH isn't set"));
        let (data, pack) = (path("DATA_PATH"), path("PACK_PATH"));
        let expected = PackReader::open_file(&pack).await.unwrap();
        let output = tempfile::tempdir().unwrap();
        let build = Build {
            data,
            output: output.path().into(),
            version: expected.manifest().content_version.clone(),
            minimum_app_version: "1.0.0".into(),
            // Everything else depends on the data alone.
            created_at: expected.manifest().created_at.clone(),
        };
        build.run().unwrap();

        let copy = output.path().join(pack.file_name().unwrap());
        let actual = PackReader::open_file(&copy).await.unwrap();
        for (expected, actual) in expected
            .index()
            .entries()
            .iter()
            .zip(actual.index().entries())
        {
            assert_eq!(expected, actual);
        }
        assert_eq!(expected.header(), actual.header());
        let (mut expected, mut actual) = (File::open(pack).unwrap(), File::open(copy).unwrap());
        let (mut expected_block, mut actual_block) = (vec![0; 1 << 20], vec![0; 1 << 20]);
        for _ in 0..expected.metadata().unwrap().len().div_ceil(1 << 20) {
            let count = expected.read(&mut expected_block).unwrap();
            actual.read_exact(&mut actual_block[..count]).unwrap();
            assert!(expected_block[..count] == actual_block[..count]);
        }
    }
}
