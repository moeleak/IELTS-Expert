use std::collections::HashMap;
use std::ops::Deref;
use std::sync::{Arc, Mutex};

use crate::format::{PackReader, path};
use crate::model::{
    Catalog, ExamSummary, ExamUnit, PackManifest, RecallDocument, SpellingSet, Subject, Transcript,
    WritingSummary, WritingTask,
};
use crate::practice::AudioTrack;
use crate::source::RemotePackSource;
use crate::{Cancellation, Num, PackError, ffi};

/// An open question pack and its catalog.
///
/// It closes its files when the library has released it and all exercises are done with it, even if an app still holds it. Whoever reads from it after that gets [`PackError::Cancelled`].
#[derive(uniffi::Object)]
pub struct LibraryContent {
    reader: PackReader,
    catalog: Catalog,
    /// The places of the summaries in the catalog.
    exams: HashMap<String, usize>,
    writing: HashMap<String, usize>,
    users: Mutex<Users>,
}

#[derive(Debug, Default)]
struct Users {
    leases: usize,
    is_released: bool,
}

/// Every call that reads can be stopped, because the content may still have to be downloaded.
#[uniffi::export]
impl LibraryContent {
    pub fn pack_id(&self) -> String {
        self.reader.manifest().pack_id.clone()
    }

    #[uniffi::method(name = "manifest")]
    pub fn copy_of_manifest(&self) -> PackManifest {
        self.reader.manifest().clone()
    }

    /// This is a lot of data, so don't ask for it again and again.
    #[uniffi::method(name = "catalog")]
    pub fn copy_of_catalog(&self) -> Catalog {
        self.catalog.clone()
    }

    /// What has to be downloaded before a listening or reading unit can be opened.
    pub fn paths(&self, exam_id: &str) -> Vec<String> {
        let Some(exam) = self.exam_summary(exam_id) else {
            return Vec::new();
        };
        let mut paths = vec![path::exam(exam_id)];
        if exam.subject == Subject::Listening {
            paths.push(path::transcript(exam_id));
        }
        paths.extend(exam.media.iter().cloned());
        paths
    }

    /// A listening mock exam also needs the opening and closing audio.
    pub fn guidance_paths(&self, subject: Subject) -> Vec<String> {
        if subject == Subject::Listening {
            let audio = [&self.catalog.intro_audio, &self.catalog.outro_audio];
            audio.into_iter().flatten().cloned().collect()
        } else {
            Vec::new()
        }
    }

    /// For an app that loads an exercise from this pack. The exercise takes a lease of its own.
    #[uniffi::method(name = "lease")]
    pub fn shared_lease(self: Arc<Self>) -> Arc<ContentLease> {
        Arc::new(self.lease())
    }

    /// A picture or a sound.
    #[uniffi::method(default(cancellation = None))]
    pub async fn data(
        self: Arc<Self>,
        path: String,
        cancellation: Option<Arc<Cancellation>>,
    ) -> Result<Vec<u8>, PackError> {
        ffi::call(cancellation, async move { self.reader.data(&path).await }).await
    }

    #[uniffi::method(default(cancellation = None))]
    pub async fn exam(
        self: Arc<Self>,
        id: String,
        cancellation: Option<Arc<Cancellation>>,
    ) -> Result<ExamUnit, PackError> {
        ffi::call(cancellation, async move { self.reader.exam(&id).await }).await
    }

    #[uniffi::method(default(cancellation = None))]
    pub async fn transcript(
        self: Arc<Self>,
        id: String,
        cancellation: Option<Arc<Cancellation>>,
    ) -> Result<Transcript, PackError> {
        ffi::call(
            cancellation,
            async move { self.reader.transcript(&id).await },
        )
        .await
    }

    #[uniffi::method(default(cancellation = None))]
    pub async fn writing(
        self: Arc<Self>,
        id: String,
        cancellation: Option<Arc<Cancellation>>,
    ) -> Result<WritingTask, PackError> {
        ffi::call(cancellation, async move { self.reader.writing(&id).await }).await
    }

    #[uniffi::method(default(cancellation = None))]
    pub async fn spelling(
        self: Arc<Self>,
        id: String,
        cancellation: Option<Arc<Cancellation>>,
    ) -> Result<SpellingSet, PackError> {
        ffi::call(cancellation, async move { self.reader.spelling(&id).await }).await
    }

