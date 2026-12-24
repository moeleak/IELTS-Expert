use std::collections::{HashMap, HashSet};
use std::sync::Arc;

use uuid::Uuid;

use super::exam_run::ExamRunParts;
use super::exam_session::{Answers, SessionStart};
use super::mock_paper::{LISTENING_REVIEW, MOCK_MINUTES, random_below};
use super::{
    AudioOutputFactory, AudioPlayer, Clock, ExamRun, ExamSession, IntensiveRun, PaperChoice,
    SpellingEntry, SpellingRun, SystemClock, WritingRun, draw_paper, paper_choices,
};
use crate::format::path;
use crate::library::{ContentLease, LibraryContent};
use crate::localization::text;
use crate::model::{ExamUnit, RecallDocument, Subject};
use crate::navigation::Activity;
use crate::storage::{Attempt, RecordStore};
use crate::{Cancellation, Num, PackError, ffi};

/// Opens every kind of exercise.
///
/// Opening reads the pack and may have to download it, so it can be stopped. Everything that was opened keeps the pack open, and has to be closed.
#[derive(uniffi::Object)]
pub struct PracticeContext {
    content: Arc<LibraryContent>,
    store: Arc<RecordStore>,
    clock: Arc<dyn Clock>,
}

#[uniffi::export]
impl PracticeContext {
    #[uniffi::constructor]
    pub fn new(content: Arc<LibraryContent>, store: Arc<RecordStore>) -> Self {
        Self::with_clock(content, store, Arc::new(SystemClock::default()))
    }

    pub fn content(&self) -> Arc<LibraryContent> {
        self.content.clone()
    }

    pub fn store(&self) -> Arc<RecordStore> {
        self.store.clone()
    }

    /// What has to be downloaded before an attempt can be opened.
    pub fn attempt_paths(&self, attempt: &Attempt) -> Vec<String> {
        let units = attempt.unit_ids.iter();
        let mut paths: Vec<_> = units.flat_map(|unit| self.content.paths(unit)).collect();
        if attempt.is_mock && !attempt.is_submitted() {
            paths.extend(self.content.guidance_paths(attempt.subject));
        }
        paths
    }

    /// What has to be downloaded before an activity can begin. Nothing at all when its attempt no longer exists.
    pub fn activity_paths(&self, activity: &Activity) -> Option<Vec<String>> {
        let paths = match activity {
            Activity::Exercise { unit_id }
            | Activity::Practice { unit_id }
            | Activity::Mistake { unit_id, .. }
            | Activity::Intensive { unit_id } => self.content.paths(unit_id),
            Activity::Resume { attempt_id } => {
                self.attempt_paths(&self.store.attempt(*attempt_id)?)
            }
            Activity::Mock { subject, unit_ids } => {
                let units = unit_ids.iter().flat_map(|unit| self.content.paths(unit));
                units.chain(self.content.guidance_paths(*subject)).collect()
            }
            Activity::Writing { unit_id } => vec![path::writing(unit_id)],
            Activity::WritingMock { unit_ids } => {
                unit_ids.iter().map(|unit| path::writing(unit)).collect()
            }
            Activity::Spelling { unit_id } => vec![path::spelling(unit_id)],
            // The words come from many sets, which are read one after the other.
            Activity::SpellingMistakes => Vec::new(),
            Activity::Recall { unit_id } => vec![path::recall(unit_id)],
        };
        Some(paths)
    }

    /// The units of the pack that fit a part of the paper of a mock exam.
    pub fn paper_choices(&self, subject: Subject, part: Num) -> Vec<PaperChoice> {
        paper_choices(subject, part, self.content.catalog())
    }

    /// Draws one unit at random for each part of a mock exam, preferring ones that haven't been done. Nothing when the pack has no unit for a part.
    pub fn draw_paper(&self, subject: Subject) -> Option<Vec<String>> {
        let attempted: HashSet<_> = if subject == Subject::Writing {
            let essays = self.store.essays().into_iter();
            essays.map(|essay| essay.unit_id).collect()
        } else {
            let attempts = self.store.attempts().into_iter();
            attempts.flat_map(|attempt| attempt.unit_ids).collect()
        };
        draw_paper(subject, self.content.catalog(), &attempted, random_below)
    }

