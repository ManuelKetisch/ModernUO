#!/usr/bin/env bash
# MOD-000: Isolated Parallel HD-2D Development Sandbox Bootstrap
# Provisions ../ultima-online-hd2d/ (default $SANDBOX_ROOT) on port 2594 so live
# ultima-online-local/ (port 2593, live Saves/, codex/solo-shard, codex/solo-client)
# remains completely untouched.
set -euo pipefail

export PATH="/opt/homebrew/bin:$PATH"

SCRIPT_DIR="$(cd -- "$(dirname -- "$0")" && pwd)"
DEFAULT_SOURCE_ROOT="$(cd -- "$SCRIPT_DIR/../../../.." && pwd)"

DRY_RUN=0
ALLOW_DIRTY_BASE=0
SOURCE_ROOT="$DEFAULT_SOURCE_ROOT"
SANDBOX_ROOT_ARG="${SANDBOX_ROOT:-}"
SANDBOX_PORT="2594"
TMP_NUGET_DIR=""

cleanup() {
    if [[ -n "${TMP_NUGET_DIR:-}" && -d "$TMP_NUGET_DIR" ]]; then
        rm -rf "$TMP_NUGET_DIR"
    fi
}
trap cleanup EXIT

usage() {
    cat <<'EOF'
Usage: setup-hd2d-sandbox.sh [OPTIONS]

Provision an isolated parallel Britannia HD-2D development sandbox (default:
../ultima-online-hd2d/ on shard port 2594) without mutating live ultima-online-local/.

Options:
  --dry-run                Print every planned action without mutating the filesystem;
                           report dirty-base status and exit 0.
  --allow-dirty-base       Override fail-closed dirty-base check, copy all 5
                           modernization/ docs into $SANDBOX_ROOT after worktree add,
                           and verify EquipmentCompare.{h,cpp} + OL_BRACELET_2.
  --sandbox-root <path>    Target sandbox root (default: $SANDBOX_ROOT or
                           <parent-of-source-root>/ultima-online-hd2d).
  --source-root <path>     Source workspace root containing ModernUO/ and crossuo/
                           (default: parent of ModernUO/ containing this script).
  --port <port>            Sandbox shard TCP port (default: 2594; NEVER 2593).
  -h, --help               Show this help message and exit 0.
EOF
}

log_info() {
    printf '[INFO] %s\n' "$*"
}

log_warn() {
    printf '[WARN] %s\n' "$*" >&2
}

log_err() {
    printf '[ERROR] %s\n' "$*" >&2
}

log_plan() {
    printf '[DRY-RUN] %s\n' "$*"
}

die() {
    log_err "$*"
    exit 1
}

canon_path() {
    python3 -c 'import os, sys; print(os.path.realpath(sys.argv[1]))' "$1"
}

run_cmd() {
    if [[ "$DRY_RUN" -eq 1 ]]; then
        printf '[DRY-RUN] CMD:'
        local arg
        for arg in "$@"; do
            printf ' %q' "$arg"
        done
        printf '\n'
        return 0
    fi
    "$@"
}

# --- Parse CLI Arguments ---
while [[ $# -gt 0 ]]; do
    case "$1" in
        --dry-run)
            DRY_RUN=1
            shift
            ;;
        --allow-dirty-base)
            ALLOW_DIRTY_BASE=1
            shift
            ;;
        --sandbox-root)
            [[ $# -ge 2 ]] || die "--sandbox-root requires a path argument."
            SANDBOX_ROOT_ARG="$2"
            shift 2
            ;;
        --sandbox-root=*)
            SANDBOX_ROOT_ARG="${1#*=}"
            shift
            ;;
        --source-root)
            [[ $# -ge 2 ]] || die "--source-root requires a path argument."
            SOURCE_ROOT="$2"
            shift 2
            ;;
        --source-root=*)
            SOURCE_ROOT="${1#*=}"
            shift
            ;;
        --port)
            [[ $# -ge 2 ]] || die "--port requires a port number."
            SANDBOX_PORT="$2"
            shift 2
            ;;
        --port=*)
            SANDBOX_PORT="${1#*=}"
            shift
            ;;
        -h|--help)
            usage
            exit 0
            ;;
        *)
            die "Unknown option: $1 (use --help for usage)"
            ;;
    esac
done

# --- Step 1: Hard Live-Shard Safety Guards (Always Enforced) ---
if ! [[ "$SANDBOX_PORT" =~ ^[1-9][0-9]*$ ]]; then
    die "Invalid --port '$SANDBOX_PORT': must be a decimal TCP port without leading zeros between 1024 and 65535."
fi
if [[ "$SANDBOX_PORT" -eq 2593 ]]; then
    die "Refusing --port 2593: port 2593 is reserved for the live ultima-online-local shard."
fi
if [[ "$SANDBOX_PORT" -lt 1024 || "$SANDBOX_PORT" -gt 65535 ]]; then
    die "Invalid --port '$SANDBOX_PORT': must be within 1024..65535."
fi

