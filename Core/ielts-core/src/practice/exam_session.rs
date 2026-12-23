use std::collections::{BTreeSet, HashMap, HashSet};
use std::sync::{Arc, Mutex};

use super::QuestionMarker;
use super::listener::Listener;
use crate::Num;
use crate::ffi::lock;
use crate::grading::{UnitGrade, grade};
use crate::model::{ExamUnit, Question, QuestionBody, QuestionGroup, Subject};
use crate::text::HeadingGap;

/// An option that is dragged or picked. It carries its question group, so that it can't be put into another one.
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct OptionPayload {
    pub group_id: String,
    pub label: String,
    /// The original question when dragged out of a filled gap.
    #[uniffi(default = None)]
    pub source: Option<Num>,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, uniffi::Enum)]
pub enum OptionMark {
    None,
    /// A right answer, chosen or not.
    Correct,
    /// Chosen, but not right.
    Wrong,
}

/// Scrolls to and focuses a question. The serial number allows the same question to be requested again.
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq, uniffi::Record)]
pub struct FocusRequest {
    pub number: Option<Num>,
    pub serial: Num,
}

/// The sentences to highlight in the text during review, from the first to the last index. The serial number allows the same ones to be requested again.
#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Record)]
pub struct EvidenceRequest {
    pub first: Num,
    pub last: Num,
    pub serial: Num,
}

/// The state of an attempt or review. A practice has one unit, a mock exam three or four; question numbers are unique across the exam.
///
/// Every action counts as one change, however much it does.
#[derive(uniffi::Object)]
pub struct ExamSession {
    units: Arc<[ExamUnit]>,
    is_mock: bool,
    time_limit: Option<f64>,
    numbers: Vec<Num>,
    markers: Vec<QuestionMarker>,
    /// The unit, the group and the question of every number.
    places: HashMap<Num, (usize, usize, usize)>,
    state: Mutex<State>,
    listener: Listener<SessionChanges>,
}

/// What a session begins with.
#[derive(Debug, Default)]
pub struct SessionStart {
    pub is_mock: bool,
    /// In seconds.
    pub time_limit: Option<f64>,
    pub answers: Answers,
    pub is_submitted: bool,
}

/// What is saved of an attempt.
#[derive(Debug, Clone, Default, PartialEq)]
pub struct Answers {
    pub responses: HashMap<Num, String>,
    pub flagged: BTreeSet<Num>,
    /// In seconds.
    pub elapsed: f64,
}

impl Answers {
    pub fn is_empty(&self) -> bool {
        self.responses.is_empty() && self.flagged.is_empty()
    }
}

/// What a session shows.
#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct ExamSessionState {
    /// Without unanswered questions.
    pub responses: HashMap<Num, String>,
    /// In ascending order.
    pub flagged: Vec<Num>,
    pub answered_count: Num,
    /// In seconds.
    pub elapsed: f64,
    /// In seconds; nothing without a limit.
    pub remaining: Option<f64>,
    /// Set after submitting, when the screen switches to review.
    pub grade: Option<UnitGrade>,
    pub is_review: bool,
    pub unit_index: Num,
    /// The current question; determines the selected number and what the explanation panel shows.
    pub current: Option<Num>,
    /// In the exam style, the option that was clicked and waits to be placed in a gap.
    pub picked: Option<OptionPayload>,
    pub focus_request: FocusRequest,
    pub evidence: Option<EvidenceRequest>,
}

/// What is different after an action.
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub(super) struct SessionChanges {
    pub answers: bool,
    pub unit: bool,
    pub grade: bool,
    pub others: bool,
}

#[derive(Default)]
struct State {
    answers: Answers,
    grade: Option<UnitGrade>,
    unit_index: usize,
    current: Option<Num>,
    picked: Option<OptionPayload>,
    focus_request: FocusRequest,
    evidence: Option<EvidenceRequest>,
    /// The serial number of the last request, also when it was for another unit.
    evidence_serial: Num,
    /// Collected during an action.
    changes: SessionChanges,
    revision: u64,
}

