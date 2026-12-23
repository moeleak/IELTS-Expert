# AGENTS.md

Rules for everyone, human or agent, who changes this repository.

## Folders

- `macOS/` holds the Mac app and `Windows/` the Windows app. What only one of them needs belongs there.
- `Shared/` holds what belongs to both: version, addresses, translations, the drawing of the icon and the download instructions for the release page. What changed in a version goes into `CHANGELOG.md`.
- `Pack/` holds the question pack format, the core library in Swift and the command line tool.

## Commits

- Write commit messages in English and follow [Conventional Commits](https://www.conventionalcommits.org/), for example `feat(exam): add a notes panel` or `fix(annotation): anchor the popover to the selection`.

## Code

- Write all code comments in English.
- Write interface text in English in the code. Add the Chinese translation to a string catalog:
  - `Shared/Strings/Localizable.xcstrings` for both apps, and for texts that only the Mac app uses
  - `Shared/Strings/PackError.xcstrings` for error messages of the core library, looked up by their English text
  - `macOS/IELTSExpert/Resources/InfoPlist.xcstrings` for file type names on the Mac
  - `Windows/Core/Resources/Windows.xcstrings` for texts that only the Windows app uses
- The computer-delivered exam style stays in English in every language. Use `Text(verbatim:)` there when the same text is translated elsewhere.
- `Windows/Core` follows the Swift code in `Pack/` and `macOS/` file by file. When you change a rule on one side, change the other as well.

## Boundaries

- Screenshots in `docs/images/` show made-up questions, never the real ones.
- `data/` holds the original question data. It is read-only and must never be committed, and neither may question packs or anything else in `build/`.
- Never put keys or tokens in the app or in `Shared/Config.xcconfig`.

## Checks

- `make test-pack` tests the core library on Linux or macOS.
- `make test-windows-core` tests the core library of the Windows app on any system. The Windows app itself is built and tested by GitHub Actions.
- `make test-app` and `make test-ui` need a Mac with Xcode. GitHub Actions runs them on each push to `main`, and the Windows checks when `Windows/`, `Pack/` or `Shared/` changed.
- `nix develop` provides the tools for these commands, except Xcode.
