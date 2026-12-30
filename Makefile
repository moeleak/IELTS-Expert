# All build commands of IELTS Expert. Products go to build/, which can be deleted at any time.

SHELL := /bin/bash
.SHELLFLAGS := -eu -o pipefail -c

SWIFT ?= $(or $(shell command -v swift),$(lastword $(wildcard $(HOME)/.local/share/swift-*/usr/bin/swift)))
CARGO ?= cargo
PACK_VERSION ?= $(shell date +%Y.%m.%d)

config = $(shell sed -n 's/^$(1) *= *//p' Shared/Config.xcconfig)
VERSION := $(call config,MARKETING_VERSION)
REPOSITORY := $(call config,GITHUB_REPOSITORY)
SAMPLE := build/sample/sample.ieltspack
PACK = build/$(shell sed -n 's/.*"file" *: *"\([^"]*\)".*/\1/p' build/latest.json 2>/dev/null)

OFFLINE_DMG := build/IELTS-Expert-Offline-$(VERSION).dmg
STANDARD_DMG := build/IELTS-Expert-$(VERSION).dmg
XCODEBUILD := xcodebuild -project macOS/IELTSExpert.xcodeproj -scheme IELTSExpert -derivedDataPath build/DerivedData CODE_SIGN_IDENTITY=- $(XCODEBUILD_FLAGS)
# Extra build settings, such as Xcode's compilation cache on GitHub Actions.
XCODEBUILD_FLAGS ?=
# PREBUILT_TESTS=1 runs the products of "make build-tests", possibly from another machine, without building anything.
PREBUILT_TESTS ?=
RUN_TESTS = $(if $(PREBUILT_TESTS),xcodebuild test-without-building -xctestrun $(wildcard build/DerivedData/Build/Products/*.xctestrun),$(XCODEBUILD) test) -destination 'platform=macOS'
# Set APP=<path> to package an app that is already built; Xcode is not needed then.
BUILT_APP := build/DerivedData/Build/Products/Release/IELTS Expert.app
APP ?= $(BUILT_APP)

WINDOWS_RELEASE := build/release-windows
# A local, trusted CI artifact may be supplied for packaging without another download.
WINDOWS_SETUP ?=
SETUP := IELTS-Expert-$(VERSION)-Setup.exe

.PHONY: help pack sample test test-core test-windows-core core core-release test-mac-core build-tests test-app test-ui app offline standard release release-files release-windows release-files-windows version require-mac require-pack

help:
	@echo "make pack      build the question pack and latest.json from data/ (PACK_VERSION=$(PACK_VERSION))"
	@echo "make sample    build a small sample pack with original content, for development and tests without data/"
	@echo "make test      run all tests; test-core, test-mac-core, test-app and test-ui run them separately"
	@echo "make core      build the core library for the Mac app; needed once before the project is opened in Xcode, and after each change in Core/"
	@echo "make test-mac-core  test the classes between the core library and the Mac app (Linux or Mac)"
	@echo "make test-windows-core  test the classes between the core library and the Windows app (needs .NET 10)"
	@echo "make offline   build the offline DMG (needs a Mac and an existing question pack)"
	@echo "make standard  build the DMG without a pack, which opens a file or the online pack (needs a Mac)"
	@echo "make release-files  package and sign the Mac installers and update feeds in build/release (needs the signing Mac)"
	@echo "make release   do the same and create a draft GitHub release with these files"
	@echo "make release-files-windows  get the Windows installer from GitHub Actions and split the pack for it (needs Linux)"
	@echo "make release-windows  do the same and add these files to the draft that make release created"

# Cargo finds its settings only from inside this folder. On a Mac the tool shares its crates with the library inside the app.
PACK_TOOL = cd Core && $(CARGO) run --quiet $(if $(filter Darwin,$(shell uname)),--profile app) --package ieltspack --

pack:
	$(PACK_TOOL) build "$(abspath data)" -o "$(abspath build)" --version $(PACK_VERSION)
	$(PACK_TOOL) verify "$(abspath build)/IELTS-Expert-$(PACK_VERSION).ieltspack"

sample:
	@mkdir -p $(dir $(SAMPLE))
	$(PACK_TOOL) sample "$(abspath $(SAMPLE))"

test: test-core test-mac-core $(if $(filter Darwin,$(shell uname)),test-app test-ui)

test-core:
	cd Core && $(CARGO) test --workspace

# The folder matters: global.json there chooses the SDK and the test runner. The build of the bridge also calls Cargo.
test-windows-core:
	cd Windows && dotnet test --project Bridge.Tests

# The library in Rust for the Mac app and its Swift side: for this Mac only, or for Apple silicon and Intel. Both do nothing when nothing has changed; the app gets the one that was built last.
core:
	CARGO="$(CARGO)" macOS/Core/build.sh debug

core-release:
	CARGO="$(CARGO)" macOS/Core/build.sh release

test-mac-core: core sample
	"$(SWIFT)" test --package-path macOS/Core --scratch-path build/core/swift

build-tests: require-mac core
	$(XCODEBUILD) -destination 'platform=macOS' build-for-testing

test-app: require-mac $(if $(PREBUILT_TESTS),,core)
	rm -rf build/UnitTests.xcresult
	$(RUN_TESTS) -only-testing:IELTSExpertTests -resultBundlePath build/UnitTests.xcresult

# UI tests control the mouse and keyboard and use the sample pack by default; set TEST_PACK to test a real pack.
# UI_TESTS runs only the given tests, for example UI_TESTS="testTrainingModules".
# A test that takes longer than five minutes hangs. Xcode then records what every process was doing and goes on with the next test.
TEST_PACK ?= $(SAMPLE)
UI_TESTS ?=
test-ui: require-mac $(if $(PREBUILT_TESTS),,core $(if $(filter $(SAMPLE),$(TEST_PACK)),sample))
	rm -rf build/UITests.xcresult
	TEST_RUNNER_PACK_PATH="$(abspath $(TEST_PACK))" $(RUN_TESTS) $(if $(UI_TESTS),$(UI_TESTS:%=-only-testing:IELTSExpertUITests/PracticeFlowTests/%),-only-testing:IELTSExpertUITests) -test-timeouts-enabled YES -default-test-execution-time-allowance 300 -resultBundlePath build/UITests.xcresult

require-mac:
	@[[ "$$(uname)" == Darwin ]] || { echo "This step needs a Mac"; exit 1; }

require-pack:
	@[[ -f "$(PACK)" ]] || { echo "No question pack in build/. Run make pack first, or copy the pack and latest.json from another machine"; exit 1; }

ifeq ($(APP),$(BUILT_APP))
app: core-release
endif
app: require-mac
ifeq ($(APP),$(BUILT_APP))
	$(XCODEBUILD) -configuration Release ARCHS="arm64 x86_64" ONLY_ACTIVE_ARCH=NO build
endif
	@[[ -d "$(APP)" ]] || { echo "App not found: $(APP)"; exit 1; }

# The make 3.81 that ships with macOS ignores .SHELLFLAGS, so repeat the set inside the recipe.
# $(1) output file  $(2) question pack to include, may be empty
# /bin/cp can clone files; the cp of Nix, which may come first in PATH, can't.
# With a Developer ID, replace "--sign -" with the certificate name, add --options runtime, then run notarytool and stapler on the DMG.
define make_dmg
	set -euo pipefail; stage=$$(mktemp -d build/stage.XXXXXX); trap 'rm -rf "$$stage"' EXIT; \
	/bin/cp -Rc "$(APP)" "$$stage/"; \
	if [[ -n "$(2)" ]]; then /bin/cp -c "$(2)" "$$stage/IELTS Expert.app/Contents/Resources/IELTS-Expert.ieltspack"; fi; \
	codesign --force --sign - "$$stage/IELTS Expert.app"; \
	codesign --verify --deep --strict "$$stage/IELTS Expert.app"; \
	ln -s /Applications "$$stage/Applications"; \
	cp macOS/DMG/*.txt "$$stage/"; \
	rm -f "$(1)"; \
	hdiutil create -quiet -volname "IELTS Expert" -srcfolder "$$stage" -fs APFS -format ULFO "$(1)"; \
	hdiutil verify -quiet "$(1)"; \
	ls -lh "$(1)"
endef

offline: require-pack app
	$(call make_dmg,$(OFFLINE_DMG),$(PACK))

standard: app
	@[[ -n "$(call config,PACK_BASE_URL)" ]] || echo "Note: PACK_BASE_URL is empty in Shared/Config.xcconfig, so this app can only open packs from files"
	$(call make_dmg,$(STANDARD_DMG),)

version:
	@echo "$(VERSION)"

# GitHub accepts files below 2 GiB. macOS 26 and later open a DMG that was split like this as usual, as long as its files are in the same folder.
# The Finder of macOS 15 can't, but hdiutil attach can.
# The standard DMG is only added when the online pack has an address.
release-files: offline $(if $(call config,PACK_BASE_URL),standard)
	rm -rf build/release; mkdir -p build/release
	hdiutil segment -quiet -segmentSize 1900m -o "build/release/$(basename $(notdir $(OFFLINE_DMG)))" "$(OFFLINE_DMG)"
	$(if $(call config,PACK_BASE_URL),/bin/cp -c "$(STANDARD_DMG)" build/release/)
	{ echo "## 更新内容"; sed -n '/^## $(VERSION)$$/,/^## /{/^## /d;p;}' CHANGELOG.md; sed 's/{VERSION}/$(VERSION)/g' Shared/release-notes.md; } > build/release-notes.md
	@grep -q '^- ' build/release-notes.md || { echo "CHANGELOG.md has no entry for $(VERSION)"; exit 1; }
	python3 macOS/Updates/sign.py "$(APP)" "$(VERSION)" "$(call config,CURRENT_PROJECT_VERSION)" "$(REPOSITORY)" $(if $(WINDOWS_SETUP),--windows-setup "$(WINDOWS_SETUP)")
	cd build/release && shasum -a 256 * > SHA256SUMS.txt
	ls -lh build/release

release:
	@[[ -n "$(REPOSITORY)" ]] || { echo "Set GITHUB_REPOSITORY in Shared/Config.xcconfig first"; exit 1; }
	$(if $(WINDOWS_SETUP),$(MAKE) release-files, $(MAKE) fetch-setup && $(MAKE) release-files WINDOWS_SETUP="$(WINDOWS_RELEASE)/$(SETUP)")
	@test -f build/release/windows-update.json
	gh release create "v$(VERSION)" --repo "$(REPOSITORY)" --target "$$(git rev-parse HEAD)" --draft --title "IELTS Expert $(VERSION)" --notes-file build/release-notes.md build/release/*
	@echo "Draft created. Check it on GitHub, then publish it."

# GitHub Actions builds and tests the installer. Both Windows editions use it: the offline edition is the installer with the parts of the pack next to it.
# A part has to be smaller than 2 GiB. The installer looks for .001, .002 and so on, and compares their size with the header of the pack.
.PHONY: fetch-setup
fetch-setup:
	rm -rf $(WINDOWS_RELEASE); mkdir -p $(WINDOWS_RELEASE)
	run=$$(gh run list --repo "$(REPOSITORY)" --workflow windows.yml --commit "$$(git rev-parse HEAD)" --status success --limit 1 --json databaseId --jq '.[].databaseId'); \
	[[ -n "$$run" ]] || { echo "GitHub Actions hasn't finished the Windows installer of this commit. If it wasn't started, run: gh workflow run windows.yml --ref <branch>"; exit 1; }; \
	gh run download "$$run" --repo "$(REPOSITORY)" --name IELTS-Expert-Setup --dir $(WINDOWS_RELEASE)
	@[[ -f "$(WINDOWS_RELEASE)/$(SETUP)" ]] || { echo "The installer of GitHub Actions is not version $(VERSION)"; exit 1; }

release-files-windows: require-pack fetch-setup
	split --bytes=1900M --numeric-suffixes=1 --suffix-length=3 "$(PACK)" "$(WINDOWS_RELEASE)/$(notdir $(PACK))."
	cd $(WINDOWS_RELEASE) && sha256sum * > SHA256SUMS-Windows.txt
	ls -lh $(WINDOWS_RELEASE)

# Every release needs the files of both systems, because each app looks for its installer in the latest release.
release-windows: release-files-windows
	@draft=$$(gh release view "v$(VERSION)" --repo "$(REPOSITORY)" --json isDraft,targetCommitish,assets --jq '"\(.isDraft) \(.targetCommitish) \(any(.assets[]; .name | endswith(".dmg")))"') || { echo "Run make release on a Mac first"; exit 1; }; \
	[[ "$$draft" == "true $$(git rev-parse HEAD) true" ]] || { echo "Release v$(VERSION) has to be a draft of this commit with a DMG, but it is: $$draft"; exit 1; }
	gh release download "v$(VERSION)" --repo "$(REPOSITORY)" --pattern windows-update.json -O - | python3 -c 'import json, hashlib, pathlib, sys; p = pathlib.Path(sys.argv[1]); m = json.load(sys.stdin); sys.exit(0 if m["file"] == p.name and m["sha256"] == hashlib.sha256(p.read_bytes()).hexdigest() else "The Windows installer does not match the signed manifest.")' "$(WINDOWS_RELEASE)/$(SETUP)"
	gh release upload "v$(VERSION)" --repo "$(REPOSITORY)" $(WINDOWS_RELEASE)/*
	@echo "Added. Check the draft on GitHub, then publish it."
