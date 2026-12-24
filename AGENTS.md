# AGENTS.md

Rules for everyone, human or agent, who changes this repository.

## Folders

- `Core/` holds the logic of both apps in Rust: `ielts-core` is the library with the question pack format, grading, exercises, records, downloads and updates, `ieltspack` the command line tool for question packs, and `bindgen` writes the Swift and C# code that calls the library.
- `macOS/` holds the Mac app and `Windows/` the Windows app: the interface, and what only one system needs. `macOS/Core` and `Windows/Bridge` are thin classes between the library and the views.
- `Shared/` holds what belongs to both: version, addresses, translations, the drawing of the icon and the download instructions for the release page. What changed in a version goes into `CHANGELOG.md`.

## Commits

- Write commit messages in English and follow [Conventional Commits](https://www.conventionalcommits.org/), for example `feat(exam): add a notes panel` or `fix(annotation): anchor the popover to the selection`.

## Code

- Write all code comments in English.
- Write interface text in English in the code. Add the Chinese translation to a string catalog:
  - `Shared/Strings/Localizable.xcstrings` for both apps, and for texts that only the Mac app uses
  - `Shared/Strings/PackError.xcstrings` for error messages of the core library, looked up by their English text
  - `macOS/IELTSExpert/Resources/InfoPlist.xcstrings` for file type names on the Mac
  - `Windows/Bridge/Resources/Windows.xcstrings` for texts that only the Windows app uses
- The computer-delivered exam style stays in English in every language. Use `Text(verbatim:)` there when the same text is translated elsewhere.
- Rules belong into `Core/`, never into an app. `macOS/Core` and `Windows/Bridge` only pass on calls and changes.
- Never change the models in `macOS/IELTSExpert/Storage/EarlierRecords.swift`. They describe the records that earlier versions have written.

## Boundaries

- Screenshots in `docs/images/` show made-up questions, never the real ones.
- The Swift and C# code that `bindgen` writes is a build product and must not be committed.
- `data/` holds the original question data. It is read-only and must never be committed, and neither may question packs or anything else in `build/`.
- Never put keys or tokens in the app or in `Shared/Config.xcconfig`.

## Checks

- `make test-core` tests the core library and the command line tool on Linux or macOS. GitHub Actions also runs `cargo fmt --all --check` and `cargo clippy --workspace --all-targets -- -D warnings` in `Core/`.
- `make test-mac-core` tests `macOS/Core` on Linux or macOS and needs Swift.
- `make test-windows-core` tests `Windows/Bridge` on any system. The Windows app itself is built and tested by GitHub Actions.
- `make test-app` and `make test-ui` need a Mac with Xcode. GitHub Actions runs them on each push to `main`, and the Windows checks when `Windows/`, `Core/` or `Shared/` changed.
- `nix develop` provides the tools for these commands, except Xcode, and Swift and a C compiler on Linux.