    /// Continues the unfinished attempt of a unit. Without one, reviews the last submitted attempt, or starts the first one.
    #[uniffi::method(default(cancellation = None))]
    pub async fn exercise(
        self: Arc<Self>,
        unit_id: String,
        audio: Arc<dyn AudioOutputFactory>,
        cancellation: Option<Arc<Cancellation>>,
    ) -> Result<Arc<ExamRun>, PackError> {
        self.open(cancellation, async move |context, content| {
            let unfinished = context.unfinished(&unit_id);
            let attempt = match unfinished {
                Some(attempt) => Some(attempt),
                None => context.store.submitted_practice(unit_id.clone()),
            };
            match attempt {
                Some(attempt) => context.resumed(attempt, audio, content).await,
                None => context.started(vec![unit_id], None, audio, content).await,
            }
        })
        .await
    }

    /// Continues the unfinished attempt of a unit, or starts a new one.
    #[uniffi::method(default(cancellation = None))]
    pub async fn practice(
        self: Arc<Self>,
        unit_id: String,
        audio: Arc<dyn AudioOutputFactory>,
        cancellation: Option<Arc<Cancellation>>,
    ) -> Result<Arc<ExamRun>, PackError> {
        self.open(cancellation, async move |context, content| {
            match context.unfinished(&unit_id) {
                Some(attempt) => context.resumed(attempt, audio, content).await,
                None => context.started(vec![unit_id], None, audio, content).await,
            }
        })
        .await
    }

    /// Starts a mock exam in listening or reading with one unit for each part.
    #[uniffi::method(default(cancellation = None))]
    pub async fn mock(
        self: Arc<Self>,
        subject: Subject,
        unit_ids: Vec<String>,
        audio: Arc<dyn AudioOutputFactory>,
        cancellation: Option<Arc<Cancellation>>,
    ) -> Result<Arc<ExamRun>, PackError> {
        self.open(cancellation, async move |context, content| {
            let title = Some(subject.mock_title());
            context.started(unit_ids, title, audio, content).await
        })
        .await
    }

    /// Continues an unsubmitted attempt or reviews a submitted one.
    #[uniffi::method(default(cancellation = None))]
    pub async fn resume(
        self: Arc<Self>,
        attempt_id: Uuid,
        audio: Arc<dyn AudioOutputFactory>,
        cancellation: Option<Arc<Cancellation>>,
    ) -> Result<Arc<ExamRun>, PackError> {
        self.open(cancellation, async move |context, content| {
            let attempt = context.store.attempt(attempt_id);
            let attempt = attempt.ok_or(PackError::AttemptNotFound)?;
            context.resumed(attempt, audio, content).await
        })
        .await
    }

    /// Shows a mistake with its explanation.
    #[uniffi::method(default(cancellation = None))]
    pub async fn mistake(
        self: Arc<Self>,
        unit_id: String,
        number: Num,
        response: String,
        audio: Arc<dyn AudioOutputFactory>,
        cancellation: Option<Arc<Cancellation>>,
    ) -> Result<Arc<ExamRun>, PackError> {
        self.open(cancellation, async move |context, content| {
            let units = context.units(&[unit_id]).await?;
            let title = units[0].title.clone();
            let mut answers = Answers::default();
            if !response.is_empty() {
                answers.responses.insert(number, response);
            }
            let start = SessionStart {
                answers,
                is_submitted: true,
                ..SessionStart::default()
            };
            let run = context
                .run(units, start, None, false, title, audio, content)
                .await?;
            run.session().go_to(number);
            Ok(run)
        })
        .await
    }

    /// Opens a writing practice with its draft, or starts a mock exam with both tasks.
    #[uniffi::method(default(cancellation = None))]
    pub async fn writing(
        self: Arc<Self>,
        unit_ids: Vec<String>,
        is_mock: bool,
        cancellation: Option<Arc<Cancellation>>,
    ) -> Result<Arc<WritingRun>, PackError> {
        self.open(cancellation, async move |context, content| {
            let mut tasks = Vec::new();
            for id in &unit_ids {
                tasks.push(context.content.reader().writing(id).await?);
            }
            if tasks.is_empty() {
                return Err(PackError::AttemptNotFound);
            }
            let (store, clock) = (context.store.clone(), context.clock.clone());
            Ok(WritingRun::new(tasks, is_mock, store, clock, content))
        })
        .await
    }

