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
ONLINE_DMG := build/IELTS-Expert-Online-$(VERSION).dmg
XCODEBUILD := xcodebuild -project App/IELTSExpert.xcodeproj -scheme IELTSExpert -derivedDataPath build/DerivedData CODE_SIGN_IDENTITY=-
# Set APP=<path> to package an app that is already built; Xcode is not needed then.
BUILT_APP := build/DerivedData/Build/Products/Release/IELTS Expert.app
APP ?= $(BUILT_APP)

.PHONY: help pack sample test test-pack test-app test-ui app offline online release version require-mac require-pack

help:
	@echo "make pack      由 data/ 生成题库包和 latest.json（PACK_VERSION=$(PACK_VERSION)）"
	@echo "make sample    生成自编内容的小样例包，没有 data/ 时用于开发和测试"
	@echo "make test      运行全部测试；也可单独运行 test-pack、test-app、test-ui"
	@echo "make offline   生成离线版 DMG（需要 Mac 和已有的题库包）"
	@echo "make online    生成在线版 DMG（需要 Mac）"
	@echo "make release   生成在线版 DMG 并创建 GitHub Release 草稿（推送版本标签时由 GitHub Actions 运行）"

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

test-app: require-mac
	rm -rf build/UnitTests.xcresult
	$(XCODEBUILD) -destination 'platform=macOS' -only-testing:IELTSExpertTests -resultBundlePath build/UnitTests.xcresult test

# UI tests control the mouse and keyboard and use the sample pack by default; set TEST_PACK to test a real pack.
# UI_TESTS runs only the given tests, for example UI_TESTS="testTrainingModules".
TEST_PACK ?= $(SAMPLE)
UI_TESTS ?=
test-ui: require-mac $(if $(filter $(SAMPLE),$(TEST_PACK)),sample)
	rm -rf build/UITests.xcresult
	TEST_RUNNER_PACK_PATH="$(abspath $(TEST_PACK))" $(XCODEBUILD) -destination 'platform=macOS' $(if $(UI_TESTS),$(UI_TESTS:%=-only-testing:IELTSExpertUITests/PracticeFlowTests/%),-only-testing:IELTSExpertUITests) -resultBundlePath build/UITests.xcresult test

require-mac:
	@[[ "$$(uname)" == Darwin ]] || { echo "这一步需要在 Mac 上运行"; exit 1; }

require-pack:
	@[[ -f "$(PACK)" ]] || { echo "build/ 中没有题库包，请先运行 make pack 或从其他机器拷贝题库包和 latest.json"; exit 1; }

app: require-mac
ifeq ($(APP),$(BUILT_APP))
	$(XCODEBUILD) -configuration Release ARCHS="arm64 x86_64" ONLY_ACTIVE_ARCH=NO build
endif
	@[[ -d "$(APP)" ]] || { echo "找不到 App：$(APP)"; exit 1; }

# The make 3.81 that ships with macOS ignores .SHELLFLAGS, so repeat the set inside the recipe.
# $(1) output file  $(2) question pack to include, may be empty
# With a Developer ID, replace "--sign -" with the certificate name, add --options runtime, then run notarytool and stapler on the DMG.
define make_dmg
	set -euo pipefail; stage=$$(mktemp -d build/stage.XXXXXX); trap 'rm -rf "$$stage"' EXIT; \
	cp -Rc "$(APP)" "$$stage/"; \
	if [[ -n "$(2)" ]]; then cp -c "$(2)" "$$stage/IELTS Expert.app/Contents/Resources/IELTS-Expert.ieltspack"; fi; \
	codesign --force --sign - "$$stage/IELTS Expert.app"; \
	codesign --verify --deep --strict "$$stage/IELTS Expert.app"; \
	ln -s /Applications "$$stage/应用程序"; \
	cp "App/DMG/首次打开说明.txt" "$$stage/"; \
	rm -f "$(1)"; \
	hdiutil create -quiet -volname "IELTS Expert" -srcfolder "$$stage" -fs APFS -format ULFO "$(1)"; \
	hdiutil verify -quiet "$(1)"; \
	ls -lh "$(1)"
endef

offline: require-pack app
	$(call make_dmg,$(OFFLINE_DMG),$(PACK))

online: app
	@[[ -n "$(call config,PACK_BASE_URL)" ]] || { echo "请先在 App/Config.xcconfig 填写 PACK_BASE_URL"; exit 1; }
	$(call make_dmg,$(ONLINE_DMG),)

version:
	@echo "$(VERSION)"

release: online
	@[[ -n "$(REPOSITORY)" ]] || { echo "请先在 App/Config.xcconfig 填写 GITHUB_REPOSITORY"; exit 1; }
	sed -n '/^## $(VERSION)$$/,/^## /{/^## /d;p;}' CHANGELOG.md > build/release-notes.md
	@[[ -s build/release-notes.md ]] || { echo "CHANGELOG.md 中没有 $(VERSION) 的说明"; exit 1; }
	gh release create "v$(VERSION)" --repo "$(REPOSITORY)" --draft --title "IELTS Expert $(VERSION)" --notes-file build/release-notes.md "$(ONLINE_DMG)"
	@echo "草稿已创建。请先把离线版 DMG 和题库包传到存储桶，再到 GitHub 正式发布。"
