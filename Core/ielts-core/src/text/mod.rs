//! Rules for texts. All positions count UTF-16 units, as in both apps.

pub(crate) mod characters;
mod note_list;
mod paragraph_content;
mod passage_layout;
mod reading_order;
mod table_layout;
mod text_content;
mod text_span;
mod word_counter;

pub use note_list::{NoteItem, NoteSource, read_notes};
pub use paragraph_content::{ParagraphContent, SentenceSpan, paragraph_content, paragraph_of};
pub use passage_layout::HeadingGap;
pub use reading_order::{ReadingOrder, paragraph_anchor};
pub use table_layout::{CellHeight, CellPlacement, TablePlacement, distribute_widths, row_heights};
pub use text_content::{BLANK_CHARACTER, TextContent, TextPart, text_content};
pub use text_span::TextSpan;
pub use word_counter::count_words;