    #[uniffi::method(default(cancellation = None))]
    pub async fn intensive(
        self: Arc<Self>,
        unit_id: String,
        audio: Arc<dyn AudioOutputFactory>,
        cancellation: Option<Arc<Cancellation>>,
    ) -> Result<Arc<IntensiveRun>, PackError> {
        self.open(cancellation, async move |context, content| {
            let reader = context.content.reader();
            let unit = reader.exam(&unit_id).await?;
            let transcript = reader.transcript(&unit_id).await?;
            let track = context.content.track(recording(&unit)?, Some(0)).await?;
            let player = ffi::blocking(move || AudioPlayer::new(vec![track], &*audio)).await?;
            Ok(IntensiveRun::new(unit, &transcript, player, content))
        })
        .await
    }

    #[uniffi::method(default(cancellation = None))]
    pub async fn spelling(
        self: Arc<Self>,
        unit_id: String,
        audio: Arc<dyn AudioOutputFactory>,
        cancellation: Option<Arc<Cancellation>>,
    ) -> Result<Arc<SpellingRun>, PackError> {
        self.open(cancellation, async move |context, content| {
            let set = context.content.reader().spelling(&unit_id).await?;
            let entries = set.items.into_iter().map(|item| SpellingEntry {
                unit_id: unit_id.clone(),
                item,
            });
            let (entries, store) = (entries.collect(), context.store.clone());
            Ok(SpellingRun::new(set.title, entries, store, audio, content))
        })
        .await
    }

    /// Practises every word that was misspelled and not yet spelled correctly.
    #[uniffi::method(default(cancellation = None))]
    pub async fn spelling_mistakes(
        self: Arc<Self>,
        audio: Arc<dyn AudioOutputFactory>,
        cancellation: Option<Arc<Cancellation>>,
    ) -> Result<Arc<SpellingRun>, PackError> {
        self.open(cancellation, async move |context, content| {
            let mut entries = Vec::new();
            for (unit_id, missed) in context.store.spelling_mistakes() {
                let mut sets = context.content.catalog().spelling.iter();
                // The set may be missing from a newer version of the pack.
                if sets.all(|set| set.id != unit_id) {
                    continue;
                }
                let set = context.content.reader().spelling(&unit_id).await?;
                let items = set.items.into_iter();
                let items = items.filter(|item| missed.contains(&item.id));
                entries.extend(items.map(|item| SpellingEntry {
                    unit_id: unit_id.clone(),
                    item,
                }));
            }
            let title = text!("Practise Misspelled Words");
            let store = context.store.clone();
            Ok(SpellingRun::new(title, entries, store, audio, content))
        })
        .await
    }

    /// A document to read. There is nothing to close.
    #[uniffi::method(default(cancellation = None))]
    pub async fn recall(
        self: Arc<Self>,
        unit_id: String,
        cancellation: Option<Arc<Cancellation>>,
    ) -> Result<RecallDocument, PackError> {
        self.open(cancellation, async move |context, _content| {
            context.content.reader().recall(&unit_id).await
        })
        .await
    }
}

impl PracticeContext {
    pub(crate) fn with_clock(
        content: Arc<LibraryContent>,
        store: Arc<RecordStore>,
        clock: Arc<dyn Clock>,
    ) -> Self {
        Self {
            content,
            store,
            clock,
        }
    }

    /// Keeps the pack open from here on, because the library may change to another one while this loads.
    async fn open<T, W>(
        self: Arc<Self>,
        cancellation: Option<Arc<Cancellation>>,
        work: impl FnOnce(Arc<Self>, ContentLease) -> W,
    ) -> Result<T, PackError>
    where
        T: Send + 'static,
        W: Future<Output = Result<T, PackError>> + Send + 'static,
    {
        let content = self.content.lease();
        ffi::call(cancellation, work(self, content)).await
    }

    /// The first version of the Mac app left records without answers, and so does an app that is killed. They must not hide the review of the attempt before them.
    fn unfinished(&self, unit_id: &str) -> Option<Attempt> {
        let attempt = self.store.unfinished_practice(unit_id.into())?;
        if attempt.responses.is_empty() && attempt.flagged.is_empty() {
            self.store.delete_attempt(attempt.id);
            return None;
        }
        Some(attempt)
    }

