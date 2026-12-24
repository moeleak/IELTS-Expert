use std::collections::{BTreeMap, BTreeSet};
use std::sync::{Arc, Mutex};

use crate::ffi::lock;
use crate::model::{ExamUnit, WritingTask};
use crate::storage::RecordStore;
use crate::text::{NoteItem, NoteSource, read_notes};

/// The notes panel of the exam style: whether it is open, what it lists, and which note gets the cursor next.
///
/// The notes are in the store, where others change them as well. They are read again when somebody asks for the revision or the state after such a change.
#[derive(uniffi::Object)]
pub struct ExamNotes {
    sources: Sources,
    store: Arc<RecordStore>,
    state: Mutex<State>,
}

/// What the notes belong to.
pub enum Sources {
    Exam(Arc<[ExamUnit]>),
    Writing(Arc<[WritingTask]>),
}

/// What the panel shows.
#[derive(Debug, Clone, Default, PartialEq, uniffi::Record)]
pub struct ExamNotesState {
    pub is_presented: bool,
    /// In the order of the text, not of writing.
    pub items: Vec<NoteItem>,
    /// The note to write next. Its row takes the cursor as soon as it appears, and then calls [`ExamNotes::focused`].
    pub requested: Option<i64>,
}

#[derive(Default)]
struct State {
    shown: ExamNotesState,
    revision: u64,
    /// The revision of the notes in the store that were read.
    read: Option<u64>,
    /// What was typed, but couldn't be saved yet.
    unsaved: BTreeMap<i64, String>,
}

#[uniffi::export]
impl ExamNotes {
    /// Grows with every change of [`Self::state`].
    pub fn revision(&self) -> u64 {
        let mut state = lock(&self.state);
        self.refresh(&mut state);
        state.revision
    }

    pub fn state(&self) -> ExamNotesState {
        let mut state = lock(&self.state);
        self.refresh(&mut state);
        state.shown.clone()
    }

    pub fn set_presented(&self, is_presented: bool) {
        self.change(|shown| shown.is_presented = is_presented);
    }

    /// Opens the panel at a note, after a click on it or when it was just added.
    pub fn open(&self, id: i64) {
        self.change(|shown| {
            shown.requested = Some(id);
            shown.is_presented = true;
        });
    }

    pub fn focused(&self) {
        self.change(|shown| shown.requested = None);
    }

    /// A note may be empty here. In the native appearance, clearing the text turns it into a highlight.
    pub fn write(&self, id: i64, text: String) {
        let mut state = lock(&self.state);
        self.refresh(&mut state);
        let mut items = state.shown.items.iter_mut();
        // The field of a note may report its text once more after the note was deleted.
        let Some(item) = items.find(|item| item.annotation.id == id) else {
            return;
        };
        if item.annotation.note.as_ref() != Some(&text) {
            item.annotation.note = Some(text.clone());
            state.revision += 1;
            state.unsaved.insert(id, text);
            self.save_all(&mut state);
        }
    }

    pub fn delete(&self, id: i64) {
        self.store.delete_annotation(id);
    }
}

impl ExamNotes {
    pub fn new(sources: Sources, store: Arc<RecordStore>) -> Self {
        Self {
            sources,
            store,
            state: Mutex::default(),
        }
    }

    /// Tries again to save what is only in the panel, for example because the disk was full.
    pub(super) fn save(&self) {
        let mut state = lock(&self.state);
        if !state.unsaved.is_empty() {
            // Some of the notes may have been deleted.
            self.refresh(&mut state);
            self.save_all(&mut state);
        }
    }

    fn save_all(&self, state: &mut State) {
        while let Some((id, text)) = state.unsaved.pop_first() {
            if !self.store.update_note(id, Some(text.clone())) {
                state.unsaved.insert(id, text);
                return;
            }
        }
        self.refresh(state);
    }

    fn change(&self, action: impl FnOnce(&mut ExamNotesState)) {
        let mut state = lock(&self.state);
        self.refresh(&mut state);
        let before = (state.shown.is_presented, state.shown.requested);
        action(&mut state.shown);
        if before != (state.shown.is_presented, state.shown.requested) {
            state.revision += 1;
        }
    }

    fn refresh(&self, state: &mut State) {
        let revision = self.store.revisions().annotations;
        if state.read == Some(revision) {
            return;
        }
        let is_first = state.read.replace(revision).is_none();
        let mut items = match &self.sources {
            Sources::Exam(units) => read_notes(units.iter().map(NoteSource::from), &self.store),
            Sources::Writing(tasks) => read_notes(tasks.iter().map(NoteSource::from), &self.store),
        };
        let ids: BTreeSet<_> = items.iter().map(|item| item.annotation.id).collect();
        state.unsaved.retain(|id, _| ids.contains(id));
        for item in &mut items {
            if let Some(text) = state.unsaved.get(&item.annotation.id) {
                item.annotation.note = Some(text.clone());
            }
        }
        if items == state.shown.items {
            return;
        }
        // Deleting the last note closes the panel. It can still be opened without notes.
        if items.is_empty() {
            state.shown.is_presented = false;
        }
        state.shown.items = items;
        state.revision += u64::from(!is_first);
    }
}
