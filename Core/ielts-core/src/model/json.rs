//! How JSON is written: with sorted keys and without null fields, so that the same content always gives the same bytes. Older packs come from an encoder that wrote numbers and spaces in the same way.

use serde::{Deserialize, Deserializer, Serialize, de};
use serde_json::Value;

use crate::Num;

pub fn write(value: &impl Serialize) -> Vec<u8> {
    let mut json = Vec::new();
    append(&to_value(value), None, &mut json);
    json
}

/// For files that people read.
pub fn write_pretty(value: &impl Serialize) -> Vec<u8> {
    let mut json = Vec::new();
    append(&to_value(value), Some(0), &mut json);
    json
}

fn to_value(value: &impl Serialize) -> Value {
    serde_json::to_value(value).expect("every type of this library has a form in JSON")
}

/// `depth` is the depth of the lines, or `None` to write everything in one line.
fn append(value: &Value, depth: Option<usize>, json: &mut Vec<u8>) {
    match value {
        Value::Null | Value::Bool(_) => json.extend(value.to_string().bytes()),
        Value::Number(number) => match number.as_f64() {
            Some(float) if number.is_f64() => json.extend(decimal(float).bytes()),
            _ => json.extend(number.to_string().bytes()),
        },
        Value::String(text) => append_text(text, json),
        Value::Array(items) => {
            append_list(b"[]", items, depth, json, |item, depth, json| {
                append(item, depth, json);
            });
        }
        Value::Object(fields) => {
            let mut fields: Vec<_> = fields
                .iter()
                .filter(|(_, value)| !value.is_null())
                .collect();
            fields.sort_unstable_by_key(|(name, _)| *name);
            append_list(b"{}", fields, depth, json, |(name, value), depth, json| {
                append_text(name, json);
                json.extend(if depth.is_some() { " : " } else { ":" }.bytes());
                append(value, depth, json);
            });
        }
    }
}

fn append_text(text: &str, json: &mut Vec<u8>) {
    json.extend(Value::from(text).to_string().bytes());
}

fn append_list<T>(
    brackets: &[u8; 2],
    items: impl IntoIterator<Item = T>,
    depth: Option<usize>,
    json: &mut Vec<u8>,
    append_item: impl Fn(T, Option<usize>, &mut Vec<u8>),
) {
    let start_line = |depth: usize, json: &mut Vec<u8>| {
        json.push(b'\n');
        json.resize(json.len() + 2 * depth, b' ');
    };
    json.push(brackets[0]);
    let mut is_empty = true;
    for item in items {
        if !is_empty {
            json.push(b',');
        }
        is_empty = false;
        if let Some(depth) = depth {
            start_line(depth + 1, json);
        }
        append_item(item, depth.map(|depth| depth + 1), json);
    }
    if let Some(depth) = depth {
        if is_empty {
            json.push(b'\n');
        }
        start_line(depth, json);
    }
    json.push(brackets[1]);
}

/// The shortest form that gives the same number again, such as 82.5, 100 or 1e-05.
fn decimal(number: f64) -> String {
    let is_short = number == 0.0 || (1e-4..=9_007_199_254_740_992.0).contains(&number.abs());
    if is_short {
        return number.to_string();
    }
    let scientific = format!("{number:e}");
    let Some((digits, exponent)) = scientific.split_once('e') else {
        return scientific;
    };
    let (sign, exponent) = match exponent.strip_prefix('-') {
        Some(exponent) => ('-', exponent),
        None => ('+', exponent),
    };
    format!("{digits}e{sign}{exponent:0>2}")
}

/// Every number has to fit into an `int` of C#. This also keeps all sums of them far away from the limits of [`Num`].
pub(super) fn number<'de, D: Deserializer<'de>>(json: D) -> Result<Num, D::Error> {
    let number = i32::deserialize(json)?;
    Num::try_from(number).map_err(de::Error::custom)
}

pub(super) fn optional_number<'de, D: Deserializer<'de>>(json: D) -> Result<Option<Num>, D::Error> {
    let number = Option::<i32>::deserialize(json)?;
    number
        .map(Num::try_from)
        .transpose()
        .map_err(de::Error::custom)
}

pub(super) fn optional_numbers<'de, D: Deserializer<'de>>(
    json: D,
) -> Result<Option<Vec<Num>>, D::Error> {
    let numbers = Option::<Vec<i32>>::deserialize(json)?;
    numbers
        .map(|numbers| numbers.into_iter().map(Num::try_from).collect())
        .transpose()
        .map_err(de::Error::custom)
}

#[cfg(test)]
mod tests {
    use serde_json::json;

    use super::*;

    fn text(json: Vec<u8>) -> String {
        String::from_utf8(json).unwrap()
    }

    #[test]
    fn keys_are_sorted_and_nulls_left_out() {
        let value = json!({"b": 82.0, "a": [], "é": null, "a1": {}, "B": "a/\"\\\u{8}\u{c}\n\r\t\u{1f}\u{0}\u{7f}\u{2028}é😀<>&'", "a 1": [null, true], "10": -3, "9": 0});
        assert_eq!(
            text(write(&value)),
            "{\"10\":-3,\"9\":0,\"B\":\"a/\\\"\\\\\\b\\f\\n\\r\\t\\u001f\\u0000\u{7f}\u{2028}é😀<>&'\",\"a\":[],\"a 1\":[null,true],\"a1\":{},\"b\":82}"
        );
    }

    #[test]
    fn pretty_json_has_one_value_per_line() {
        let value = json!({"a": [], "b": 82.5, "d": {}, "n": [[1, 2], []]});
        assert_eq!(
            text(write_pretty(&value)),
            "{\n  \"a\" : [\n\n  ],\n  \"b\" : 82.5,\n  \"d\" : {\n\n  },\n  \"n\" : [\n    [\n      1,\n      2\n    ],\n    [\n\n    ]\n  ]\n}"
        );
    }

    #[test]
    fn numbers_have_their_shortest_form() {
        for (number, expected) in [
            (0.0, "0"),
            (-0.0, "-0"),
            (0.1, "0.1"),
            (82.5, "82.5"),
            (-2.5, "-2.5"),
            (1.0 / 3.0, "0.3333333333333333"),
            (100.0, "100"),
            (1e15, "1000000000000000"),
            (9_007_199_254_740_992.0, "9007199254740992"),
            (9_007_199_254_740_994.0, "9.007199254740994e+15"),
            (1e16, "1e+16"),
            (1.234_567_890_123_456_8e17, "1.2345678901234568e+17"),
            (0.0001, "0.0001"),
            (0.000_123_45, "0.00012345"),
            (0.000_01, "1e-05"),
            (1.25e-7, "1.25e-07"),
            (5e-324, "5e-324"),
            (f64::MAX, "1.7976931348623157e+308"),
        ] {
            assert_eq!(text(write(&number)), expected);
        }
    }
}