#[uniffi::export]
impl ExamSession {
    /// Grows with every change of [`Self::state`].
    pub fn revision(&self) -> u64 {
        lock(&self.state).revision
    }

    pub fn state(&self) -> ExamSessionState {
        let state = lock(&self.state);
        ExamSessionState {
            responses: state.answers.responses.clone(),
            flagged: state.answers.flagged.iter().copied().collect(),
            answered_count: self.count_answered(&state, &self.numbers),
            elapsed: state.answers.elapsed,
            remaining: self.remaining(&state),
            grade: state.grade.clone(),
            is_review: state.grade.is_some(),
            unit_index: state.unit_index as Num,
            current: state.current,
            picked: state.picked.clone(),
            focus_request: state.focus_request,
            evidence: state.evidence,
        }
    }

    /// Never changes, and is a lot of data.
    #[uniffi::method(name = "units")]
    pub fn copy_of_units(&self) -> Vec<ExamUnit> {
        self.units.to_vec()
    }

    pub fn is_mock(&self) -> bool {
        self.is_mock
    }

    /// The numbers of all questions, in their order.
    #[uniffi::method(name = "numbers")]
    pub fn copy_of_numbers(&self) -> Vec<Num> {
        self.numbers.clone()
    }

    /// The cells of the exam-style navigation for one of the units. They never change.
    pub fn markers(&self, unit_index: Num) -> Vec<QuestionMarker> {
        let unit = self.unit_at(unit_index);
        unit.map_or_else(Vec::new, |unit| unit.markers().collect())
    }

    /// The gaps of heading questions in the passage of one of the units. They never change.
    pub fn heading_gaps(&self, unit_index: Num) -> Vec<HeadingGap> {
        let unit = self.unit_at(unit_index);
        unit.map_or_else(Vec::new, ExamUnit::heading_gaps)
    }

    /// Whether the gaps of a group are in the passage, so that its questions only show the list of headings.
    pub fn is_in_passage(&self, group_id: &str) -> bool {
        self.group(group_id)
            .is_some_and(QuestionGroup::is_in_passage)
    }

    /// The number under which a question is found on the page: the numbers of a multiple-choice question share one place.
    pub fn place_of(&self, number: Num) -> Option<Num> {
        let mut markers = self.markers.iter();
        let marker = markers.find(|marker| marker.numbers.contains(&number));
        marker.map(|marker| marker.id)
    }

    /// Whether the exam style shows the letters of the options.
    pub fn shows_option_letters(&self, group_id: &str) -> bool {
        self.group(group_id)
            .is_some_and(QuestionGroup::shows_option_letters)
    }

    // MARK: Answering

    /// Nothing removes the answer.
    pub fn respond(&self, number: Num, answer: Option<String>) {
        self.edit(|state| state.respond(number, answer.unwrap_or_default()));
    }

    /// For the text fields of blanks. Text that didn't change is ignored, and the current question stays the same when the cursor is elsewhere: a field may finish the text of an input method only when it loses the cursor.
    pub fn type_text(&self, text: String, number: Num, has_cursor: bool) {
        self.edit(|state| {
            if text == state.response(number) {
                return;
            }
            if has_cursor {
                state.set_current(Some(number));
            }
            state.store(number, text);
        });
    }

    /// Puts an option into a gap. If it can be used only once, the gap that held it is cleared.
    pub fn place(&self, label: String, number: Num) {
        if let Some(group) = self.group_of(number) {
            self.edit(|state| state.place(label, number, group));
        }
    }

    /// Places a dragged or picked option; when it comes from another gap, that gap is cleared. Returns false when it can't be put there.
    pub fn place_option(&self, payload: OptionPayload, number: Num) -> bool {
        let Some(group) = self.group_of(number) else {
            return false;
        };
        self.edit(|state| state.place_option(payload, number, group))
            .unwrap_or(false)
    }

