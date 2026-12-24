//! Where the user is: a section of the sidebar, or an activity that fills the window.

use uuid::Uuid;

use crate::Num;
use crate::localization::text;
use crate::model::Subject;

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, uniffi::Enum)]
pub enum SidebarSection {
    Listening,
    Reading,
    Writing,
    Intensive,
    Spelling,
    Recall,
    Mock,
    History,
    Mistakes,
}

#[uniffi::export]
impl SidebarSection {
    pub fn label(&self) -> String {
        match self {
            Self::Listening => text!("Listening"),
            Self::Reading => text!("Reading"),
            Self::Writing => text!("Writing"),
            Self::Intensive => text!("Intensive Listening"),
            Self::Spelling => text!("Spelling"),
            Self::Recall => text!("Recall"),
            Self::Mock => text!("Mock Exam"),
            Self::History => text!("History"),
            Self::Mistakes => text!("Mistakes"),
        }
    }

    /// For tests of the interface, such as sidebar-reading.
    pub fn identifier(&self) -> String {
        format!("sidebar-{self:?}").to_ascii_lowercase()
    }

    pub fn subject(&self) -> Subject {
        match self {
            Self::Reading => Subject::Reading,
            Self::Writing => Subject::Writing,
            _ => Subject::Listening,
        }
    }

    /// The name of the column with the parts. English in every language.
    pub fn part_title(&self) -> String {
        self.subject().part_name()
    }

    /// Lists the units of the pack, which have question types and are downloaded one by one.
    pub fn uses_exams(&self) -> bool {
        matches!(self, Self::Listening | Self::Reading | Self::Intensive)
    }

    /// The activity that a unit opens in this section.
    pub fn activity(&self, unit_id: String) -> Activity {
        match self {
            Self::Writing => Activity::Writing { unit_id },
            Self::Intensive => Activity::Intensive { unit_id },
            Self::Spelling => Activity::Spelling { unit_id },
            Self::Recall => Activity::Recall { unit_id },
            _ => Activity::Exercise { unit_id },
        }
    }
}

/// A task that fills the window. The sidebar and update notices are hidden while it runs.
#[derive(Debug, Clone, PartialEq, Eq, Hash, uniffi::Enum)]
pub enum Activity {
    /// Continues an unfinished attempt. Without one, reviews the last submitted attempt, or starts the first one.
    Exercise {
        unit_id: String,
    },
    /// Continues an unfinished attempt, or starts a new one.
    Practice {
        unit_id: String,
    },
    /// Continues or reviews a particular attempt.
    Resume {
        attempt_id: Uuid,
    },
    Mock {
        subject: Subject,
        unit_ids: Vec<String>,
    },
    Mistake {
        unit_id: String,
        number: Num,
        response: String,
    },
    Writing {
        unit_id: String,
    },
    WritingMock {
        unit_ids: Vec<String>,
    },
    Intensive {
        unit_id: String,
    },
    Spelling {
        unit_id: String,
    },
    SpellingMistakes,
    Recall {
        unit_id: String,
    },
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::localization::{Language, tests::with_language};

    const SECTIONS: [SidebarSection; 9] = [
        SidebarSection::Listening,
        SidebarSection::Reading,
        SidebarSection::Writing,
        SidebarSection::Intensive,
        SidebarSection::Spelling,
        SidebarSection::Recall,
        SidebarSection::Mock,
        SidebarSection::History,
        SidebarSection::Mistakes,
    ];

    #[test]
    fn every_section_opens_its_own_activity() {
        let unit_id = || "u".to_string();
        for (section, activity) in [
            (
                SidebarSection::Listening,
                Activity::Exercise { unit_id: unit_id() },
            ),
            (
                SidebarSection::Reading,
                Activity::Exercise { unit_id: unit_id() },
            ),
            (
                SidebarSection::Writing,
                Activity::Writing { unit_id: unit_id() },
            ),
            (
                SidebarSection::Intensive,
                Activity::Intensive { unit_id: unit_id() },
            ),
            (
                SidebarSection::Spelling,
                Activity::Spelling { unit_id: unit_id() },
            ),
            (
                SidebarSection::Recall,
                Activity::Recall { unit_id: unit_id() },
            ),
        ] {
            assert_eq!(activity, section.activity(unit_id()));
        }
    }

    #[test]
    fn sections_have_names_for_people_and_for_tests() {
        assert_eq!("sidebar-reading", SidebarSection::Reading.identifier());
        assert_eq!("Intensive Listening", SidebarSection::Intensive.label());
        for section in SECTIONS {
            let chinese = with_language(Language::Chinese, || section.label());
            assert_ne!(chinese, section.label());
        }
    }

    /// The exam is in English, so its words are never translated.
    #[test]
    fn parts_are_called_as_in_the_exam() {
        with_language(Language::Chinese, || {
            let titles = SECTIONS.map(|section| section.part_title());
            assert_eq!(
                [
                    "Part", "Passage", "Task", "Part", "Part", "Part", "Part", "Part", "Part"
                ]
                .map(String::from),
                titles
            );
        });
    }

    #[test]
    fn only_units_of_the_exam_have_question_types() {
        let units: Vec<_> = SECTIONS
            .into_iter()
            .filter(SidebarSection::uses_exams)
            .collect();
        assert_eq!(
            [
                SidebarSection::Listening,
                SidebarSection::Reading,
                SidebarSection::Intensive
            ]
            .as_slice(),
            units
        );
    }
}
