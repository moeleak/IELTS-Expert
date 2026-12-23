use std::collections::{HashMap, VecDeque};

use anyhow::{Context, Result};

use crate::USAGE;

/// Everything that starts with "-" is an option and takes the next argument as its value.
pub struct Arguments {
    positional: VecDeque<String>,
    options: HashMap<String, String>,
}

impl Arguments {
    pub fn new(raw: impl IntoIterator<Item = String>) -> Self {
        let (mut positional, mut options) = (VecDeque::new(), HashMap::new());
        let mut raw = raw.into_iter();
        while let Some(argument) = raw.next() {
            if argument.starts_with('-') {
                options.insert(argument, raw.next().unwrap_or_default());
            } else {
                positional.push_back(argument);
            }
        }
        Self {
            positional,
            options,
        }
    }

    pub fn next(&mut self) -> Option<String> {
        self.positional.pop_front()
    }

    pub fn required(&mut self, name: &str) -> Result<String> {
        self.next()
            .with_context(|| format!("Missing argument: {name}\n{USAGE}"))
    }

    pub fn option(&self, name: &str) -> Option<&str> {
        self.options.get(name).map(String::as_str)
    }

    pub fn required_option(&self, name: &str) -> Result<&str> {
        let value = self.option(name).filter(|value| !value.is_empty());
        value.with_context(|| format!("Missing option: {name}\n{USAGE}"))
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn options_may_stand_anywhere() {
        let raw = [
            "build",
            "-o",
            "build",
            "data",
            "--version",
            "1.0",
            "--min-app",
        ];
        let mut arguments = Arguments::new(raw.map(String::from));
        assert_eq!(arguments.next().as_deref(), Some("build"));
        assert_eq!(arguments.required("data directory").unwrap(), "data");
        assert_eq!(arguments.required_option("-o").unwrap(), "build");
        assert_eq!(arguments.option("--version"), Some("1.0"));
        assert_eq!(arguments.option("--min-app"), Some(""));
        for error in [
            arguments.required("pack").unwrap_err(),
            arguments
                .required_option("--min-app")
                .map(drop)
                .unwrap_err(),
            arguments.required_option("--other").map(drop).unwrap_err(),
        ] {
            let error = error.to_string();
            assert!(error.starts_with("Missing ") && error.ends_with(USAGE));
        }
    }
}