    /// Whether [`Self::place_option`] would work.
    pub fn can_place(&self, payload: &OptionPayload, number: Num) -> bool {
        let group = self.group_of(number);
        !self.is_review() && group.is_some_and(|group| group.id == payload.group_id)
    }

    /// A click on a gap: puts the picked option down, or picks up the one in the gap to move it elsewhere.
    pub fn tap_gap(&self, number: Num) {
        let Some(group) = self.group_of(number) else {
            return;
        };
        self.edit(|state| {
            if let Some(payload) = state.picked.clone()
                && state.place_option(payload, number, group)
            {
                return;
            }
            let label = state.response(number).to_string();
            state.set_picked((!label.is_empty()).then(|| OptionPayload {
                group_id: group.id.clone(),
                label,
                source: Some(number),
            }));
            state.set_current(Some(number));
        });
    }

    /// A click on an option in the list: picks it, or puts it back.
    pub fn tap_option(&self, label: String, group_id: String) {
        self.edit(|state| {
            let is_picked = state.is_picked(&label, &group_id);
            state.set_picked((!is_picked).then_some(OptionPayload {
                group_id,
                label,
                source: None,
            }));
        });
    }

    pub fn is_picked(&self, label: &str, group_id: &str) -> bool {
        lock(&self.state).is_picked(label, group_id)
    }

    /// Dragging an option from a gap back to the list clears the gap.
    pub fn can_return(&self, payload: &OptionPayload, group_id: &str) -> bool {
        !self.is_review() && payload.group_id == group_id && payload.source.is_some()
    }

    pub fn return_option(&self, payload: &OptionPayload, group_id: &str) {
        if self.can_return(payload, group_id)
            && let Some(source) = payload.source
        {
            self.respond(source, None);
        }
    }

    /// Single choice, true/false and maps.
    ///
    /// `can_clear`: the native appearance removes an answer with a second click; in the exam style nothing happens.
    pub fn choose(&self, number: Num, label: String, can_clear: bool) {
        self.edit(|state| {
            let is_cleared = can_clear && state.response(number) == label;
            state.respond(number, if is_cleared { String::new() } else { label });
        });
    }

    /// Multiple choice: clears a chosen option; does nothing once the maximum is chosen.
    pub fn toggle(&self, label: String, group_id: &str) {
        let Some(group) = self.group(group_id) else {
            return;
        };
        self.edit(|state| {
            let find = |answer: &str| {
                let mut numbers = group.questions.iter().map(|question| question.number);
                numbers.find(|number| state.response(*number) == answer)
            };
            if let Some(chosen) = find(&label) {
                state.respond(chosen, String::new());
            } else if let Some(empty) = find("") {
                state.respond(empty, label);
            }
        });
    }

    /// Multiple choice: once the maximum is chosen, the other options can't be used.
    pub fn can_toggle(&self, label: &str, group_id: &str) -> bool {
        let state = lock(&self.state);
        let Some(group) = self.group(group_id).filter(|_| state.grade.is_none()) else {
            return false;
        };
        let chosen = state.chosen_labels(group);
        chosen.contains(label) || chosen.len() < group.questions.len()
    }

    /// The options of a multiple-choice question that are chosen, in alphabetical order.
    pub fn chosen_labels(&self, group_id: &str) -> Vec<String> {
        let state = lock(&self.state);
        let group = self.group(group_id);
        let chosen = group.map_or_else(HashSet::new, |group| state.chosen_labels(group));
        let mut labels: Vec<_> = chosen.into_iter().map(String::from).collect();
        labels.sort();
        labels
    }

