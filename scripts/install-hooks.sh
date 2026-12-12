#!/usr/bin/env bash
set -euo pipefail

HOOK_BIN="${SEEKINWARD_HOOK_BIN:-$HOME/Applications/Seekinward.app/Contents/MacOS/seekinward-hook}"

if [[ ! -x "$HOOK_BIN" ]]; then
  echo "Error: hook binary not found at $HOOK_BIN" >&2
  echo "Run ./scripts/build-app.sh first." >&2
  exit 1
fi

INSTALL_AGY=false
INSTALL_CLAUDE=false
INSTALL_CODEX=false

if [[ $# -eq 0 ]]; then
  INSTALL_AGY=true
else
  for arg in "$@"; do
    case "$arg" in
      --antigravity) INSTALL_AGY=true ;;
      --claude) INSTALL_CLAUDE=true ;;
      --codex) INSTALL_CODEX=true ;;
      --all) INSTALL_AGY=true; INSTALL_CLAUDE=true; INSTALL_CODEX=true ;;
      *) echo "Usage: $0 [--antigravity] [--claude] [--codex] [--all]" >&2; exit 1 ;;
    esac
  done
fi

python3 - "$HOOK_BIN" "$INSTALL_AGY" "$INSTALL_CLAUDE" "$INSTALL_CODEX" <<'PY'
import json
import os
import shutil
import sys
from datetime import datetime
from pathlib import Path

hook_bin = sys.argv[1]
do_agy = sys.argv[2] == "true"
do_claude = sys.argv[3] == "true"
do_codex = sys.argv[4] == "true"
home = Path.home()
ts = datetime.now().strftime("%Y%m%d-%H%M%S")

def backup_file(path: Path):
    if path.exists():
        bak = path.with_name(f"{path.name}.bak-{ts}")
        shutil.copy2(path, bak)
        print(f"  Backed up {path} -> {bak}")

def load_json(path: Path) -> dict:
    if not path.exists() or path.stat().st_size == 0:
        return {}
    with path.open("r", encoding="utf-8") as f:
        return json.load(f)

def write_json(path: Path, data: dict):
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("w", encoding="utf-8") as f:
        json.dump(data, f, indent=2, ensure_ascii=False)
        f.write("\n")

# 1. Antigravity (~/.gemini/config/hooks.json)
# Deliberately omits PreToolUse so permission gating is never altered.
if do_agy:
    agy_path = home / ".gemini" / "config" / "hooks.json"
    print(f"==> Configuring Antigravity hooks at {agy_path}")
    backup_file(agy_path)
    data = load_json(agy_path)
    data.pop("agentbuddy", None)
    cmd_base = f'"{hook_bin}" --source antigravity'
    data["seekinward"] = {
        "enabled": True,
        "SessionStart": [
            {"type": "command", "command": f"{cmd_base} --event SessionStart", "timeout": 5}
        ],
        "PreInvocation": [
            {"type": "command", "command": f"{cmd_base} --event PreInvocation", "timeout": 5}
        ],
        "PostToolUse": [
            {
                "matcher": "*",
                "hooks": [
                    {"type": "command", "command": f"{cmd_base} --event PostToolUse", "timeout": 5}
                ]
            }
        ],
        "Stop": [
            {"type": "command", "command": f"{cmd_base} --event Stop", "timeout": 5}
        ]
    }
    write_json(agy_path, data)
    print("  Installed 'seekinward' hook group for Antigravity.")

# 2. Claude Code (~/.claude/settings.json)
if do_claude:
    claude_path = home / ".claude" / "settings.json"
    print(f"==> Configuring Claude Code hooks at {claude_path}")
    backup_file(claude_path)
    data = load_json(claude_path)
    hooks = data.setdefault("hooks", {})
    markers = ("seekinward-hook", "agentbuddy-hook")

    def upsert_claude_event(event_name: str, with_matcher: bool):
        entries = hooks.get(event_name, [])
        if not isinstance(entries, list):
            entries = []
        # Remove previous Seekinward / legacy AgentBuddy entries so script is idempotent
        cleaned = []
        for entry in entries:
            inner = entry.get("hooks", []) if isinstance(entry, dict) else []
            if any(isinstance(h, dict) and any(m in str(h.get("command", "")) for m in markers) for h in inner):
                continue
            cleaned.append(entry)
        new_entry = {
            "hooks": [
                {
                    "type": "command",
                    "command": f'"{hook_bin}" --source claude --event {event_name}',
                    "timeout": 5
                }
            ]
        }
        if with_matcher:
            new_entry["matcher"] = "*"
        cleaned.append(new_entry)
        hooks[event_name] = cleaned

    upsert_claude_event("UserPromptSubmit", with_matcher=False)
    upsert_claude_event("PostToolUse", with_matcher=True)
    upsert_claude_event("Notification", with_matcher=False)
    upsert_claude_event("Stop", with_matcher=False)
    write_json(claude_path, data)
    print("  Merged Seekinward hooks into Claude Code settings.json.")

# 3. Codex (~/.codex/hooks.json)
if do_codex:
    codex_hooks_path = home / ".codex" / "hooks.json"
    print(f"==> Configuring Codex hooks at {codex_hooks_path}")
    backup_file(codex_hooks_path)
    data = load_json(codex_hooks_path)
    hooks = data.setdefault("hooks", {})
    markers = ("seekinward-hook", "agentbuddy-hook")

    for event_name in ["Stop"]:
        entries = hooks.get(event_name, [])
        if not isinstance(entries, list):
            entries = []
        cleaned = [
            e for e in entries
            if not (isinstance(e, dict) and any(
                isinstance(h, dict) and any(m in str(h.get("command", "")) for m in markers)
                for h in e.get("hooks", [])
            ))
        ]
        cleaned.append({
            "hooks": [
                {
                    "type": "command",
                    "command": f'"{hook_bin}" --source codex --event {event_name}',
                    "statusMessage": "Notifying Seekinward"
                }
            ]
        })
        hooks[event_name] = cleaned

    write_json(codex_hooks_path, data)
    print("  Merged Seekinward hooks into Codex hooks.json.")
    print("  Note: ensure `[features] codex_hooks = true` is enabled in ~/.codex/config.toml if using Codex CLI hooks.")
PY
