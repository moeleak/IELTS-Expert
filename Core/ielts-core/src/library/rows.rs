use std::cmp::Ordering;
use std::collections::{BTreeSet, HashMap, HashSet};

use super::LibraryContent;
use super::search::{SortKey, folded};
use crate::Num;
use crate::localization::{join_list, text};
use crate::model::Subject;
use crate::navigation::SidebarSection;
use crate::storage::{Attempt, RecordStore};

#[derive(Debug, Clone, Copy, Default, PartialEq, Eq, Hash, PartialOrd, Ord, uniffi::Enum)]
pub enum RowStatus {
    #[default]
    New,
    InProgress,
    Done,
}

#[uniffi::export]
impl RowStatus {
    pub fn label(&self) -> String {
        match self {
            Self::New => text!("Not Started"),
            Self::InProgress => text!("In Progress"),
            Self::Done => text!("Completed"),
        }
    }
}

/// A row of the library, shared by all sections.
#[derive(Debug, Clone, Default, PartialEq, uniffi::Record)]
pub struct LibraryRow {
    pub id: String,
    pub title: String,
    /// Empty when there is none.
    pub title_zh: String,
    /// The part, passage or task; 0 when the pack doesn't say.
    pub part: Num,
    /// The question types, or the category of a writing task.
    pub kinds_label: String,
    pub count: Num,
    /// In percent.
    pub accuracy: Option<f64>,
    pub status: RowStatus,
    /// The latest score, such as "8/10".
    pub result: String,
    pub is_downloaded: bool,
}

/// Filters of the list.
#[derive(Debug, Clone, Default, PartialEq, Eq, uniffi::Record)]
pub struct LibraryFilter {
    #[uniffi(default = "")]
    pub query: String,
    /// The id of a collection.
    #[uniffi(default)]
    pub album: Option<String>,
    #[uniffi(default)]
    pub part: Option<Num>,
    #[uniffi(default)]
    pub kind: Option<String>,
    #[uniffi(default)]
    pub status: Option<RowStatus>,
}

#[uniffi::export]
impl LibraryFilter {
    /// Whether anything but the search text hides rows.
    pub fn is_active(&self) -> bool {
        self.album.is_some() || self.part.is_some() || self.kind.is_some() || self.status.is_some()
    }

    /// Keeps the search text.
    pub fn cleared(&self) -> Self {
        Self {
            query: self.query.clone(),
            ..Self::default()
        }
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, uniffi::Enum)]
pub enum LibraryColumn {
    Title,
    Part,
    Kind,
    Accuracy,
    Status,
}

/// The order of the list. Rows that are equal in this column are sorted by part and title.
#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Record)]
pub struct LibraryOrder {
    pub column: LibraryColumn,
    pub is_descending: bool,
}

impl Default for LibraryOrder {
    fn default() -> Self {
        Self {
            column: LibraryColumn::Part,
            is_descending: false,
        }
    }
}

#[uniffi::export]
impl LibraryOrder {
    /// A click on a header sorts by it; another click reverses the order.
    pub fn clicked(&self, column: LibraryColumn) -> Self {
        Self {
            column,
            is_descending: column == self.column && !self.is_descending,
        }
    }
}

/// What the menu of the filters offers.
#[derive(Debug, Clone, Default, PartialEq, Eq, uniffi::Record)]
pub struct FilterChoices {
    /// Empty when there is nothing to choose.
    pub albums: Vec<FilterAlbum>,
    pub parts: Vec<FilterPart>,
    pub kinds: Vec<String>,
}

#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct FilterAlbum {
    pub id: String,
    pub title: String,
}

#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct FilterPart {
    pub part: Num,
    pub title: String,
}

/// The rows of one section, as they were when somebody asked for them.
///
/// The app takes the rows once. After that it only asks which of them to show, so that typing into the search field stays quick.
#[derive(Debug, uniffi::Object)]
pub struct LibraryRows {
    rows: Vec<LibraryRow>,
    /// For the rows in the same places.
    details: Vec<Details>,
    choices: FilterChoices,
    has_misspelled_words: bool,
}