    /// How an option is shown in a review. The answers of a multiple-choice question count in any order, so they belong to all of its numbers.
    pub fn mark(&self, label: &str, number: Num) -> OptionMark {
        let state = lock(&self.state);
        let (Some(group), Some(question)) = (self.group_of(number), self.question(number)) else {
            return OptionMark::None;
        };
        if state.grade.is_none() {
            return OptionMark::None;
        }
        let is_answer = |question: &Question| question.answers.iter().any(|answer| answer == label);
        let (is_correct, is_chosen) = if matches!(group.body, QuestionBody::MultiChoice { .. }) {
            let is_correct = group.questions.iter().any(is_answer);
            (is_correct, state.chosen_labels(group).contains(label))
        } else {
            (is_answer(question), state.response(number) == label)
        };
        if is_correct {
            OptionMark::Correct
        } else if is_chosen {
            OptionMark::Wrong
        } else {
            OptionMark::None
        }
    }

    pub fn toggle_flag(&self, number: Num) {
        self.edit(|state| {
            if !state.answers.flagged.remove(&number) {
                state.answers.flagged.insert(number);
            }
            state.changes.answers = true;
        });
    }

    // MARK: Navigation

    pub fn set_current(&self, number: Option<Num>) {
        self.change(|state| state.set_current(number));
    }

    pub fn set_picked(&self, option: Option<OptionPayload>) {
        self.change(|state| state.set_picked(option));
    }

    /// Shows a question and puts the cursor into it.
    pub fn go_to(&self, number: Num) {
        let Some((unit, ..)) = self.places.get(&number) else {
            return;
        };
        self.change(|state| {
            state.set_unit(*unit);
            state.set_current(Some(number));
            state.focus_request.number = Some(number);
            state.focus_request.serial += 1;
            state.changes.others = true;
        });
    }

    pub fn show_unit(&self, index: Num) {
        let Some(index) = usize::try_from(index).ok() else {
            return;
        };
        let Some(unit) = self.units.get(index) else {
            return;
        };
        self.change(|state| {
            if index == state.unit_index {
                return;
            }
            state.set_unit(index);
            let first = unit.questions().next();
            state.set_current(first.map(|question| question.number));
            state.set_picked(None);
        });
    }

    /// Goes to the question that is `offset` questions after the current one.
    pub fn move_by(&self, offset: Num) {
        if let Some(current) = self.current() {
            self.move_from(current, offset);
        }
    }

    /// Goes to the question that is `offset` questions after another one.
    pub fn move_from(&self, number: Num, offset: Num) {
        let index = self.numbers.iter().position(|other| *other == number);
        if let Some(target) = index.and_then(|index| at(&self.numbers, index, offset)) {
            self.go_to(*target);
        }
    }

    /// The arrows of the exam style move between the cells of the navigation, so a multiple-choice question is one step.
    pub fn step(&self, offset: Num) {
        if let Some(target) = self.marker_at(offset) {
            self.go_to(target.id);
        }
    }

    pub fn can_step(&self, offset: Num) -> bool {
        self.marker_at(offset).is_some()
    }

    pub fn is_answered(&self, number: Num) -> bool {
        !lock(&self.state).response(number).is_empty()
    }

    /// Whether all numbers of a cell of the navigation are answered.
    pub fn is_marker_answered(&self, marker: &QuestionMarker) -> bool {
        let state = lock(&self.state);
        let mut numbers = marker.numbers.iter();
        numbers.all(|number| !state.response(*number).is_empty())
    }

    pub fn answered_count_in(&self, unit_index: Num) -> Num {
        let Some(unit) = self.unit_at(unit_index) else {
            return 0;
        };
        let numbers: Vec<_> = unit.questions().map(|question| question.number).collect();
        self.count_answered(&lock(&self.state), &numbers)
    }
}

impl ExamSession {
    /// There has to be at least one unit.
    pub fn new(units: Vec<ExamUnit>, start: SessionStart) -> Self {
        let mut places = HashMap::new();
        let mut numbers = Vec::new();
        for (unit, content) in units.iter().enumerate() {
            for (group, content) in content.groups.iter().enumerate() {
                for (question, content) in content.questions.iter().enumerate() {
                    numbers.push(content.number);
                    let place = (unit, group, question);
                    places.entry(content.number).or_insert(place);
                }
            }
        }
        let groups = units.iter().flat_map(|unit| &unit.groups);
        let state = State {
            grade: start
                .is_submitted
                .then(|| grade(groups, &start.answers.responses)),
            answers: start.answers,
            current: numbers.first().copied(),
            ..State::default()
        };
        Self {
            markers: units.iter().flat_map(ExamUnit::markers).collect(),
            units: units.into(),
            is_mock: start.is_mock,
            time_limit: start.time_limit,
            numbers,
            places,
            state: Mutex::new(state),
            listener: Listener::default(),
        }
    }

