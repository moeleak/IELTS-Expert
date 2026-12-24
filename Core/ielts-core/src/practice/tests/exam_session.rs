use super::super::exam_session::{Answers, SessionStart};
use super::*;
use crate::model::{Question, QuestionGroup};
use crate::testing::{completion, group, matching, multi_choice, question, unit};
use crate::text::HeadingGap;

fn people(is_reusable: bool) -> QuestionGroup {
    let questions = vec![question(1, &["A"]), question(2, &["B"])];
    group("m", matching(is_reusable, false), questions)
}

fn other() -> QuestionGroup {
    group("o", matching(false, false), vec![question(3, &["A"])])
}

/// Two answers, B and D.
fn choices(first: Num) -> QuestionGroup {
    let questions = vec![question(first, &["B"]), question(first + 1, &["D"])];
    group("c", multi_choice(), questions)
}

/// A session with one unit for each list of groups.
fn session(units: Vec<Vec<QuestionGroup>>) -> ExamSession {
    started(units, SessionStart::default())
}

fn started(units: Vec<Vec<QuestionGroup>>, start: SessionStart) -> ExamSession {
    let units = units.into_iter().zip(["a", "b"]);
    ExamSession::new(units.map(|(groups, id)| unit(id, groups)).collect(), start)
}

fn payload(label: &str, group: &str, source: Option<Num>) -> OptionPayload {
    OptionPayload {
        group_id: group.into(),
        label: label.into(),
        source,
    }
}

fn answers(session: &ExamSession) -> String {
    let responses = session.state().responses;
    let mut answers: Vec<_> = responses
        .iter()
        .map(|(number, answer)| format!("{number}{answer}"))
        .collect();
    answers.sort();
    answers.join(" ")
}

fn submit(session: &ExamSession) -> Num {
    assert!(session.submit(|_, _| {}));
    session.score().unwrap().0
}

// MARK: Answering

#[test]
fn moving_an_option_clears_its_old_gap() {
    let once = session(vec![vec![people(false)]]);
    once.place("A".into(), 1);
    once.place("A".into(), 2);
    assert_eq!(answers(&once), "2A");
    let again = session(vec![vec![people(true)]]);
    again.place("A".into(), 2);
    again.place("A".into(), 1);
    assert_eq!(answers(&again), "1A 2A");
}

#[test]
fn dragged_options_stay_in_their_group() {
    let session = session(vec![vec![people(true), choices(3)]]);
    assert!(session.place_option(payload("A", "m", None), 1));
    let picked = payload("A", "m", Some(1));
    session.set_picked(Some(picked.clone()));
    assert!(session.place_option(picked, 2));
    assert_eq!(
        (answers(&session).as_str(), session.state().picked),
        ("2A", None)
    );
    let option = payload("A", "m", None);
    assert!(session.can_place(&option, 1) && !session.can_place(&option, 3));
    assert!(!session.place_option(option.clone(), 3));
    assert!(!session.place_option(option, 99));
    // Dropped where it came from.
    assert!(session.place_option(payload("A", "m", Some(2)), 2));
    assert_eq!(answers(&session), "2A");
    submit(&session);
    let option = payload("B", "m", None);
    assert!(!session.can_place(&option, 1) && !session.place_option(option, 1));
}

#[test]
fn options_move_with_two_clicks() {
    let session = session(vec![vec![people(false), other()]]);
    let tap = |label: &str| session.tap_option(label.into(), "m".into());
    tap("A");
    assert!(session.is_picked("A", "m") && !session.is_picked("A", "o"));
    tap("A");
    assert_eq!(session.state().picked, None, "a second click puts it back");

    tap("A");
    session.tap_gap(1);
    assert_eq!(
        (answers(&session).as_str(), session.state().picked),
        ("1A", None)
    );
    // From one gap to another.
    session.tap_gap(1);
    assert_eq!(session.state().picked, Some(payload("A", "m", Some(1))));
    session.tap_gap(2);
    assert_eq!(
        (answers(&session).as_str(), session.state().picked),
        ("2A", None)
    );
    // An option of another group isn't put down.
    tap("B");
    session.tap_gap(3);
    let state = session.state();
    assert_eq!(
        (answers(&session).as_str(), state.picked, state.current),
        ("2A", None, Some(3))
    );
}

#[test]
fn dragging_back_to_the_list_clears_the_gap() {
    let session = session(vec![vec![people(false), other()]]);
    session.place("A".into(), 1);
    let from_list = payload("A", "m", None);
    assert!(!session.can_return(&from_list, "m"));
    let from_gap = payload("A", "m", Some(1));
    assert!(!session.can_return(&from_gap, "o"));
    session.return_option(&from_gap, "o");
    assert!(session.is_answered(1));
    session.return_option(&from_gap, "m");
    assert!(!session.is_answered(1));
}