/// What decides whether a row is shown and where.
#[derive(Debug)]
struct Details {
    kinds: Vec<String>,
    albums: HashSet<String>,
    /// Both titles as the search compares them.
    titles: [String; 2],
    /// The places of the title and the question types among those of all rows. Equal ones have the same place.
    title_rank: usize,
    kinds_rank: usize,
}

#[uniffi::export]
impl LibraryRows {
    /// All rows, also those that the filters hide.
    pub fn rows(&self) -> Vec<LibraryRow> {
        self.rows.clone()
    }

    /// The places of the rows to show, in their order.
    pub fn arranged(&self, filter: &LibraryFilter, order: LibraryOrder) -> Vec<Num> {
        self.arranged_by_all(filter, &[order])
    }

    /// The same for a table that keeps the headers that were clicked before: rows that are equal in the first column are sorted by the second one, and so on.
    pub fn arranged_by_all(&self, filter: &LibraryFilter, orders: &[LibraryOrder]) -> Vec<Num> {
        let query = folded(filter.query.trim());
        let mut places: Vec<_> = (0..self.rows.len())
            .filter(|place| self.includes(*place, filter, &query))
            .collect();
        places.sort_unstable_by(|a, b| self.compare(*a, *b, orders));
        places.into_iter().map(|place| place as Num).collect()
    }

    pub fn choices(&self) -> FilterChoices {
        self.choices.clone()
    }

    /// Whether there are words to practise again. Only the section of the spelling sets asks for it.
    pub fn has_misspelled_words(&self) -> bool {
        self.has_misspelled_words
    }
}

impl LibraryRows {
    /// Reads the rows of a section from the catalog and the records.
    pub fn read(
        section: SidebarSection,
        content: &LibraryContent,
        store: &RecordStore,
        downloaded_units: &HashSet<String>,
    ) -> Self {
        let mut has_misspelled_words = false;
        let items = match section {
            SidebarSection::Writing => writing(content, store),
            SidebarSection::Spelling => {
                let (items, has_mistakes) = spelling(content, store);
                has_misspelled_words = has_mistakes;
                items
            }
            SidebarSection::Recall => recall(content),
            _ => exams(section.subject(), content, store, downloaded_units),
        };
        let albums = if section.uses_exams() || section == SidebarSection::Writing {
            choices_of_albums(section.subject(), content)
        } else {
            Vec::new()
        };
        Self {
            has_misspelled_words,
            ..Self::new(&section.part_title(), items, albums)
        }
    }

    fn new(part_title: &str, items: Vec<Item>, albums: Vec<FilterAlbum>) -> Self {
        let choices = FilterChoices {
            albums,
            parts: choices_of_parts(part_title, &items),
            kinds: choices_of_kinds(&items),
        };
        let mut rows = Vec::with_capacity(items.len());
        let mut details = Vec::with_capacity(items.len());
        for item in items {
            let row = LibraryRow {
                kinds_label: join_list(item.kinds.clone()),
                ..item.row
            };
            details.push(Details {
                kinds: item.kinds,
                albums: item.albums,
                titles: [folded(&row.title), folded(&row.title_zh)],
                title_rank: 0,
                kinds_rank: 0,
            });
            rows.push(row);
        }
        let titles = ranks(rows.iter().map(|row| row.title.as_str()));
        let kinds = ranks(rows.iter().map(|row| row.kinds_label.as_str()));
        for ((details, title), kinds) in details.iter_mut().zip(titles).zip(kinds) {
            (details.title_rank, details.kinds_rank) = (title, kinds);
        }
        Self {
            rows,
            details,
            choices,
            has_misspelled_words: false,
        }
    }

    fn includes(&self, place: usize, filter: &LibraryFilter, query: &str) -> bool {
        let (row, details) = (&self.rows[place], &self.details[place]);
        let is_in = |album| details.albums.contains(album);
        filter.album.as_ref().is_none_or(is_in)
            && filter.part.is_none_or(|part| part == row.part)
            && (filter.kind.as_ref()).is_none_or(|kind| details.kinds.contains(kind))
            && filter.status.is_none_or(|status| status == row.status)
            && details.titles.iter().any(|title| title.contains(query))
    }

