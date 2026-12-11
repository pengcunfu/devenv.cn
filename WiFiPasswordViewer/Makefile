# WiFiPasswordViewer - unified command entry
#
# This is a thin facade over the PowerShell tooling in tools/. The build logic
# itself lives in tools/build.ps1 (CMake discovery + preset selection + publish
# verification); this file only unifies the entry points and adds the multi-step
# flows that had no single command before (run, screenshot).
#
# NOTE: keep this file pure ASCII. GNU Make 4.4.1 on mingw64 re-decodes UTF-8
# bytes as GBK, so non-ASCII text in recipes comes out mangled.

# ---------------------------------------------------------------------------
# Windows shell bootstrap
#
# Git for Windows puts sh.exe/rm.exe/mkdir.exe in <Git>\usr\bin, but the
# installer only adds <Git>\cmd (which holds git.exe alone) to PATH. With no
# sh.exe on PATH, GNU Make silently falls back to cmd.exe and every POSIX-style
# recipe breaks - echo prints its own quotes, rm is not found, `if [ ]` fails.
# Probe with make built-ins only (never $(shell ...) - that errors under Git
# Bash and a `2>NUL` redirect leaves a stray NUL file behind).
# ---------------------------------------------------------------------------
ifeq ($(OS),Windows_NT)
  sp       := $(subst ,, )
  GIT_ROOT := $(patsubst %/cmd,%,$(firstword $(filter %/cmd,$(subst ;, ,$(subst \,/,$(PATH))))))
  ifeq ($(wildcard $(GIT_ROOT)/usr/bin/sh.exe),)
    GIT_ROOT := $(firstword $(foreach d,C:/Program$(sp)Files/Git C:/Program$(sp)Files$(sp)(x86)/Git,\
                  $(if $(wildcard $(d)/usr/bin/sh.exe),$(d))))
  endif
  ifneq ($(GIT_ROOT),)
    PATH_SEP := $(if $(findstring ;,$(PATH)),;,:)
    SHELL    := $(GIT_ROOT)/usr/bin/sh.exe
    export PATH := $(GIT_ROOT)/usr/bin$(PATH_SEP)$(PATH)
  endif
endif

# ---------------------------------------------------------------------------
# Configuration
# ---------------------------------------------------------------------------
.DEFAULT_GOAL := help

# release | debug (override: make build CONFIG=debug)
# Keep the comment on its own line: make strips a trailing comment but keeps the
# whitespace before it, so `CONFIG ?= release   # ...` would yield "release   ".
CONFIG    ?= release
PS        := powershell -NoProfile -ExecutionPolicy Bypass -File
BUILD_DIR := build/$(CONFIG)
EXE       := $(BUILD_DIR)/bin/WiFiPasswordViewer.exe
SHOT      := docs/screenshot.png

ifeq ($(CONFIG),debug)
  CFG_FLAG := -Debug
else
  CFG_FLAG :=
endif

.PHONY: help deps build rebuild dist run screenshot icon clean

# ---------------------------------------------------------------------------
# help - the one target that has no command-line equivalent
# ---------------------------------------------------------------------------
help:
	@echo "WiFiPasswordViewer - available commands"
	@echo ""
	@echo "  make deps            Install CMake + w64devkit, generate local presets"
	@echo "  make build           Configure and build ($(CONFIG))"
	@echo "  make rebuild         Wipe the build tree, then build"
	@echo "  make dist            Build, then copy the exe to dist/"
	@echo "  make run             Build, then launch the app"
	@echo "  make screenshot      Build, then render the UI to $(SHOT)"
	@echo "  make icon            Regenerate src/resources/icon.ico"
	@echo "  make clean           Remove build/"
	@echo ""
	@echo "  Append CONFIG=debug to any of the above for a Debug build,"
	@echo "  e.g. make run CONFIG=debug"

# ---------------------------------------------------------------------------
# deps - onboarding: detect CMake, fetch w64devkit, emit CMakeUserPresets.json
# ---------------------------------------------------------------------------
deps:
	@$(PS) tools/install_deps.ps1

# ---------------------------------------------------------------------------
# build - configure + compile + verify, all inside tools/build.ps1
# ---------------------------------------------------------------------------
build:
	@$(PS) tools/build.ps1 $(CFG_FLAG)

# ---------------------------------------------------------------------------
# rebuild - tools/build.ps1 owns the -Clean path (it refuses to delete anything
# outside the repo), so reuse it instead of duplicating the safety check.
# ---------------------------------------------------------------------------
rebuild:
	@$(PS) tools/build.ps1 -Clean $(CFG_FLAG)

# ---------------------------------------------------------------------------
# dist - build + publish to dist/
# ---------------------------------------------------------------------------
dist:
	@$(PS) tools/build.ps1 -Publish $(CFG_FLAG)

# ---------------------------------------------------------------------------
# run - build, then launch (the shell waits for the window to close)
# ---------------------------------------------------------------------------
run: build
	@echo "[ok] launching $(EXE)"
	@$(EXE)

# ---------------------------------------------------------------------------
# screenshot - the project's headless self-check, wired end to end.
# The PNG is removed first so that the existence check below actually proves
# this run produced it, rather than passing on a stale file.
# ---------------------------------------------------------------------------
screenshot: build
	@rm -f $(SHOT)
	@$(EXE) --screenshot $(SHOT)
	@test -f $(SHOT) || { echo "[error] screenshot was not created: $(SHOT)"; exit 1; }
	@echo "[ok] $(SHOT)"

# ---------------------------------------------------------------------------
# icon - regenerate the tracked resource from tools/gen_icon.ps1
# ---------------------------------------------------------------------------
icon:
	@$(PS) tools/gen_icon.ps1

# ---------------------------------------------------------------------------
# clean - build/ only. dist/ holds a published release and is left alone.
# ---------------------------------------------------------------------------
clean:
	@rm -rf build
	@echo "[ok] removed build/"