[[ -d "$SOURCE_ROOT" ]] || die "Source root does not exist: $SOURCE_ROOT"
SOURCE_ROOT="$(canon_path "$SOURCE_ROOT")"
[[ -d "$SOURCE_ROOT/ModernUO" ]] || die "Missing ModernUO checkout under source root: $SOURCE_ROOT/ModernUO"
[[ -d "$SOURCE_ROOT/crossuo" ]] || die "Missing crossuo checkout under source root: $SOURCE_ROOT/crossuo"
git -C "$SOURCE_ROOT/ModernUO" rev-parse --git-dir >/dev/null 2>&1 || die "$SOURCE_ROOT/ModernUO is not a git repository."
git -C "$SOURCE_ROOT/crossuo" rev-parse --git-dir >/dev/null 2>&1 || die "$SOURCE_ROOT/crossuo is not a git repository."

if [[ -z "$SANDBOX_ROOT_ARG" ]]; then
    SANDBOX_ROOT_ARG="$(dirname "$SOURCE_ROOT")/ultima-online-hd2d"
fi
SANDBOX_ROOT="$(canon_path "$SANDBOX_ROOT_ARG")"
LIVE_SAVES_PATH="$(canon_path "$SOURCE_ROOT/ModernUO/Distribution/Saves")"

if [[ -z "$SANDBOX_ROOT" || "$SANDBOX_ROOT" == "/" ]]; then
    die "Refusing unsafe sandbox root: '$SANDBOX_ROOT'."
fi
if [[ "$SANDBOX_ROOT" == "$SOURCE_ROOT" ]]; then
    die "Refusing sandbox root equal to live source root: $SOURCE_ROOT"