    #[uniffi::method(default(cancellation = None))]
    pub async fn recall(
        self: Arc<Self>,
        id: String,
        cancellation: Option<Arc<Cancellation>>,
    ) -> Result<RecallDocument, PackError> {
        ffi::call(cancellation, async move { self.reader.recall(&id).await }).await
    }
}

impl LibraryContent {
    pub async fn open(reader: PackReader) -> Result<Arc<Self>, PackError> {
        let catalog = reader.catalog().await?;
        let exams = catalog.exams.iter().map(|exam| exam.id.clone());
        let writing = catalog.writing.iter().map(|task| task.id.clone());
        Ok(Arc::new(Self {
            exams: exams.zip(0..).collect(),
            writing: writing.zip(0..).collect(),
            reader,
            catalog,
            users: Mutex::default(),
        }))
    }

    pub fn reader(&self) -> &PackReader {
        &self.reader
    }

    pub fn manifest(&self) -> &PackManifest {
        self.reader.manifest()
    }

    pub fn catalog(&self) -> &Catalog {
        &self.catalog
    }

    pub fn exam_summary(&self, id: &str) -> Option<&ExamSummary> {
        self.exams.get(id).map(|place| &self.catalog.exams[*place])
    }

    pub fn writing_summary(&self, id: &str) -> Option<&WritingSummary> {
        let place = self.writing.get(id);
        place.map(|place| &self.catalog.writing[*place])
    }

    /// Nothing when the whole pack is on this computer.
    pub(crate) fn remote(&self) -> Option<&RemotePackSource> {
        self.reader.source().remote()
    }

    pub async fn track(
        &self,
        path: &str,
        unit_index: Option<Num>,
    ) -> Result<AudioTrack, PackError> {
        Ok(AudioTrack {
            data: self.reader.data(path).await?,
            path: path.into(),
            unit_index,
        })
    }

    /// Keeps the pack open for an exercise, even when the library changes to another one in the meantime.
    pub fn lease(self: &Arc<Self>) -> ContentLease {
        ffi::lock(&self.users).leases += 1;
        ContentLease(self.clone())
    }

    /// The library doesn't need the pack any more.
    pub fn release(&self) {
        self.change_users(|users| users.is_released = true);
    }

    fn change_users(&self, change: impl FnOnce(&mut Users)) {
        let is_unused = {
            let mut users = ffi::lock(&self.users);
            change(&mut users);
            users.is_released && users.leases == 0
        };
        if is_unused {
            self.reader.source().close();
        }
    }
}

/// Opens a question pack on this computer by itself, without the settings and downloads of a library. The UI tests read the answers from it.
#[uniffi::export]
pub async fn open_content(file: String) -> Result<Arc<LibraryContent>, PackError> {
    ffi::call(None, async move {
        LibraryContent::open(PackReader::open_file(file).await?).await
    })
    .await
}

/// The content for an exercise. Drop it at the end of the exercise.
#[derive(uniffi::Object)]
pub struct ContentLease(Arc<LibraryContent>);

impl Deref for ContentLease {
    type Target = Arc<LibraryContent>;

    fn deref(&self) -> &Self::Target {
        &self.0
    }
}

impl Drop for ContentLease {
    fn drop(&mut self) {
        self.0.change_users(|users| users.leases -= 1);
    }
}

#[cfg(test)]
mod tests {
    use std::time::Duration;

    use super::*;
    use crate::testing::{Bucket, Fault, PACK_ID, open_files, sound, write_practice_pack};

    async fn open() -> (tempfile::TempDir, Arc<LibraryContent>) {
        let directory = tempfile::tempdir().unwrap();
        let file = directory.path().join("a.ieltspack");
        write_practice_pack(&file, PACK_ID, "1");
        let reader = PackReader::open_file(file).await.unwrap();
        (directory, LibraryContent::open(reader).await.unwrap())
    }