    pub(super) fn listen(&self, tell: impl Fn(SessionChanges) + Send + Sync + 'static) {
        self.listener.set(tell);
    }

    pub fn units(&self) -> &Arc<[ExamUnit]> {
        &self.units
    }

    pub fn numbers(&self) -> &[Num] {
        &self.numbers
    }

    pub fn subject(&self) -> Subject {
        self.units[0].subject
    }

    pub fn question(&self, number: Num) -> Option<&Question> {
        let (unit, group, question) = *self.places.get(&number)?;
        Some(&self.units[unit].groups[group].questions[question])
    }

    /// The one on the screen.
    pub fn unit(&self) -> &ExamUnit {
        &self.units[lock(&self.state).unit_index]
    }

    pub fn unit_index(&self) -> Num {
        lock(&self.state).unit_index as Num
    }

    pub fn current(&self) -> Option<Num> {
        lock(&self.state).current
    }

    pub fn is_review(&self) -> bool {
        lock(&self.state).grade.is_some()
    }

    /// In seconds.
    pub fn elapsed(&self) -> f64 {
        lock(&self.state).answers.elapsed
    }

    /// The right answers and all questions; nothing before submitting.
    pub fn score(&self) -> Option<(Num, Num)> {
        let state = lock(&self.state);
        let grade = state.grade.as_ref()?;
        Some((grade.correct(), grade.total()))
    }

    pub fn answered_count(&self) -> Num {
        self.count_answered(&lock(&self.state), &self.numbers)
    }

    /// What has to be saved. Nothing in a review, because answers are final after submitting.
    pub fn unfinished_answers(&self) -> Option<Answers> {
        let state = lock(&self.state);
        state.grade.is_none().then(|| state.answers.clone())
    }

    /// Highlights the sentences with the answer.
    pub fn locate(&self, number: Num) {
        let question = self.question(number);
        let Some(range) = question.and_then(Question::evidence_range) else {
            return;
        };
        self.change(|state| {
            state.evidence_serial += 1;
            state.evidence = Some(EvidenceRequest {
                first: range.first,
                last: range.last,
                serial: state.evidence_serial,
            });
            state.changes.others = true;
        });
    }

    /// Returns true when time is up.
    pub fn advance(&self, seconds: f64) -> bool {
        self.edit(|state| {
            state.answers.elapsed += seconds;
            state.changes.others = true;
            self.remaining(state)
                .is_some_and(|remaining| remaining <= 0.0)
        })
        .unwrap_or(false)
    }

    /// Grades the answers, which are final from now on. `record` has to save them, and it does so before anybody can see the review.
    ///
    /// Returns false when they were already submitted. This doesn't tell the listener, so that it can submit while it holds its own lock.
    pub fn submit(&self, record: impl FnOnce(&Answers, &UnitGrade)) -> bool {
        let mut state = lock(&self.state);
        if state.grade.is_some() {
            return false;
        }
        let groups = self.units.iter().flat_map(|unit| &unit.groups);
        let grade = grade(groups, &state.answers.responses);
        record(&state.answers, &grade);
        state.grade = Some(grade);
        state.revision += 1;
        true
    }

    fn unit_at(&self, index: Num) -> Option<&ExamUnit> {
        self.units.get(usize::try_from(index).ok()?)
    }

    fn group(&self, id: &str) -> Option<&QuestionGroup> {
        let mut groups = self.units.iter().flat_map(|unit| &unit.groups);
        groups.find(|group| group.id == id)
    }