#[test]
fn a_second_click_clears_only_in_the_native_appearance() {
    let session = session(vec![vec![people(false)]]);
    for (label, can_clear, expected) in [
        ("A", false, "1A"),
        ("A", false, "1A"),
        ("B", true, "1B"),
        ("B", true, ""),
    ] {
        session.choose(1, label.into(), can_clear);
        assert_eq!(answers(&session), expected);
    }
}

#[test]
fn multiple_choice_stops_at_its_limit_and_is_graded_as_a_set() {
    let session = session(vec![vec![choices(3)]]);
    for label in ["D", "A", "C"] {
        session.toggle(label.into(), "c");
    }
    assert_eq!(session.chosen_labels("c"), ["A", "D"]);
    assert!(session.can_toggle("A", "c") && !session.can_toggle("B", "c"));
    session.toggle("A".into(), "c");
    session.toggle("B".into(), "c");
    assert_eq!(submit(&session), 2);
    session.toggle("B".into(), "c");
    session.toggle_flag(3);
    session.choose(3, "B".into(), true);
    session.type_text("A".into(), 3, true);
    session.respond(3, None);
    assert_eq!(
        session.chosen_labels("c"),
        ["B", "D"],
        "answers are final after submitting"
    );
    assert!(session.state().flagged.is_empty());
    assert!(!session.submit(|_, _| panic!("it was already submitted")));
}

#[test]
fn review_marks_right_and_wrong_options() {
    let responses = [(1, "C"), (2, "B"), (4, "D"), (5, "A")];
    let start = SessionStart {
        answers: Answers {
            responses: responses
                .map(|(number, answer)| (number, answer.into()))
                .into(),
            ..Answers::default()
        },
        ..SessionStart::default()
    };
    let session = started(vec![vec![people(false), choices(4)]], start);
    assert_eq!(
        session.mark("A", 1),
        OptionMark::None,
        "not before submitting"
    );
    assert!(session.can_toggle("D", "c"));
    assert!(!session.can_toggle("C", "c"), "the maximum is chosen");
    submit(&session);
    assert!(!session.can_toggle("D", "c"));
    let marks = |number, labels: &[&str]| -> Vec<_> {
        labels
            .iter()
            .map(|label| session.mark(label, number))
            .collect()
    };
    use OptionMark::{Correct, None, Wrong};
    assert_eq!(marks(1, &["A", "B", "C"]), [Correct, None, Wrong]);
    assert_eq!(marks(2, &["A", "B", "C"]), [None, Correct, None]);
    // The order of the answers doesn't matter in multiple choice.
    for number in [4, 5] {
        assert_eq!(
            marks(number, &["A", "B", "C", "D"]),
            [Wrong, Correct, None, Correct]
        );
    }
    assert_eq!(marks(9, &["A"]), [None]);
}

#[test]
fn current_question_follows_the_cursor() {
    let session = session(vec![vec![people(false), choices(3)]]);
    let write = |text: &str, has_cursor| session.type_text(text.into(), 1, has_cursor);
    let shown = || (session.current().unwrap(), answers(&session));
    write("one", true);
    // Tab: the next field takes the cursor, then the previous one writes its text again.
    session.set_current(Some(2));
    write("one", false);
    assert_eq!(shown(), (2, "1one".into()));
    // The previous field finishes the text of an input method only when it loses the cursor.
    write("ones", false);
    assert_eq!(shown(), (2, "1ones".into()));
    // Unchanged text doesn't take the current question away from one without a field.
    session.set_current(Some(3));
    write("ones", true);
    assert_eq!(session.current(), Some(3));
    write("", true);
    assert_eq!(shown(), (1, String::new()));
    session.set_current(Some(3));
    session.move_from(1, 1);
    assert_eq!(session.current(), Some(2));
}

// MARK: Navigation

#[test]
fn navigation_crosses_units() {
    let session = session(vec![vec![people(false)], vec![choices(3)]]);
    session.go_to(2);
    let request = FocusRequest {
        number: Some(2),
        serial: 1,
    };
    assert_eq!(session.state().focus_request, request);
    session.move_by(1);
    assert_eq!((session.unit_index(), session.current()), (1, Some(3)));
    session.move_by(5);
    session.move_by(-7);
    session.go_to(12);
    assert_eq!(session.current(), Some(3));
    session.show_unit(0);
    assert_eq!(session.current(), Some(1));
    session.show_unit(7);
    session.show_unit(-1);
    assert_eq!(session.unit_index(), 0);
}

#[test]
fn arrows_move_by_marker() {
    let session = session(vec![vec![people(false), choices(3)]]);
    assert!(!session.can_step(-1));
    session.step(1);
    session.step(1);
    assert_eq!(session.current(), Some(3));
    assert!(!session.can_step(1));
    session.set_current(Some(4));
    session.step(-1);
    assert_eq!(session.current(), Some(2));
    session.set_current(None);
    session.step(1);
    assert!(!session.can_step(1) && session.current().is_none());
}

