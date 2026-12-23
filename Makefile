# All build commands of IELTS Expert. Products go to build/, which can be deleted at any time.

SHELL := /bin/bash
.SHELLFLAGS := -eu -o pipefail -c

SWIFT ?= $(or $(shell command -v swift),$(lastword $(wildcard $(HOME)/.local/share/swift-*/usr/bin/swift)))
PACK_VERSION ?= $(shell date +%Y.%m.%d)

config = $(shell sed -n 's/^$(1) *= *//p' App/Config.xcconfig)
VERSION := $(call config,MARKETING_VERSION)
REPOSITORY := $(call config,GITHUB_REPOSITORY)
SAMPLE := build/sample/sample.ieltspack
PACK = build/$(shell sed -n 's/.*"file" *: *"\([^"]*\)".*/\1/p' build/latest.json 2>/dev/null)

OFFLINE_DMG := build/IELTS-Expert-Offline-$(VERSION).dmg
STANDARD_DMG := build/IELTS-Expert-$(VERSION).dmg
XCODEBUILD := xcodebuild -project App/IELTSExpert.xcodeproj -scheme IELTSExpert -derivedDataPath build/DerivedData CODE_SIGN_IDENTITY=- $(XCODEBUILD_FLAGS)
# Extra build settings, such as Xcode's compilation cache on GitHub Actions.
XCODEBUILD_FLAGS ?=
# PREBUILT_TESTS=1 runs the products of "make build-tests", possibly from another machine, without building anything.
PREBUILT_TESTS ?=
RUN_TESTS = $(if $(PREBUILT_TESTS),xcodebuild test-without-building -xctestrun $(wildcard build/DerivedData/Build/Products/*.xctestrun),$(XCODEBUILD) test) -destination 'platform=macOS'
# Set APP=<path> to package an app that is already built; Xcode is not needed then.
BUILT_APP := build/DerivedData/Build/Products/Release/IELTS Expert.app
APP ?= $(BUILT_APP)

.PHONY: help pack sample test test-pack build-tests test-app test-ui app offline standard release version require-mac require-pack require-bucket

help:
	@echo "make pack      build the question pack and latest.json from data/ (PACK_VERSION=$(PACK_VERSION))"
	@echo "make sample    build a small sample pack with original content, for development and tests without data/"
	@echo "make test      run all tests; test-pack, test-app and test-ui run them separately"
	@echo "make offline   build the offline DMG (needs a Mac and an existing question pack)"
	@echo "make standard  build the DMG without a pack, which opens a file or the online pack (needs a Mac)"
	@echo "make release   build the standard DMG and create a draft GitHub release (run by GitHub Actions when a version tag is pushed)"

pack:
	"$(SWIFT)" build --package-path Pack -c release --product ieltspack
	Pack/.build/release/ieltspack build data -o build --version $(PACK_VERSION)
	Pack/.build/release/ieltspack verify "build/IELTS-Expert-$(PACK_VERSION).ieltspack"

sample:
	@mkdir -p $(dir $(SAMPLE))
	"$(SWIFT)" run --package-path Pack ieltspack sample "$(abspath $(SAMPLE))"

test: test-pack $(if $(filter Darwin,$(shell uname)),test-app test-ui)

test-pack:
	"$(SWIFT)" test --package-path Pack

build-tests: require-mac
	$(XCODEBUILD) -destination 'platform=macOS' build-for-testing

test-app: require-mac
	rm -rf build/UnitTests.xcresult
	$(RUN_TESTS) -only-testing:IELTSExpertTests -resultBundlePath build/UnitTests.xcresult

# UI tests control the mouse and keyboard and use the sample pack by default; set TEST_PACK to test a real pack.
# UI_TESTS runs only the given tests, for example UI_TESTS="testTrainingModules".
# A test that takes longer than five minutes hangs. Xcode then records what every process was doing and goes on with the next test.
TEST_PACK ?= $(SAMPLE)
UI_TESTS ?=
test-ui: require-mac $(if $(PREBUILT_TESTS),,$(if $(filter $(SAMPLE),$(TEST_PACK)),sample))
	rm -rf build/UITests.xcresult
	TEST_RUNNER_PACK_PATH="$(abspath $(TEST_PACK))" $(RUN_TESTS) $(if $(UI_TESTS),$(UI_TESTS:%=-only-testing:IELTSExpertUITests/PracticeFlowTests/%),-only-testing:IELTSExpertUITests) -test-timeouts-enabled YES -default-test-execution-time-allowance 300 -resultBundlePath build/UITests.xcresult

require-mac:
	@[[ "$$(uname)" == Darwin ]] || { echo "This step needs a Mac"; exit 1; }

require-bucket:
	@[[ -n "$(call config,PACK_BASE_URL)" ]] || { echo "Set PACK_BASE_URL in App/Config.xcconfig first"; exit 1; }

require-pack:
	@[[ -f "$(PACK)" ]] || { echo "No question pack in build/. Run make pack first, or copy the pack and latest.json from another machine"; exit 1; }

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
	cp App/DMG/*.txt "$$stage/"; \
	rm -f "$(1)"; \
	hdiutil create -quiet -volname "IELTS Expert" -srcfolder "$$stage" -fs APFS -format ULFO "$(1)"; \
	hdiutil verify -quiet "$(1)"; \
	ls -lh "$(1)"
endef

offline: require-pack app
	$(call make_dmg,$(OFFLINE_DMG),$(PACK))

standard: app
	@[[ -n "$(call config,PACK_BASE_URL)" ]] || echo "Note: PACK_BASE_URL is empty in App/Config.xcconfig, so this app can only open packs from files"
	$(call make_dmg,$(STANDARD_DMG),)

version:
	@echo "$(VERSION)"

release: require-bucket standard
	@[[ -n "$(REPOSITORY)" ]] || { echo "Set GITHUB_REPOSITORY in App/Config.xcconfig first"; exit 1; }
	sed -n '/^## $(VERSION)$$/,/^## /{/^## /d;p;}' CHANGELOG.md > build/release-notes.md
	@[[ -s build/release-notes.md ]] || { echo "CHANGELOG.md has no entry for $(VERSION)"; exit 1; }
	gh release create "v$(VERSION)" --repo "$(REPOSITORY)" --draft --title "IELTS Expert $(VERSION)" --notes-file build/release-notes.md "$(STANDARD_DMG)"
	@echo "Draft created. Upload the offline DMG and the question pack to the bucket first, then publish the release on GitHub."