    fn group_of(&self, number: Num) -> Option<&QuestionGroup> {
        let (unit, group, _) = *self.places.get(&number)?;
        Some(&self.units[unit].groups[group])
    }

    fn marker_at(&self, offset: Num) -> Option<&QuestionMarker> {
        let current = self.current()?;
        let mut markers = self.markers.iter();
        let index = markers.position(|marker| marker.numbers.contains(&current))?;
        at(&self.markers, index, offset)
    }

    fn remaining(&self, state: &State) -> Option<f64> {
        let limit = self.time_limit?;
        Some((limit - state.answers.elapsed).max(0.0))
    }

    fn count_answered(&self, state: &State, numbers: &[Num]) -> Num {
        let numbers = numbers.iter();
        numbers
            .filter(|number| !state.response(**number).is_empty())
            .count() as Num
    }

    /// Answers are final after submitting. Returns nothing then.
    fn edit<R>(&self, action: impl FnOnce(&mut State) -> R) -> Option<R> {
        self.change(|state| state.grade.is_none().then(|| action(state)))
    }

    fn change<R>(&self, action: impl FnOnce(&mut State) -> R) -> R {
        let (result, changes) = {
            let mut state = lock(&self.state);
            let result = action(&mut state);
            let changes = std::mem::take(&mut state.changes);
            if changes != SessionChanges::default() {
                state.revision += 1;
            }
            (result, changes)
        };
        if changes != SessionChanges::default() {
            self.listener.tell(changes);
        }
        result
    }
}

/// The element that is `offset` places after another one.
fn at<T>(items: &[T], index: usize, offset: Num) -> Option<&T> {
    items.get(index.checked_add_signed(offset)?)
}

impl State {
    fn response(&self, number: Num) -> &str {
        let response = self.answers.responses.get(&number);
        response.map_or("", String::as_str)
    }

    fn store(&mut self, number: Num, answer: String) {
        if self.response(number) == answer {
            return;
        }
        if answer.is_empty() {
            self.answers.responses.remove(&number);
        } else {
            self.answers.responses.insert(number, answer);
        }
        self.changes.answers = true;
    }

    fn respond(&mut self, number: Num, answer: String) {
        self.set_current(Some(number));
        self.store(number, answer);
    }

    fn place(&mut self, label: String, number: Num, group: &QuestionGroup) {
        let is_reusable =
            matches!(&group.body, QuestionBody::Matching { content } if content.reusable);
        if !is_reusable {
            for other in group.questions.iter().map(|question| question.number) {
                if other != number && self.response(other) == label {
                    self.store(other, String::new());
                }
            }
        }
        self.respond(number, label);
    }

    fn place_option(&mut self, payload: OptionPayload, number: Num, group: &QuestionGroup) -> bool {
        if payload.group_id != group.id {
            return false;
        }
        if let Some(source) = payload.source.filter(|source| *source != number) {
            self.store(source, String::new());
        }
        self.place(payload.label, number, group);
        self.set_picked(None);
        true
    }

    fn is_picked(&self, label: &str, group_id: &str) -> bool {
        let picked = self.picked.as_ref();
        picked.is_some_and(|picked| picked.group_id == group_id && picked.label == label)
    }

    fn chosen_labels(&self, group: &QuestionGroup) -> HashSet<&str> {
        let labels = group.questions.iter();
        let labels = labels.map(|question| self.response(question.number));
        labels.filter(|label| !label.is_empty()).collect()
    }

    fn set_unit(&mut self, index: usize) {
        if index == self.unit_index {
            return;
        }
        self.unit_index = index;
        self.changes.unit = true;
        // It counts the sentences of the unit that was shown.
        self.evidence = None;
    }

    fn set_current(&mut self, number: Option<Num>) {
        self.changes.others |= self.current != number;
        self.current = number;
    }

    fn set_picked(&mut self, option: Option<OptionPayload>) {
        self.changes.others |= self.picked != option;
        self.picked = option;
    }
}