    fn compare(&self, a: usize, b: usize, orders: &[LibraryOrder]) -> Ordering {
        let (first, second) = (&self.rows[a], &self.rows[b]);
        let (a, b) = (&self.details[a], &self.details[b]);
        // Rows without data come before all others.
        let accuracy = |row: &LibraryRow| row.accuracy.unwrap_or(-1.0);
        let by_column = |column| match column {
            LibraryColumn::Title => a.title_rank.cmp(&b.title_rank),
            LibraryColumn::Part => first.part.cmp(&second.part),
            LibraryColumn::Kind => a.kinds_rank.cmp(&b.kinds_rank),
            LibraryColumn::Accuracy => accuracy(first).total_cmp(&accuracy(second)),
            LibraryColumn::Status => first.status.cmp(&second.status),
        };
        let mut by_orders = orders.iter().map(|order| {
            let result = by_column(order.column);
            if order.is_descending {
                result.reverse()
            } else {
                result
            }
        });
        by_orders
            .find(|result| result.is_ne())
            .unwrap_or(Ordering::Equal)
            .then_with(|| by_column(LibraryColumn::Part))
            .then_with(|| by_column(LibraryColumn::Title))
            .then_with(|| first.id.cmp(&second.id))
    }
}

/// A row and what the filters need to know about it.
#[derive(Debug, Default)]
struct Item {
    row: LibraryRow,
    kinds: Vec<String>,
    albums: HashSet<String>,
}

fn exams(
    subject: Subject,
    content: &LibraryContent,
    store: &RecordStore,
    downloaded_units: &HashSet<String>,
) -> Vec<Item> {
    let attempts = store.attempts();
    // Attempts are sorted newest first; only the latest of each unit counts.
    let mut latest: HashMap<&str, &Attempt> = HashMap::new();
    for attempt in attempts.iter().filter(|attempt| !attempt.is_mock) {
        for id in &attempt.unit_ids {
            latest.entry(id).or_insert(attempt);
        }
    }
    let mut albums = albums(subject, content);
    let exams = content.catalog().exams.iter();
    let rows = exams.filter(|exam| exam.subject == subject).map(|exam| {
        let attempt = latest.get(exam.id.as_str());
        let submitted = attempt.filter(|attempt| attempt.is_submitted());
        Item {
            row: LibraryRow {
                id: exam.id.clone(),
                title: exam.title.clone(),
                title_zh: exam.title_zh.clone().unwrap_or_default(),
                part: exam.part,
                count: exam.question_count,
                accuracy: exam.average_accuracy,
                status: match attempt {
                    None => RowStatus::New,
                    Some(attempt) if attempt.is_submitted() => RowStatus::Done,
                    Some(_) => RowStatus::InProgress,
                },
                result: submitted.map_or_else(String::new, |attempt| {
                    format!("{}/{}", attempt.correct, attempt.total)
                }),
                is_downloaded: downloaded_units.contains(&exam.id),
                ..LibraryRow::default()
            },
            kinds: exam.kinds.iter().map(|kind| kind.label()).collect(),
            albums: albums.remove(exam.id.as_str()).unwrap_or_default(),
        }
    });
    rows.collect()
}

fn writing(content: &LibraryContent, store: &RecordStore) -> Vec<Item> {
    let mut status = HashMap::new();
    for essay in store.essays().into_iter().filter(|essay| !essay.is_mock) {
        // An open draft counts more than finished versions.
        if essay.is_submitted() {
            status.entry(essay.unit_id).or_insert(RowStatus::Done);
        } else {
            status.insert(essay.unit_id, RowStatus::InProgress);
        }
    }
    let mut albums = albums(Subject::Writing, content);
    let rows = content.catalog().writing.iter().map(|task| Item {
        row: LibraryRow {
            id: task.id.clone(),
            title: task.title.clone(),
            title_zh: task.title_zh.clone().unwrap_or_default(),
            part: task.task,
            count: 1,
            status: status.get(&task.id).copied().unwrap_or_default(),
            ..LibraryRow::default()
        },
        kinds: vec![task.category.label()],
        albums: albums.remove(task.id.as_str()).unwrap_or_default(),
    });
    rows.collect()
}

