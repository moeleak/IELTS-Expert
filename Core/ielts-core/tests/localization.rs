//! The language and the catalogs belong to the whole process, so this test has one of its own.

use ielts_core::PackError;
use ielts_core::localization::{
    Language, LocalizedArgument, answer_state, language, register_catalog, set_language, translate,
    translate_error,
};

const WINDOWS: &str = include_str!(concat!(
    env!("CARGO_MANIFEST_DIR"),
    "/../../Windows/Bridge/Resources/Windows.xcstrings"
));

#[test]
fn an_app_sets_the_language_and_adds_its_own_texts() {
    let own = r#"{ "sourceLanguage": "en", "version": "1.0", "strings": {
        "Highlight": { "localizations": { "zh-Hans": { "stringUnit": { "state": "translated", "value": "标记" } } } },
        "Answered": {} } }"#;
    let text = |key: &str| translate(key.into(), vec![]);
    assert_eq!(Language::English, language());
    assert_eq!("Highlight", text("Highlight"));

    set_language(Language::Chinese);
    assert_eq!(Language::Chinese, language());
    assert_eq!("高亮", text("Highlight"));
    assert_eq!(
        "这不是有效的 .ieltspack 文件。",
        PackError::NotAPack.to_string()
    );

    let only_on_windows = "Exit Full Screen";
    assert_eq!(only_on_windows, text(only_on_windows));
    assert!(register_catalog(WINDOWS.into()));
    assert_eq!("退出全屏", text(only_on_windows));
    assert!(register_catalog(own.into()));
    assert_eq!("标记", text("Highlight"), "the app knows better");
    assert_eq!(
        "已答",
        answer_state(true, false),
        "an entry without a translation doesn't hide another one"
    );
    assert_eq!("标记", translate_error("Highlight".into(), vec![]));
    let arguments = vec![LocalizedArgument::Integer { value: 1234 }];
    assert_eq!("1,234 题", translate("%lld questions".into(), arguments));
}