#[test]
fn questions_are_found_on_the_page() {
    let session = session(vec![vec![people(false), choices(4)]]);
    let places = [2, 4, 5, 9].map(|number| session.place_of(number));
    assert_eq!(places, [Some(2), Some(4), Some(4), None]);
    assert!(!session.shows_option_letters("m") && !session.shows_option_letters("?"));
}

#[test]
fn headings_are_chosen_in_the_passage() {
    let mut heading = question(4, &["i"]);
    heading.paragraph = Some(2);
    let headings = group("h", matching(false, true), vec![heading]);
    let session = session(vec![vec![people(false)], vec![headings]]);
    assert!(session.is_in_passage("h"));
    assert!(!session.is_in_passage("m") && !session.is_in_passage("?"));
    let gap = HeadingGap {
        paragraph: 2,
        group_id: "h".into(),
        number: 4,
    };
    assert_eq!(session.heading_gaps(1), [gap]);
    assert!(session.heading_gaps(0).is_empty() && session.heading_gaps(2).is_empty());
}

#[test]
fn marker_is_answered_when_all_its_numbers_are() {
    let session = session(vec![vec![people(false), choices(3)], vec![]]);
    let marker = session.markers(0).pop().unwrap();
    session.toggle("A".into(), "c");
    assert!(!session.is_marker_answered(&marker));
    session.toggle("B".into(), "c");
    assert!(session.is_marker_answered(&marker));
    assert_eq!(
        (session.answered_count_in(0), session.answered_count()),
        (2, 2)
    );
    assert_eq!(
        (session.answered_count_in(1), session.answered_count_in(2)),
        (0, 0)
    );
    assert!(session.markers(1).is_empty() && session.markers(-1).is_empty());
}

#[test]
fn evidence_can_be_shown_again_and_ends_with_the_unit() {
    let located = Question {
        evidence: Some(vec![4, 6]),
        ..question(1, &["a"])
    };
    let first = group("g", completion(), vec![located, question(2, &["a"])]);
    let session = session(vec![vec![first], vec![choices(3)]]);
    session.locate(2);
    assert_eq!(session.state().evidence, None);
    session.locate(1);
    session.locate(1);
    let evidence = session.state().evidence.unwrap();
    assert_eq!((evidence.first, evidence.last, evidence.serial), (4, 6, 2));
    session.show_unit(1);
    assert_eq!(session.state().evidence, None);
    // A question of another unit does the same.
    session.show_unit(0);
    session.locate(1);
    assert_eq!(
        session.state().evidence.unwrap().serial,
        3,
        "it is a new request"
    );
    session.go_to(2);
    assert!(session.state().evidence.is_some());
    session.go_to(3);
    assert_eq!(session.state().evidence, None);
}

// MARK: Time and changes

#[test]
fn time_limit_ends_the_exam() {
    let start = SessionStart {
        is_mock: true,
        time_limit: Some(10.0),
        answers: Answers {
            elapsed: 7.0,
            ..Answers::default()
        },
        ..SessionStart::default()
    };
    let session = started(vec![vec![choices(1)]], start);
    assert!(!session.advance(2.0));
    assert_eq!(session.state().remaining, Some(1.0));
    assert!(session.advance(2.0));
    assert_eq!(session.state().remaining, Some(0.0));
    submit(&session);
    assert!(!session.advance(2.0));
    assert_eq!(session.elapsed(), 11.0);
}

/// An action may change several things. Whoever owns the session hears of it once, when all of them are done.
#[test]
fn one_action_is_reported_once_and_only_when_something_changed() {
    let session = Arc::new(session(vec![vec![people(false)], vec![choices(3)]]));
    let log = Arc::new(Mutex::new(Vec::new()));
    session.listen({
        let (session, log) = (Arc::downgrade(&session), log.clone());
        move |changes| {
            // The lock isn't held any more.
            let answers = answers(&session.upgrade().unwrap());
            lock(&log).push((changes.answers, changes.unit, changes.others, answers));
        }
    });
    let mut revisions = Changes::of(|| session.revision());
    let mut take = || {
        let log = std::mem::take(&mut *lock(&log));
        assert_eq!(revisions.take() as usize, log.len());
        log
    };
    session.place("A".into(), 1);
    assert_eq!(take(), [(true, false, false, "1A".into())]);
    session.place_option(payload("A", "m", Some(1)), 2);
    assert_eq!(take(), [(true, false, true, "2A".into())]);
    session.place("A".into(), 2);
    session.type_text("A".into(), 2, true);
    session.set_current(Some(2));
    session.set_picked(None);
    session.show_unit(0);
    assert_eq!(take(), []);
    session.go_to(3);
    assert_eq!(take(), [(false, true, true, "2A".into())]);
    session.go_to(3);
    assert_eq!(take(), [(false, false, true, "2A".into())]);
    session.toggle("A".into(), "c");
    assert_eq!(take(), [(true, false, false, "2A 3A".into())]);
}