/// The rows, and whether a word of any set was misspelled.
fn spelling(content: &LibraryContent, store: &RecordStore) -> (Vec<Item>, bool) {
    let records = store.spelling();
    // How many words of each set were tried, and how many of them are right now.
    let mut mastered: HashMap<&str, Num> = HashMap::new();
    for record in &records {
        *mastered.entry(&record.unit_id).or_default() += Num::from(record.is_mastered);
    }
    let rows = content.catalog().spelling.iter().map(|set| {
        let mastered = mastered.get(set.id.as_str());
        Item {
            row: LibraryRow {
                id: set.id.clone(),
                title: set.title.clone(),
                title_zh: set.title_zh.clone().unwrap_or_default(),
                part: set.part.unwrap_or_default(),
                count: set.item_count,
                status: match mastered {
                    None => RowStatus::New,
                    Some(mastered) if *mastered >= set.item_count => RowStatus::Done,
                    Some(_) => RowStatus::InProgress,
                },
                result: mastered.map_or_else(String::new, |mastered| {
                    format!("{mastered}/{}", set.item_count)
                }),
                ..LibraryRow::default()
            },
            kinds: vec![set.subject.label()],
            ..Item::default()
        }
    });
    let has_mistakes = records.iter().any(|record| !record.is_mastered);
    (rows.collect(), has_mistakes)
}

fn recall(content: &LibraryContent) -> Vec<Item> {
    let rows = content.catalog().recall.iter().map(|document| Item {
        row: LibraryRow {
            id: document.id.clone(),
            title: document.title.clone(),
            title_zh: document.title_zh.clone().unwrap_or_default(),
            part: document.part.unwrap_or_default(),
            count: document.item_count,
            ..LibraryRow::default()
        },
        kinds: vec![document.subject.label()],
        ..Item::default()
    });
    rows.collect()
}

/// The collections of each unit.
fn albums(subject: Subject, content: &LibraryContent) -> HashMap<&str, HashSet<String>> {
    let mut albums: HashMap<_, HashSet<_>> = HashMap::new();
    let all = content.catalog().albums.iter();
    for album in all.filter(|album| album.subject == subject) {
        for unit in &album.unit_ids {
            albums
                .entry(unit.as_str())
                .or_default()
                .insert(album.id.clone());
        }
    }
    albums
}

/// A single collection is no choice.
fn choices_of_albums(subject: Subject, content: &LibraryContent) -> Vec<FilterAlbum> {
    let albums = content.catalog().albums.iter();
    let albums: Vec<_> = albums
        .filter(|album| album.subject == subject)
        .map(|album| FilterAlbum {
            id: album.id.clone(),
            title: album.title.clone(),
        })
        .collect();
    if albums.len() > 1 { albums } else { Vec::new() }
}

fn choices_of_parts(part_title: &str, items: &[Item]) -> Vec<FilterPart> {
    let parts: BTreeSet<_> = items.iter().map(|item| item.row.part).collect();
    let choices = parts.into_iter().map(|part| FilterPart {
        part,
        title: if part == 0 {
            text!("Unspecified")
        } else {
            format!("{part_title} {part}")
        },
    });
    choices.collect()
}

fn choices_of_kinds(items: &[Item]) -> Vec<String> {
    let kinds: HashSet<_> = items.iter().flat_map(|item| &item.kinds).collect();
    let mut kinds: Vec<_> = kinds.into_iter().cloned().collect();
    kinds.sort_by_cached_key(|kind| SortKey::new(kind));
    kinds
}

