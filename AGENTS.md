# AGENTS.md

Rules for everyone, human or agent, who changes this repository.

## Commits

- Write commit messages in English and follow [Conventional Commits](https://www.conventionalcommits.org/), for example `feat(exam): add a notes panel` or `fix(annotation): anchor the popover to the selection`.

## Code

- Write all code comments in English.
- Write interface text in English in the code. Add the Chinese translation to the string catalogs in `App/IELTSExpert/Resources/`:
  - `Localizable.xcstrings` for the app
  - `PackError.xcstrings` for error messages of the core library, looked up by their English text
  - `InfoPlist.xcstrings` for file type names

  The Windows app reads the same catalogs. Texts that only it uses go to `Windows/Core/Resources/Windows.xcstrings`.
- The computer-delivered exam style stays in English in every language. Use `Text(verbatim:)` there when the same text is translated elsewhere.
- `Windows/Core` follows the Swift code file by file. When you change a rule on one side, change the other as well.

## Boundaries

- Screenshots in `docs/images/` show made-up questions, never the real ones.
- `data/` holds the original question data. It is read-only and must never be committed, and neither may question packs or anything else in `build/`.
- Never put keys or tokens in the app or in `App/Config.xcconfig`.

## Checks

- `make test-pack` tests the core library on Linux or macOS.
- `make test-windows-core` tests the core library of the Windows app on any system. The Windows app itself is built and tested by GitHub Actions.
- `make test-app` and `make test-ui` need a Mac with Xcode. GitHub Actions runs everything on each push to `main`.
- `nix develop` provides the tools for these commands, except Xcode.