    async fn units(&self, ids: &[String]) -> Result<Vec<ExamUnit>, PackError> {
        let mut units = Vec::new();
        for id in ids {
            units.push(self.content.reader().exam(id).await?);
        }
        if units.is_empty() {
            return Err(PackError::AttemptNotFound);
        }
        Ok(units)
    }

    /// `mock_title`: nothing for a practice, which has the title of its unit.
    async fn started(
        &self,
        unit_ids: Vec<String>,
        mock_title: Option<String>,
        audio: Arc<dyn AudioOutputFactory>,
        content: ContentLease,
    ) -> Result<Arc<ExamRun>, PackError> {
        let units = self.units(&unit_ids).await?;
        let is_mock = mock_title.is_some();
        let title = mock_title.unwrap_or_else(|| units[0].title.clone());
        let now = self.clock.now();
        let attempt = Attempt {
            id: Uuid::new_v4(),
            pack_id: self.content.pack_id(),
            subject: units[0].subject,
            is_mock,
            title: title.clone(),
            unit_ids,
            started_at: now,
            updated_at: now,
            submitted_at: None,
            elapsed: 0.0,
            responses: HashMap::new(),
            flagged: vec![],
            correct: 0,
            total: units
                .iter()
                .map(|unit| unit.questions().count())
                .sum::<usize>() as Num,
        };
        let start = SessionStart {
            is_mock,
            ..SessionStart::default()
        };
        self.run(units, start, Some(attempt), false, title, audio, content)
            .await
    }

    async fn resumed(
        &self,
        attempt: Attempt,
        audio: Arc<dyn AudioOutputFactory>,
        content: ContentLease,
    ) -> Result<Arc<ExamRun>, PackError> {
        let units = self.units(&attempt.unit_ids).await?;
        let title = if attempt.is_mock {
            attempt.subject.mock_title()
        } else {
            attempt.title.clone()
        };
        let start = SessionStart {
            is_mock: attempt.is_mock,
            time_limit: None,
            answers: Answers {
                responses: attempt.responses.clone(),
                flagged: attempt.flagged.iter().copied().collect(),
                elapsed: attempt.elapsed,
            },
            is_submitted: attempt.is_submitted(),
        };
        self.run(units, start, Some(attempt), true, title, audio, content)
            .await
    }

    #[expect(clippy::too_many_arguments)]
    async fn run(
        &self,
        units: Vec<ExamUnit>,
        mut start: SessionStart,
        attempt: Option<Attempt>,
        is_stored: bool,
        title: String,
        audio: Arc<dyn AudioOutputFactory>,
        content: ContentLease,
    ) -> Result<Arc<ExamRun>, PackError> {
        let is_live_mock = start.is_mock && !start.is_submitted;
        let mut transcripts = HashMap::new();
        let mut player = None;
        if units[0].subject == Subject::Listening {
            let catalog = self.content.catalog();
            let mut tracks = Vec::new();
            if let Some(intro) = catalog.intro_audio.as_ref().filter(|_| is_live_mock) {
                tracks.push(self.content.track(intro, None).await?);
            }
            for (unit, index) in units.iter().zip(0..) {
                let transcript = self.content.reader().transcript(&unit.id).await?;
                transcripts.insert(unit.id.clone(), transcript);
                tracks.push(self.content.track(recording(unit)?, Some(index)).await?);
            }
            if let Some(outro) = catalog.outro_audio.as_ref().filter(|_| is_live_mock) {
                tracks.push(self.content.track(outro, None).await?);
            }
            // The system may take a moment to prepare the sound.
            let create = move || AudioPlayer::new(tracks, &*audio);
            player = Some(ffi::blocking(create).await?);
        }
        if is_live_mock {
            start.time_limit = Some(
                player
                    .as_ref()
                    .map_or(MOCK_MINUTES as f64 * 60.0, |player| {
                        player.total_duration() + LISTENING_REVIEW
                    }),
            );
        }
        Ok(ExamRun::new(ExamRunParts {
            session: ExamSession::new(units, start),
            audio: player,
            transcripts,
            title,
            attempt,
            is_stored,
            store: self.store.clone(),
            clock: self.clock.clone(),
            content,
        }))
    }
}

fn recording(unit: &ExamUnit) -> Result<&str, PackError> {
    let missing = || PackError::EntryNotFound(format!("{} (audio)", unit.title));
    unit.audio.as_deref().ok_or_else(missing)
}