/// The place of each text among all of them.
fn ranks<'a>(texts: impl Iterator<Item = &'a str>) -> Vec<usize> {
    let texts: Vec<_> = texts.collect();
    let mut sorted = texts.clone();
    sorted.sort_unstable();
    sorted.dedup();
    sorted.sort_by_cached_key(|text| SortKey::new(text));
    let ranks: HashMap<_, _> = sorted.into_iter().zip(0..).collect();
    texts.iter().map(|text| ranks[text]).collect()
}

#[cfg(test)]
mod tests {
    use super::*;

    fn item(title: &str, part: Num) -> Item {
        Item {
            row: LibraryRow {
                id: title.into(),
                title: title.into(),
                part,
                ..LibraryRow::default()
            },
            kinds: vec!["Matching".into()],
            albums: ["a".into()].into(),
        }
    }

    fn rows(items: Vec<Item>) -> LibraryRows {
        LibraryRows::new("Part", items, Vec::new())
    }

    fn titles(rows: &LibraryRows, filter: &LibraryFilter, order: LibraryOrder) -> String {
        let places = rows.arranged(filter, order).into_iter();
        let titles: Vec<_> = places
            .map(|place| rows.rows[place as usize].title.as_str())
            .collect();
        titles.join(", ")
    }

    #[test]
    fn rows_are_sorted_as_people_expect() {
        let with_accuracy = |title, part, accuracy| {
            let mut item = item(title, part);
            item.row.accuracy = Some(accuracy);
            item
        };
        let rows = rows(vec![
            item("Test 10", 1),
            item("test 9", 1),
            with_accuracy("Zoo", 1, 50.0),
            with_accuracy("Ärger", 2, 70.0),
            item("Bus", 2),
        ]);
        let sorted = |column, is_descending| {
            let order = LibraryOrder {
                column,
                is_descending,
            };
            titles(&rows, &LibraryFilter::default(), order)
        };
        assert_eq!(
            titles(&rows, &LibraryFilter::default(), LibraryOrder::default()),
            "test 9, Test 10, Zoo, Ärger, Bus"
        );
        assert_eq!(
            sorted(LibraryColumn::Part, true),
            "Ärger, Bus, test 9, Test 10, Zoo",
            "rows of the same part stay in order"
        );
        assert_eq!(
            sorted(LibraryColumn::Title, false),
            "Ärger, Bus, test 9, Test 10, Zoo"
        );
        assert_eq!(
            sorted(LibraryColumn::Title, true),
            "Zoo, Test 10, test 9, Bus, Ärger"
        );
        assert_eq!(
            sorted(LibraryColumn::Accuracy, true),
            "Ärger, Zoo, test 9, Test 10, Bus"
        );
        assert_eq!(
            sorted(LibraryColumn::Accuracy, false),
            "test 9, Test 10, Bus, Zoo, Ärger",
            "rows without data come first"
        );
    }

    #[test]
    fn headers_that_were_clicked_before_still_count() {
        let with = |title, part, status, accuracy| Item {
            row: LibraryRow {
                status,
                accuracy,
                ..item(title, part).row
            },
            ..Item::default()
        };
        let rows = rows(vec![
            with("a", 1, RowStatus::Done, Some(50.0)),
            with("b", 2, RowStatus::Done, Some(90.0)),
            with("c", 2, RowStatus::New, None),
            with("d", 2, RowStatus::Done, Some(50.0)),
        ]);
        let order = |column, is_descending| LibraryOrder {
            column,
            is_descending,
        };
        let sorted = |orders: &[LibraryOrder]| {
            let places = rows.arranged_by_all(&LibraryFilter::default(), orders);
            let titles = places.into_iter().map(|place| &rows.rows[place as usize]);
            titles.map(|row| row.title.as_str()).collect::<String>()
        };
        let status = order(LibraryColumn::Status, true);
        let accuracy = order(LibraryColumn::Accuracy, false);
        assert_eq!(sorted(&[status]), "abdc");
        assert_eq!(sorted(&[status, accuracy]), "adbc");
        let part = order(LibraryColumn::Part, true);
        assert_eq!(sorted(&[status, accuracy, part]), "dabc");
        assert_eq!(sorted(&[accuracy, part]), "cdab");
        assert_eq!(sorted(&[]), "abcd", "the usual order");
    }