fi
case "$SANDBOX_ROOT" in
    "$LIVE_SAVES_PATH"|"$LIVE_SAVES_PATH"/*)
        die "Refusing sandbox root pointing at or inside live Saves/: $SANDBOX_ROOT"
        ;;
    "$SOURCE_ROOT"/*)
        die "Refusing sandbox root inside live source root: $SANDBOX_ROOT"
        ;;
esac
case "$SOURCE_ROOT" in
    "$SANDBOX_ROOT"/*)
        die "Refusing sandbox root that encloses live source root: $SANDBOX_ROOT"
        ;;
esac

log_info "Source root : $SOURCE_ROOT"
log_info "Sandbox root: $SANDBOX_ROOT"
log_info "Sandbox port: 127.0.0.1:$SANDBOX_PORT (live 2593 untouched)"
if [[ "$DRY_RUN" -eq 1 ]]; then
    log_info "Mode        : DRY-RUN (zero filesystem mutations)"
elif [[ "$ALLOW_DIRTY_BASE" -eq 1 ]]; then
    log_info "Mode        : LIVE (--allow-dirty-base enabled)"
else
    log_info "Mode        : LIVE (strict fail-closed dirty-base check)"
fi

# --- Step 2: Fail-Closed Dirty-Base Check (Self-Path Exemption) ---
SELF_EXEMPT_REL="dev-docs/uoex-development/modernization/setup-hd2d-sandbox.sh"
DIRTY_BLOCKERS=""
SELF_EXEMPT_SEEN=0

check_repo_clean() {
    local repo_label="$1"
    local repo_dir="$2"
    local allow_self_exempt="$3"
    local status_out=""
    status_out="$(git -C "$repo_dir" status --porcelain -uall)"
    if [[ -z "$status_out" ]]; then
        return 0
    fi
    local line=""
    local rel_path=""
    while IFS= read -r line; do
        [[ -z "$line" ]] && continue
        # git status --porcelain lines have 2 status chars + 1 space + path
        rel_path="${line#???}"
        # Strip surrounding quotes if git quoted the path
        rel_path="${rel_path#\"}"
        rel_path="${rel_path%\"}"
        if [[ "$allow_self_exempt" -eq 1 && "$rel_path" == "$SELF_EXEMPT_REL" ]]; then
            SELF_EXEMPT_SEEN=1
            continue
        fi
        DIRTY_BLOCKERS="${DIRTY_BLOCKERS}  [${repo_label}] ${line}
"
    done <<EOF
$status_out
EOF
}

check_repo_clean "ModernUO" "$SOURCE_ROOT/ModernUO" 1
check_repo_clean "crossuo" "$SOURCE_ROOT/crossuo" 0

if [[ "$SELF_EXEMPT_SEEN" -eq 1 ]]; then
    log_info "Dirty-base self-path exemption applied for ModernUO/$SELF_EXEMPT_REL."
fi

if [[ -n "$DIRTY_BLOCKERS" ]]; then
    if [[ "$DRY_RUN" -eq 1 ]]; then
        log_plan "DIRTY-BASE CHECK: WOULD FAIL CLOSED on a live run unless committed first or --allow-dirty-base is passed."
        printf '[DRY-RUN] Blocking dirty paths:\n%s' "$DIRTY_BLOCKERS"
        log_plan "Note: ONLY ModernUO/$SELF_EXEMPT_REL is self-exempted."
    elif [[ "$ALLOW_DIRTY_BASE" -eq 1 ]]; then
        log_warn "DIRTY-BASE OVERRIDE (--allow-dirty-base): proceeding with uncommitted base paths:"
        printf '%s' "$DIRTY_BLOCKERS" >&2
    else
        log_err "FAIL-CLOSED DIRTY-BASE CHECK: uncommitted changes found in source workspace."
        printf '%s' "$DIRTY_BLOCKERS" >&2
        log_err "ONLY ModernUO/$SELF_EXEMPT_REL is self-exempted."
        log_err "Commit prerequisite base changes in ModernUO/crossuo first, OR re-run with --allow-dirty-base."
        exit 1
    fi
else
    log_info "Dirty-base check PASSED (source repos clean outside self-path exemption)."
fi

# --- Step 3: Git Worktrees (hd2d/modernuo & hd2d/crossuo) ---
MODERNUO_WORKTREE_CREATED=0

ensure_worktree() {
    local repo_name="$1"
    local base_branch="$2"
    local target_branch="$3"
    local src_repo="$SOURCE_ROOT/$repo_name"
    local dst_worktree="$SANDBOX_ROOT/$repo_name"

    if [[ -d "$dst_worktree" ]]; then
        local current_branch=""
        current_branch="$(git -C "$dst_worktree" rev-parse --abbrev-ref HEAD 2>/dev/null || true)"
        if [[ "$current_branch" == "$target_branch" ]]; then
            log_info "Worktree $dst_worktree already exists on branch $target_branch (idempotent no-op)."
            return 0
        else
            die "Existing directory $dst_worktree is not on expected branch $target_branch (found: '${current_branch:-none}')."
        fi
    fi

    if git -C "$src_repo" show-ref --verify --quiet "refs/heads/$target_branch"; then
        run_cmd git -C "$src_repo" worktree add "$dst_worktree" "$target_branch"
    else
        run_cmd git -C "$src_repo" worktree add -b "$target_branch" "$dst_worktree" "$base_branch"
    fi
    if [[ "$repo_name" == "ModernUO" ]]; then
        MODERNUO_WORKTREE_CREATED=1
    fi
}

run_cmd mkdir -p "$SANDBOX_ROOT"
ensure_worktree "ModernUO" "codex/solo-shard" "hd2d/modernuo"
ensure_worktree "crossuo" "codex/solo-client" "hd2d/crossuo"

# Copy setup-hd2d-sandbox.sh into sandbox right after git worktree add
# (On idempotent re-run of an existing worktree, preserve existing sandbox modernization/ docs, especially canonical BACKLOG.csv.)
SRC_MOD_DIR="$SOURCE_ROOT/ModernUO/dev-docs/uoex-development/modernization"
DST_MOD_DIR="$SANDBOX_ROOT/ModernUO/dev-docs/uoex-development/modernization"
run_cmd mkdir -p "$DST_MOD_DIR"
if [[ "$DRY_RUN" -eq 1 || "$MODERNUO_WORKTREE_CREATED" -eq 1 || ! -f "$DST_MOD_DIR/setup-hd2d-sandbox.sh" ]]; then
    if [[ -f "$SRC_MOD_DIR/setup-hd2d-sandbox.sh" ]]; then
        run_cmd cp -p "$SRC_MOD_DIR/setup-hd2d-sandbox.sh" "$DST_MOD_DIR/setup-hd2d-sandbox.sh"
        run_cmd chmod +x "$DST_MOD_DIR/setup-hd2d-sandbox.sh"
    fi
fi

# When --allow-dirty-base is set, copy all 5 modernization/ docs into sandbox on initial creation (preserve existing canonical sandbox docs on idempotent re-run)
if [[ "$ALLOW_DIRTY_BASE" -eq 1 ]]; then
    if [[ "$DRY_RUN" -eq 1 || "$MODERNUO_WORKTREE_CREATED" -eq 1 ]]; then
        for doc in PRD-BRITANNIA-HD2D-2027.md BACKLOG.md BACKLOG.csv ORCHESTRATOR.md setup-hd2d-sandbox.sh; do
            if [[ -f "$SRC_MOD_DIR/$doc" ]]; then
                run_cmd cp -p "$SRC_MOD_DIR/$doc" "$DST_MOD_DIR/$doc"
            else
                log_warn "Expected modernization doc missing in source: $SRC_MOD_DIR/$doc"
            fi
        done
        if [[ -f "$DST_MOD_DIR/setup-hd2d-sandbox.sh" ]]; then
            run_cmd chmod +x "$DST_MOD_DIR/setup-hd2d-sandbox.sh"
        fi
    else
        log_info "Preserving existing sandbox modernization/ docs (including canonical BACKLOG.csv) on existing worktree (idempotent)."
        for doc in PRD-BRITANNIA-HD2D-2027.md BACKLOG.md BACKLOG.csv ORCHESTRATOR.md setup-hd2d-sandbox.sh; do
            if [[ ! -f "$DST_MOD_DIR/$doc" && -f "$SRC_MOD_DIR/$doc" ]]; then
                run_cmd cp -p "$SRC_MOD_DIR/$doc" "$DST_MOD_DIR/$doc"
                if [[ "$doc" == "setup-hd2d-sandbox.sh" ]]; then
                    run_cmd chmod +x "$DST_MOD_DIR/$doc"
                fi
            fi
        done
    fi
fi

# Verify hd2d/crossuo contains EquipmentCompare.{h,cpp} and OL_BRACELET_2
verify_crossuo_prereqs() {
    local check_dir="$1"
    local missing=0
    if [[ ! -f "$check_dir/src/EquipmentCompare.h" ]]; then
        missing=1
    fi
    if [[ ! -f "$check_dir/src/EquipmentCompare.cpp" ]]; then
        missing=1
    fi
    if ! grep -rq "OL_BRACELET_2" "$check_dir/src" 2>/dev/null; then
        missing=1
    fi
    if [[ "$missing" -ne 0 ]]; then
        log_warn "[GATE] hd2d/crossuo is missing src/EquipmentCompare.{h,cpp} and/or OL_BRACELET_2 — MOD-017 is BLOCKED until CrossUO base changes are committed/merged into hd2d/crossuo."
    else
        log_info "Verified crossuo contains src/EquipmentCompare.{h,cpp} and OL_BRACELET_2 (MOD-017 unblocked)."
    fi
}

if [[ "$DRY_RUN" -eq 1 ]]; then
    log_plan "Verify $SANDBOX_ROOT/crossuo contains src/EquipmentCompare.h, src/EquipmentCompare.cpp, and OL_BRACELET_2 (emitting [GATE] warning blocking MOD-017 if absent)."
    verify_crossuo_prereqs "$SOURCE_ROOT/crossuo"
else
    verify_crossuo_prereqs "$SANDBOX_ROOT/crossuo"
fi

# --- Step 4: Workspace-Root Files, Symlinks, Sandbox Launcher, .app Bundle & check_workspace.py ---
for root_doc in AGENTS.md CLAUDE.md README.md; do
    if [[ -f "$SOURCE_ROOT/$root_doc" ]]; then
        run_cmd cp -p "$SOURCE_ROOT/$root_doc" "$SANDBOX_ROOT/$root_doc"
    fi
done

for shared_link in .agents .claude .memory; do
    run_cmd ln -sfn "ModernUO/$shared_link" "$SANDBOX_ROOT/$shared_link"
done

# Read-only symlink equanimity-skills -> ../equanimity-platform/.agents/skills (never modifying equanimity-platform)
EQUANIMITY_TARGET="../equanimity-platform/.agents/skills"
if [[ -L "$SOURCE_ROOT/equanimity-skills" ]]; then
    if [[ "$(dirname "$SANDBOX_ROOT")" == "$(dirname "$SOURCE_ROOT")" ]]; then
        EQUANIMITY_TARGET="$(readlink "$SOURCE_ROOT/equanimity-skills")"
    else
        EQUANIMITY_TARGET="$(canon_path "$SOURCE_ROOT/equanimity-skills")"
    fi
    run_cmd ln -sfn "$EQUANIMITY_TARGET" "$SANDBOX_ROOT/equanimity-skills"
elif [[ -d "$(dirname "$SANDBOX_ROOT")/equanimity-platform/.agents/skills" ]]; then
    run_cmd ln -sfn "$EQUANIMITY_TARGET" "$SANDBOX_ROOT/equanimity-skills"
elif [[ -d "$(dirname "$SOURCE_ROOT")/equanimity-platform/.agents/skills" ]]; then
    EQUANIMITY_TARGET="$(canon_path "$(dirname "$SOURCE_ROOT")/equanimity-platform/.agents/skills")"
    run_cmd ln -sfn "$EQUANIMITY_TARGET" "$SANDBOX_ROOT/equanimity-skills"
else
    log_info "equanimity-platform/.agents/skills not present beside sandbox; skipping equanimity-skills symlink."
fi

# Ensure runtime directories exist
run_cmd mkdir -p "$SANDBOX_ROOT/runtime/launcher" "$SANDBOX_ROOT/runtime/profiles"

# Install sandbox-safe runtime/launcher/shard_launcher.py (port $SANDBOX_PORT & sandbox dirs ONLY)
install_sandbox_launcher_py() {
    local dst="$SANDBOX_ROOT/runtime/launcher/shard_launcher.py"
    if [[ "$DRY_RUN" -eq 1 ]]; then
        log_plan "Write sandbox-safe $dst targeting 127.0.0.1:$SANDBOX_PORT and \$SANDBOX_ROOT paths only (never live port 2593 or \$SOURCE_ROOT)."
        return 0
    fi
    cat >"$dst" <<EOF
"""Operate the isolated Britannia HD-2D development sandbox shard."""
import argparse
import os
import plistlib
import shutil
import subprocess
import sys
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
RUNTIME = ROOT / "runtime"
TOOLS = RUNTIME / "launcher"
SERVER = ROOT / "ModernUO"
DIST = SERVER / "Distribution"
SERVER_LOG = RUNTIME / "modernuo.log"
CLIENT_LOG = TOOLS / "client.log"
CLIENT_BUILD = RUNTIME / "crossuo-build-hd2d"
DEV_CLIENT = CLIENT_BUILD / "src/crossuo"
DEV_APP = TOOLS / "CrossUO Dev.app/Contents"
DEV_APP_CLIENT = DEV_APP / "MacOS/crossuo"
GAME_DATA = RUNTIME / "UO_Classic"
PLATE_ART_DATA = RUNTIME / "Scale-Lined-Plate-Profile"
DOTNET = RUNTIME / "dotnet/dotnet"
PORT = ${SANDBOX_PORT}
SHARD_NAME = "Britannia HD-2D Sandbox"
DYLD_FALLBACK = "/opt/homebrew/opt/argon2/lib:/opt/homebrew/lib:/usr/local/lib:/usr/lib"


def profile_path(name):
    return RUNTIME / "profiles" / f"{name}.cfg"


def prepare_dev_client():
    DEV_APP_CLIENT.parent.mkdir(parents=True, exist_ok=True)
    plist = DEV_APP / "Info.plist"
    if not plist.exists():
        src_plist = ROOT / "crossuo/resources/Info.plist"
        if src_plist.is_file():
            with src_plist.open("rb") as original:
                info = plistlib.load(original)
        else:
            info = {"CFBundleExecutable": "crossuo"}
        info.update({
            "CFBundleIdentifier": "local.britannia.crossuo.hd2d",
            "CFBundleName": "CrossUO HD2D Sandbox",
            "CFBundleDisplayName": "CrossUO HD2D Sandbox",
            "CFBundleExecutable": "crossuo",
            "CFBundlePackageType": "APPL",
        })
        resources = DEV_APP / "Resources"
        resources.mkdir(exist_ok=True)
        icns = ROOT / "crossuo/resources/crossuo.icns"
        if icns.is_file():
            shutil.copy2(icns, resources)
        with plist.open("wb") as output:
            plistlib.dump(info, output)
    if DEV_CLIENT.is_file():
        temporary = DEV_APP_CLIENT.with_name(".crossuo-new")
        try:
            shutil.copy2(DEV_CLIENT, temporary)
            temporary.replace(DEV_APP_CLIENT)
        finally:
            temporary.unlink(missing_ok=True)
    return DEV_APP_CLIENT


def start_server():
    env = {
        **os.environ,
        "DOTNET_ROOT": str(DOTNET.parent),
        "DOTNET_CLI_HOME": str(RUNTIME / "dotnet-home"),
        "NUGET_PACKAGES": str(RUNTIME / "nuget"),
        "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
        "DYLD_FALLBACK_LIBRARY_PATH": DYLD_FALLBACK,
    }
    print(f"Starting {SHARD_NAME} on 127.0.0.1:{PORT}...")
    with SERVER_LOG.open("ab") as log:
        return subprocess.run(
            [str(DOTNET), "ModernUO.dll"],
            cwd=DIST,
            env=env,
            stdout=log,
            stderr=subprocess.STDOUT,
            check=True,
        )


def launch_client(profile_name):
    binary = prepare_dev_client()
    if not binary.is_file():
        raise RuntimeError(f"Sandbox CrossUO binary not built yet: {DEV_CLIENT}")
    profile = profile_path(profile_name)
    data_args = [] if (PLATE_ART_DATA / "tiledata.mul").is_file() else [
        f"--streaming={GAME_DATA}", "--streaming-offline",
    ]
    env = {**os.environ, "DYLD_FALLBACK_LIBRARY_PATH": DYLD_FALLBACK}
    with CLIENT_LOG.open("wb") as log:
        subprocess.Popen(
            [str(binary), "--config", str(profile), *data_args, "--shard", SHARD_NAME],
            cwd=TOOLS,
            env=env,
            stdin=subprocess.DEVNULL,
            stdout=log,
            stderr=log,
            start_new_session=True,
        )


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["stage-app", "start-server", "launch-client"])
    parser.add_argument("--profile", default="sandbox-${SANDBOX_PORT}")
    args = parser.parse_args()
    if args.action == "stage-app":
        prepare_dev_client()
    elif args.action == "start-server":
        start_server()
    elif args.action == "launch-client":
        launch_client(args.profile)


if __name__ == "__main__":
    try:
        main()
    except (RuntimeError, OSError, subprocess.CalledProcessError) as error:
        print(f"Britannia HD-2D Sandbox: {error}", file=sys.stderr)
        sys.exit(1)
EOF
    chmod +x "$dst"
}
install_sandbox_launcher_py

# Stage lightweight sandbox .app bundle in $SANDBOX_ROOT/runtime/launcher/CrossUO Dev.app
stage_sandbox_app_bundle() {
    local app_contents="$SANDBOX_ROOT/runtime/launcher/CrossUO Dev.app/Contents"
    if [[ "$DRY_RUN" -eq 1 ]]; then
        log_plan "Stage lightweight sandbox .app bundle at $app_contents (Info.plist, Resources/crossuo.icns, MacOS/)."
        return 0
    fi
    python3 "$SANDBOX_ROOT/runtime/launcher/shard_launcher.py" stage-app
}
stage_sandbox_app_bundle

# Run check_workspace.py --sync-skills and check_workspace.py (must exit 0)
CHECK_WORKSPACE_PY="$SANDBOX_ROOT/ModernUO/dev-docs/uoex-development/check_workspace.py"
run_cmd python3 "$CHECK_WORKSPACE_PY" --sync-skills
run_cmd python3 "$CHECK_WORKSPACE_PY"

# --- Step 5: One-Way Saves/ Copy & Isolated Server Config ---
DST_DIST="$SANDBOX_ROOT/ModernUO/Distribution"
DST_SAVES="$DST_DIST/Saves"
DST_CONFIG="$DST_DIST/Configuration"

if [[ "$DRY_RUN" -eq 1 ]]; then
    log_plan "One-way snapshot copy $SOURCE_ROOT/ModernUO/Distribution/Saves/ -> $DST_SAVES (NEVER symlink; preserve existing non-empty sandbox Saves/ on re-run)."
else
    if [[ -L "$DST_SAVES" ]]; then
        die "Refusing to proceed: $DST_SAVES is a symlink. Sandbox Saves/ must be a one-way copy, never a symlink."
    fi
    if [[ -d "$DST_SAVES" ]] && [[ -n "$(find "$DST_SAVES" -mindepth 1 -print -quit 2>/dev/null)" ]]; then
        log_info "Preserving existing non-empty sandbox Saves/ at $DST_SAVES (idempotent)."
    else
        mkdir -p "$DST_SAVES"
        if [[ -d "$SOURCE_ROOT/ModernUO/Distribution/Saves" ]] && [[ -n "$(find "$SOURCE_ROOT/ModernUO/Distribution/Saves" -mindepth 1 -print -quit 2>/dev/null)" ]]; then
            cp -R "$SOURCE_ROOT/ModernUO/Distribution/Saves/." "$DST_SAVES/"
            log_info "Completed one-way snapshot copy of Saves/ into $DST_SAVES."
        else
            log_info "Source Saves/ is empty or absent; created empty $DST_SAVES."
        fi
    fi
fi

# Copy gitignored expansion.json and other runtime config files
run_cmd mkdir -p "$DST_CONFIG"
SRC_CONFIG="$SOURCE_ROOT/ModernUO/Distribution/Configuration"
if [[ -d "$SRC_CONFIG" ]]; then
    if [[ "$DRY_RUN" -eq 1 ]]; then
        log_plan "Copy gitignored runtime configs (expansion.json, *.json, FeatureFlags/) from $SRC_CONFIG -> $DST_CONFIG."
    else
        if [[ -f "$SRC_CONFIG/expansion.json" ]]; then
            cp -p "$SRC_CONFIG/expansion.json" "$DST_CONFIG/expansion.json"
        fi
        for cfg_file in "$SRC_CONFIG"/*.json; do
            [[ -f "$cfg_file" ]] || continue
            cfg_base="$(basename "$cfg_file")"
            [[ "$cfg_base" == "modernuo.json" ]] && continue
            cp -p "$cfg_file" "$DST_CONFIG/$cfg_base"
        done
        if [[ -d "$SRC_CONFIG/FeatureFlags" ]]; then
            mkdir -p "$DST_CONFIG/FeatureFlags"
            cp -R "$SRC_CONFIG/FeatureFlags/." "$DST_CONFIG/FeatureFlags/"
        fi
    fi
fi

# Rewrite $SANDBOX_ROOT/ModernUO/Distribution/Configuration/modernuo.json
rewrite_modernuo_json() {
    local src_json="$SRC_CONFIG/modernuo.json"
    local dst_json="$DST_CONFIG/modernuo.json"
    if [[ "$DRY_RUN" -eq 1 ]]; then
        log_plan "Rewrite $dst_json:"
        log_plan "  listeners = [\"127.0.0.1:$SANDBOX_PORT\"]"
        log_plan "  dataDirectories = [\"$SANDBOX_ROOT/runtime/ModernUO-maps\", \"$SANDBOX_ROOT/runtime/Scale-Lined-Plate-Profile\", \"$SANDBOX_ROOT/runtime/UO_Classic\"]"
        log_plan "  settings[\"pingServer.enabled\"] = \"false\""
        log_plan "  settings[\"autoArchive.archivePath\"] = \"$DST_DIST/Archives\""
        log_plan "  settings[\"autoArchive.backupPath\"] = \"$DST_DIST/Backups\""
        log_plan "  settings[\"pathfinding.recorder.path\"] = \"$DST_DIST/Data/Pathfinding/recordings/pathfinds.jsonl\""
        log_plan "  settings[\"serverListing.serverName\"] = \"Britannia HD-2D Sandbox\""
        return 0
    fi
    python3 - "$src_json" "$dst_json" "$SANDBOX_ROOT" "$SANDBOX_PORT" <<'PY'
import json
import os
import sys

src_json, dst_json, sandbox_root, port = sys.argv[1:5]
if os.path.isfile(src_json):
    with open(src_json, "r", encoding="utf-8") as fh:
        data = json.load(fh)
else:
    data = {"assemblyDirectories": ["./Assemblies"], "settings": {}}

data["listeners"] = [f"127.0.0.1:{port}"]
data["dataDirectories"] = [
    os.path.join(sandbox_root, "runtime", "ModernUO-maps"),
    os.path.join(sandbox_root, "runtime", "Scale-Lined-Plate-Profile"),
    os.path.join(sandbox_root, "runtime", "UO_Classic"),
]
settings = data.setdefault("settings", {})
settings["pingServer.enabled"] = "false"
settings["autoArchive.archivePath"] = os.path.join(sandbox_root, "ModernUO", "Distribution", "Archives")
settings["autoArchive.backupPath"] = os.path.join(sandbox_root, "ModernUO", "Distribution", "Backups")
settings["pathfinding.recorder.path"] = os.path.join(
    sandbox_root, "ModernUO", "Distribution", "Data", "Pathfinding", "recordings", "pathfinds.jsonl"
)
settings["serverListing.serverName"] = "Britannia HD-2D Sandbox"
settings["world.savePath"] = "Saves"

with open(dst_json, "w", encoding="utf-8") as fh:
    json.dump(data, fh, indent=2)
    fh.write("\n")
PY
    log_info "Wrote isolated sandbox config: $dst_json"
}
rewrite_modernuo_json

# --- Step 6: Read-Only Data/Toolchain Symlinks & Offline Per-Project .NET Restore/Build ---
for rt_entry in UO_Classic ModernUO-maps Scale-Lined-Plate-Profile dotnet dotnet-home nuget; do
    src_rt="$SOURCE_ROOT/runtime/$rt_entry"
    dst_rt="$SANDBOX_ROOT/runtime/$rt_entry"
    if [[ -e "$src_rt" || -L "$src_rt" ]]; then
        run_cmd ln -sfn "$src_rt" "$dst_rt"
    else
        log_warn "Source runtime entry not found (skipping symlink): $src_rt"
    fi
done

# Explicit offline per-project .NET restore (excluding BuildTool.csproj) + Release build
DOTNET_BIN="$SANDBOX_ROOT/runtime/dotnet/dotnet"
NUGET_DIR="$SANDBOX_ROOT/runtime/nuget"

if [[ "$DRY_RUN" -eq 1 ]]; then
    log_plan "Create temporary local-only NuGet.Config (<clear/> + <add key=\"local\" value=\"$NUGET_DIR\" />) cleaned up via EXIT trap."
    for proj in \
        "Projects/Application/Application.csproj" \
        "Projects/UOContent.Tests/UOContent.Tests.csproj" \
        "Projects/Server.Tests/Server.Tests.csproj"; do
        log_plan "CMD: (cd $SANDBOX_ROOT/ModernUO && DOTNET_ROOT=$SANDBOX_ROOT/runtime/dotnet DOTNET_CLI_HOME=$SANDBOX_ROOT/runtime/dotnet-home NUGET_PACKAGES=$NUGET_DIR DOTNET_CLI_TELEMETRY_OPTOUT=1 $DOTNET_BIN restore $proj --configfile <tmp_nuget_cfg> --source $NUGET_DIR)"
    done
    log_plan "Note: Explicitly EXCLUDES BuildTool.csproj."
    log_plan "CMD: (cd $SANDBOX_ROOT/ModernUO && DOTNET_ROOT=$SANDBOX_ROOT/runtime/dotnet DOTNET_CLI_HOME=$SANDBOX_ROOT/runtime/dotnet-home NUGET_PACKAGES=$NUGET_DIR DOTNET_CLI_TELEMETRY_OPTOUT=1 $DOTNET_BIN build Projects/Application/Application.csproj -c Release -r osx-arm64 --no-restore)"
else
    [[ -x "$DOTNET_BIN" ]] || die "Missing executable dotnet binary at $DOTNET_BIN"
    [[ -d "$NUGET_DIR" ]] || die "Missing local NuGet cache directory at $NUGET_DIR"

    TMP_NUGET_DIR="$(mktemp -d "${TMPDIR:-/tmp}/hd2d-nuget.XXXXXX")"
    TMP_NUGET_CFG="$TMP_NUGET_DIR/NuGet.Config"
    python3 - "$TMP_NUGET_CFG" "$NUGET_DIR" <<'PY'
import sys
from xml.sax.saxutils import quoteattr

cfg_path, nuget_dir = sys.argv[1:3]
with open(cfg_path, "w", encoding="utf-8") as fh:
    fh.write(
        '<?xml version="1.0" encoding="utf-8"?>\n'
        "<configuration>\n"
        "  <packageSources>\n"
        "    <clear />\n"
        f'    <add key="local" value={quoteattr(nuget_dir)} />\n'
        "  </packageSources>\n"
        "</configuration>\n"
    )
PY

    (
        cd "$SANDBOX_ROOT/ModernUO"
        export DOTNET_ROOT="$SANDBOX_ROOT/runtime/dotnet"
        export DOTNET_CLI_HOME="$SANDBOX_ROOT/runtime/dotnet-home"
        export NUGET_PACKAGES="$NUGET_DIR"
        export DOTNET_CLI_TELEMETRY_OPTOUT=1

        for proj in \
            "Projects/Application/Application.csproj" \
            "Projects/UOContent.Tests/UOContent.Tests.csproj" \
            "Projects/Server.Tests/Server.Tests.csproj"; do
            log_info "Offline restoring $proj (excluding BuildTool.csproj)..."
            "$DOTNET_BIN" restore "$proj" --configfile "$TMP_NUGET_CFG" --source "$NUGET_DIR"
        done

        log_info "Building ModernUO Application (Release, osx-arm64, --no-restore)..."
        "$DOTNET_BIN" build Projects/Application/Application.csproj -c Release -r osx-arm64 --no-restore
    )
fi

# --- Step 7: Sandbox Shell Launchers (DYLD_FALLBACK_LIBRARY_PATH), CrossUO Profiles & Initial CMake Configure ---
emit_sandbox_launchers() {
    local srv_launcher="$SANDBOX_ROOT/runtime/launcher/start-modernuo-sandbox.sh"
    local cli_launcher="$SANDBOX_ROOT/runtime/launcher/run-crossuo-sandbox.sh"
    if [[ "$DRY_RUN" -eq 1 ]]; then
        log_plan "Write $srv_launcher preserving DYLD_FALLBACK_LIBRARY_PATH=/opt/homebrew/opt/argon2/lib:/opt/homebrew/lib:/usr/local/lib:/usr/lib."
        log_plan "Write $cli_launcher launching staged CrossUO Dev.app with sandbox profile and DYLD_FALLBACK_LIBRARY_PATH."
        return 0
    fi
    cat >"$srv_launcher" <<'EOF'
#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd -- "$(dirname -- "$0")/../.." && pwd)"
cd "$ROOT/ModernUO/Distribution"
export DOTNET_ROOT="$ROOT/runtime/dotnet"
export DOTNET_CLI_HOME="$ROOT/runtime/dotnet-home"
export NUGET_PACKAGES="$ROOT/runtime/nuget"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DYLD_FALLBACK_LIBRARY_PATH="/opt/homebrew/opt/argon2/lib:/opt/homebrew/lib:/usr/local/lib:/usr/lib"
"$DOTNET_ROOT/dotnet" ModernUO.dll 2>&1 | tee "$ROOT/runtime/modernuo.log"
EOF
    chmod +x "$srv_launcher"

    cat >"$cli_launcher" <<EOF
#!/usr/bin/env bash
set -euo pipefail

ROOT="\$(cd -- "\$(dirname -- "\$0")/../.." && pwd)"
export DYLD_FALLBACK_LIBRARY_PATH="/opt/homebrew/opt/argon2/lib:/opt/homebrew/lib:/usr/local/lib:/usr/lib"
APP_BIN="\$ROOT/runtime/launcher/CrossUO Dev.app/Contents/MacOS/crossuo"
DEV_BIN="\$ROOT/runtime/crossuo-build-hd2d/src/crossuo"
if [[ -x "\$DEV_BIN" ]] && { [[ ! -x "\$APP_BIN" ]] || [[ "\$DEV_BIN" -nt "\$APP_BIN" ]]; }; then
    python3 "\$ROOT/runtime/launcher/shard_launcher.py" stage-app
fi
if [[ -x "\$APP_BIN" ]]; then
    BIN="\$APP_BIN"
else
    BIN="\$DEV_BIN"
fi
has_config=0
for arg in "\$@"; do
    case "\$arg" in
        --config|--config=*) has_config=1 ;;
    esac
done
if [[ "\$has_config" -eq 1 ]]; then
    exec "\$BIN" "\$@"
else
    exec "\$BIN" --config "\$ROOT/runtime/profiles/sandbox-l3.cfg" "\$@"
fi
EOF
    chmod +x "$cli_launcher"
}
emit_sandbox_launchers

# Generate sandbox-l3.cfg and sandbox-2594.cfg (or sandbox-<port>.cfg)
emit_crossuo_profiles() {
    local custom_path="$SANDBOX_ROOT/runtime/Scale-Lined-Plate-Profile"
    if [[ ! -e "$SOURCE_ROOT/runtime/Scale-Lined-Plate-Profile" && -e "$SOURCE_ROOT/runtime/UO_Classic" ]]; then
        custom_path="$SANDBOX_ROOT/runtime/UO_Classic"
    fi
    local l3_cfg="$SANDBOX_ROOT/runtime/profiles/sandbox-l3.cfg"
    local l4_cfg="$SANDBOX_ROOT/runtime/profiles/sandbox-${SANDBOX_PORT}.cfg"

    if [[ "$DRY_RUN" -eq 1 ]]; then
        log_plan "Write $l3_cfg (AutoLogin=no, AskUrlHandler=no, CustomPath=$custom_path, LoginServer=127.0.0.1,$SANDBOX_PORT)."
        log_plan "Write $l4_cfg (AutoLogin=no, AskUrlHandler=no, CustomPath=$custom_path, LoginServer=127.0.0.1,$SANDBOX_PORT)."
        return 0
    fi

    chmod 700 "$SANDBOX_ROOT/runtime/profiles"
    cat >"$l3_cfg" <<EOF
AcctID=sandboxl3
RememberAcctPW=no
AutoLogin=no
TheAbyss=no
Asmut=no
ShardName=Britannia HD-2D Sandbox
Crypt=no
IgnoreRelay=no
AskUrlHandler=no
CustomPath=${custom_path}
LoginServer=127.0.0.1,${SANDBOX_PORT}
EOF
    chmod 600 "$l3_cfg"

    cat >"$l4_cfg" <<EOF
AcctID=sandboxl4
RememberAcctPW=no
AutoLogin=no
TheAbyss=no
Asmut=no
ShardName=Britannia HD-2D Sandbox
Crypt=no
IgnoreRelay=no
AskUrlHandler=no
CustomPath=${custom_path}
LoginServer=127.0.0.1,${SANDBOX_PORT}
EOF
    chmod 600 "$l4_cfg"
    log_info "Wrote CrossUO sandbox profiles: $l3_cfg and $l4_cfg"
}
emit_crossuo_profiles

# Initial CrossUO CMake configure (Ninja with fallback to default generator; preserve existing generator on re-run)
CMAKE_BUILD_DIR="$SANDBOX_ROOT/runtime/crossuo-build-hd2d"
if [[ -f "$CMAKE_BUILD_DIR/CMakeCache.txt" ]]; then
    run_cmd cmake -S "$SANDBOX_ROOT/crossuo" -B "$CMAKE_BUILD_DIR" -DCMAKE_BUILD_TYPE=Release
elif command -v ninja >/dev/null 2>&1; then
    run_cmd cmake -S "$SANDBOX_ROOT/crossuo" -B "$CMAKE_BUILD_DIR" -G Ninja -DCMAKE_BUILD_TYPE=Release
else
    log_info "ninja not found on PATH; falling back to default CMake generator."
    run_cmd cmake -S "$SANDBOX_ROOT/crossuo" -B "$CMAKE_BUILD_DIR" -DCMAKE_BUILD_TYPE=Release
fi

if [[ "$DRY_RUN" -eq 1 ]]; then
    log_info "DRY-RUN complete. No files were created or modified."
else
    log_info "Sandbox bootstrap complete at $SANDBOX_ROOT (127.0.0.1:$SANDBOX_PORT)."
fi