    #[tokio::test]
    async fn finds_what_a_unit_needs() {
        let (_directory, content) = open().await;
        assert_eq!(content.pack_id(), PACK_ID);
        assert_eq!(content.copy_of_manifest().counts.questions, 8);
        assert_eq!(content.copy_of_catalog().exams.len(), 4);
        assert_eq!(content.exam_summary("l2").unwrap().title, "Unit l2");
        assert_eq!(content.writing_summary("w2").unwrap().title, "An essay");
        assert!(content.exam_summary("w2").is_none());
        assert!(content.remote().is_none());

        assert_eq!(content.paths("r1"), ["units/r1.json"]);
        let listening = ["units/l1.json", "transcripts/l1.json", "media/l1.mp3"];
        assert_eq!(content.paths("l1"), listening);
        assert!(content.paths("missing").is_empty());
        let guidance = ["media/intro.mp3", "media/outro.mp3"];
        assert_eq!(content.guidance_paths(Subject::Listening), guidance);
        assert!(content.guidance_paths(Subject::Reading).is_empty());

        let track = content.track("media/word.mp3", Some(1)).await.unwrap();
        assert_eq!((track.data, track.unit_index), (sound(1), Some(1)));
    }

    #[tokio::test]
    async fn the_apps_read_documents_and_media() {
        let (_directory, content) = open().await;
        let content = || content.clone();
        assert_eq!(content().exam("r1".into(), None).await.unwrap().id, "r1");
        let transcript = content().transcript("l1".into(), None).await.unwrap();
        assert_eq!(transcript.sentences().count(), 3);
        assert_eq!(content().writing("w1".into(), None).await.unwrap().task, 1);
        let spelling = content().spelling("s1".into(), None).await.unwrap();
        assert_eq!(spelling.items.len(), 2);
        let data = content().data("media/l1.mp3".into(), None).await.unwrap();
        assert_eq!(data, sound(10));
        let missing = PackError::EntryNotFound("recall/c1.json".into());
        assert_eq!(content().recall("c1".into(), None).await, Err(missing));
    }

    #[tokio::test]
    async fn a_file_opens_without_a_library() {
        let (directory, _content) = open().await;
        let path = |name: &str| directory.path().join(name).to_str().unwrap().to_owned();
        let content = open_content(path("a.ieltspack")).await.unwrap();
        assert_eq!(content.pack_id(), PACK_ID);
        assert_eq!(content.exam("r1".into(), None).await.unwrap().id, "r1");
        assert!(open_content(path("missing.ieltspack")).await.is_err());
    }

    #[tokio::test]
    async fn an_exercise_keeps_the_pack_open() {
        let (directory, content) = open().await;
        let (first, second) = (content.lease(), content.lease());
        content.release();
        first.reader().exam("r1").await.unwrap();
        drop(first);
        second.reader().exam("r1").await.unwrap();
        // The library doesn't close it twice.
        content.release();
        second.reader().exam("r1").await.unwrap();
        drop(second);
        assert_eq!(open_files(directory.path()), 0);
        let result = content.exam("r1".into(), None).await;
        assert_eq!(result, Err(PackError::Cancelled));
    }

    #[tokio::test]
    async fn exercises_that_end_leave_the_pack_to_the_library() {
        let (_directory, content) = open().await;
        drop(content.lease());
        content.reader().exam("r1").await.unwrap();
        content.release();
        let result = content.reader().exam("r1").await;
        assert_eq!(result, Err(PackError::Cancelled));
    }

    #[tokio::test]
    async fn waiting_for_a_download_can_be_cancelled() {
        let bucket = Bucket::new();
        write_practice_pack(&bucket.file("pack-1.ieltspack"), PACK_ID, "1");
        let reader = PackReader::open(Arc::new(bucket.open("1").await)).await;
        let content = LibraryContent::open(reader.unwrap()).await.unwrap();
        assert!(content.remote().is_some());
        bucket.server.fail(Fault::Stall);
        let cancellation = Arc::new(Cancellation::new());
        let waiting = tokio::spawn(content.exam("r1".into(), Some(cancellation.clone())));
        bucket.server.requests();
        while bucket.server.requests().is_empty() {
            tokio::time::sleep(Duration::from_millis(1)).await;
        }
        cancellation.cancel();
        assert_eq!(waiting.await.unwrap(), Err(PackError::Cancelled));
    }
}