    #[test]
    fn question_types_and_the_status_can_be_sorted_too() {
        let with = |title, kinds: &[&str], status| Item {
            row: LibraryRow {
                status,
                ..item(title, 1).row
            },
            kinds: kinds.iter().copied().map(String::from).collect(),
            ..Item::default()
        };
        let rows = rows(vec![
            with("a", &["Matching"], RowStatus::Done),
            with("b", &["Headings", "Matching"], RowStatus::New),
            with("c", &["Headings"], RowStatus::InProgress),
        ]);
        let sorted = |column| {
            titles(
                &rows,
                &LibraryFilter::default(),
                LibraryOrder::default().clicked(column),
            )
        };
        assert_eq!(sorted(LibraryColumn::Kind), "c, b, a");
        assert_eq!(sorted(LibraryColumn::Status), "b, c, a");
        assert_eq!(rows.rows()[1].kinds_label, "Headings, Matching");
        assert_eq!(rows.choices().kinds, ["Headings", "Matching"]);
    }

    #[test]
    fn a_second_click_on_a_header_reverses_the_order() {
        let order = LibraryOrder::default();
        let title = order.clicked(LibraryColumn::Title);
        assert_eq!(title.column, LibraryColumn::Title);
        assert!(!title.is_descending);
        assert!(title.clicked(LibraryColumn::Title).is_descending);
        assert_eq!(
            title
                .clicked(LibraryColumn::Title)
                .clicked(LibraryColumn::Title),
            title
        );
        assert!(order.clicked(LibraryColumn::Part).is_descending);
    }

    #[test]
    fn the_search_ignores_case_and_accents() {
        let mut item = item("A café in town", 1);
        item.row.title_zh = "镇上的咖啡馆".into();
        let rows = rows(vec![item]);
        for (query, is_found) in [
            ("cafe", true),
            ("CAFÉ", true),
            ("咖啡", true),
            ("", true),
            ("  ", true),
            (" town ", true),
            ("tea", false),
            ("town镇", false),
        ] {
            let filter = LibraryFilter {
                query: query.into(),
                ..LibraryFilter::default()
            };
            let shown = rows.arranged(&filter, LibraryOrder::default());
            assert_eq!(!shown.is_empty(), is_found, "{query}");
            assert!(!filter.is_active());
        }
    }

    #[test]
    fn filters_combine() {
        let mut item = item("Test", 2);
        item.row.status = RowStatus::Done;
        let rows = rows(vec![item]);
        let includes =
            |filter: &LibraryFilter| !rows.arranged(filter, LibraryOrder::default()).is_empty();
        let all = LibraryFilter {
            query: String::new(),
            album: Some("a".into()),
            part: Some(2),
            kind: Some("Matching".into()),
            status: Some(RowStatus::Done),
        };
        assert!(includes(&all));
        let none = LibraryFilter::default;
        for filter in [
            LibraryFilter {
                album: Some("b".into()),
                ..none()
            },
            LibraryFilter {
                part: Some(1),
                ..none()
            },
            LibraryFilter {
                kind: Some("Completion".into()),
                ..none()
            },
            LibraryFilter {
                status: Some(RowStatus::New),
                ..none()
            },
        ] {
            assert!(filter.is_active());
            assert!(!includes(&filter));
            let filter = LibraryFilter {
                query: "test".into(),
                ..filter
            };
            let cleared = filter.cleared();
            assert!(includes(&cleared) && !cleared.is_active());
            assert_eq!(cleared.query, "test");
        }
    }

    #[test]
    fn parts_without_a_number_have_a_name() {
        let rows = rows(vec![
            item("a", 10),
            item("b", 0),
            item("c", 9),
            item("d", 9),
        ]);
        let titles: Vec<_> = rows
            .choices()
            .parts
            .into_iter()
            .map(|part| part.title)
            .collect();
        assert_eq!(titles, ["Unspecified", "Part 9", "Part 10"]);
    }
}
