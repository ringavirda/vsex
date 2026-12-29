#!/usr/bin/env bash
# Build the static site and its image on this machine - where the source
# trees and the shape toolkit are - then carry the image and infra/compose
# over ssh and bring the stack up there. There is no registry, so the
# image travels as a `docker save | ssh docker load` stream. The book PDFs
# are not in the image: they are synced to $remote_dir/books and mounted by
# compose. They are the stack's only state and can be fetched again from
# archive.org, so there is no backup step.
#
# Environment, each also read from infra/.env when the environment does not set it:
#   EXWIKI_SSH_HOST    ssh target, required
#   EXWIKI_REMOTE_DIR  stack directory on the target, default ~/stacks/exwiki
#   EXWIKI_BOOKS       directory of the book PDFs; unset, no books are checked or synced
#   EXWIKI_URL         the public site the post-ship smoke reads, default https://exwiki.felled-stars.org
#   EXWIKI_WORKSPACE   the tree the site is built from, default the one holding this checkout
#
# Usage:
#   ship.sh [--host user@host] [--remote-dir PATH] [--platform PLATFORM]
#           [--workspace PATH] [--skip-build] [--dry-run]
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(cd "$here/../.." && pwd)"

if [ -f "$here/../.env" ]; then
  while IFS='=' read -r key value || [ -n "$key" ]; do
    case "$key" in EXWIKI_*) ;; *) continue ;; esac
    if [ -z "${!key+x}" ] && [ -n "$value" ]; then
      export "$key=$value"
    fi
  done <"$here/../.env"
fi

host="${EXWIKI_SSH_HOST:-}"
remote_dir="${EXWIKI_REMOTE_DIR:-~/stacks/exwiki}"
books_dir="${EXWIKI_BOOKS:-}"
site_url="${EXWIKI_URL:-https://exwiki.felled-stars.org}"
platform=linux/arm64
skip_build=0
dry_run=0

usage() {
  cat <<'TEXT'
usage: ship.sh [--host user@host] [--remote-dir PATH] [--platform PLATFORM]
               [--workspace PATH] [--skip-build] [--dry-run]

--host defaults to $EXWIKI_SSH_HOST, --remote-dir to $EXWIKI_REMOTE_DIR,
--workspace to $EXWIKI_WORKSPACE.
--dry-run prints every command, including the ssh ones, and runs none.
TEXT
}

while [ $# -gt 0 ]; do
  case "$1" in
    --host) host="${2:?--host needs a value}"; shift 2 ;;
    --remote-dir) remote_dir="${2:?--remote-dir needs a path}"; shift 2 ;;
    --platform) platform="${2:?--platform needs a value}"; shift 2 ;;
    --workspace) EXWIKI_WORKSPACE="${2:?--workspace needs a path}"; shift 2 ;;
    --skip-build) skip_build=1; shift ;;
    --dry-run) dry_run=1; shift ;;
    -h | --help) usage; exit 0 ;;
    *)
      echo "ship.sh: unknown argument $1" >&2
      usage >&2
      exit 2
      ;;
  esac
done

if [ -z "$host" ]; then
  echo "ship.sh: no ssh target; set EXWIKI_SSH_HOST or pass --host" >&2
  exit 2
fi

# Absolute, since the build's steps run from their own package folders.
if [ -n "${EXWIKI_WORKSPACE:-}" ]; then
  if [ ! -f "$EXWIKI_WORKSPACE/vsex.slnx" ]; then
    echo "ship.sh: $EXWIKI_WORKSPACE holds no vsex.slnx" >&2
    exit 1
  fi
  EXWIKI_WORKSPACE="$(cd "$EXWIKI_WORKSPACE" && pwd)"
  export EXWIKI_WORKSPACE
  printf 'workspace: %s\n' "$EXWIKI_WORKSPACE"
fi

readonly IMAGE=exwiki/site
readonly SHIP_TAG=arm64

step() {
  printf '\n== %s\n' "$1"
}

run() {
  if [ "$dry_run" -eq 1 ]; then
    printf '+'
    printf ' %q' "$@"
    printf '\n'
    return 0
  fi
  "$@"
}

run_in_root() {
  if [ "$dry_run" -eq 1 ]; then
    printf '+ (cd %q && ' "$repo_root"
    printf '%q ' "$@"
    printf ')\n'
    return 0
  fi
  (cd "$repo_root" && "$@")
}

# Checked before the build and before roughly the size of the site over the
# wire: a machine without rsync should find out before paying for either.
if ! command -v rsync >/dev/null 2>&1; then
  echo "ship.sh: rsync was not found on this machine. It is needed here and on $host." >&2
  exit 1
fi
if [ "$dry_run" -eq 1 ]; then
  echo "ship.sh: dry run, not checking for rsync on $host."
elif ! ssh "$host" command -v rsync >/dev/null 2>&1; then
  echo "ship.sh: rsync was not found on $host. It is needed there and on this machine." >&2
  exit 1
fi

# Cross-building needs the kernel to know how to run the target's binaries, or
# the Dockerfile's first RUN dies as `exec /bin/sh: exec format error`.
if [ "$skip_build" -eq 0 ] && [ "$dry_run" -eq 0 ] && [ "$platform" = "linux/arm64" ] &&
   [ "$(uname -m)" != "aarch64" ] && [ ! -e /proc/sys/fs/binfmt_misc/qemu-aarch64 ]; then
  cat >&2 <<'TEXT'
ship.sh: this machine cannot run arm64 binaries, so the build would fail inside
its first RUN with "exec format error". Register the emulator, then run again:

  docker run --privileged --rm tonistiigi/binfmt --install arm64
TEXT
  exit 1
fi

if [ "$skip_build" -eq 0 ]; then
  step "pnpm dist (content, the app build, the prerender and the search index)"
  run_in_root pnpm dist
fi

step "pnpm e2e (the built site in a browser and against the nginx config, apps/site/dist)"
run_in_root pnpm e2e

if [ "$skip_build" -eq 0 ]; then
  step "build ${IMAGE}:${SHIP_TAG} for $platform"
  run docker buildx build \
    --file "$repo_root/infra/docker/Dockerfile" \
    --platform "$platform" \
    --tag "${IMAGE}:${SHIP_TAG}" \
    --load \
    "$repo_root"
fi

step "save and load onto $host"
if [ "$dry_run" -eq 1 ]; then
  echo "+ docker save ${IMAGE}:${SHIP_TAG} | ssh $host docker load"
else
  docker save "${IMAGE}:${SHIP_TAG}" | ssh "$host" docker load
fi

# The compose file names :latest, so the shipped tag becomes that on the target
# rather than on the dev machine, where it would collide with a local build.
step "retag as :latest on $host"
run ssh "$host" docker tag "${IMAGE}:${SHIP_TAG}" "${IMAGE}:latest"

step "copy infra to $host:$remote_dir/infra"
run ssh "$host" mkdir -p "$remote_dir"
run rsync -az --delete --exclude=.env "$repo_root/infra/" "$host:$remote_dir/infra/"

if [ -n "$books_dir" ]; then
  sums="${EXWIKI_WORKSPACE:-$repo_root/../..}/wiki/pages/library/books/SHA256SUMS"
  step "check books"
  run bash -c 'cd "$1" && sha256sum --check --quiet "$2"' _ "$books_dir" "$(realpath "$sums")"

  step "sync books to $host:$remote_dir/books"
  run ssh "$host" mkdir -p "$remote_dir/books"
  run rsync -a --partial --delete --include='*.pdf' --exclude='*' "$books_dir/" "$host:$remote_dir/books/"
fi

step "compose up on $host"
run ssh "$host" docker compose \
  --project-name exwiki \
  --file "$remote_dir/infra/compose/docker-compose.yml" \
  up -d

# A failure is reported and exits non-zero; the stack stays up.
step "pnpm e2e:live (read-only smoke of $site_url)"
if [ "$dry_run" -eq 1 ]; then
  printf '+ (cd %q && E2E_BASE_URL=%q pnpm e2e:live)\n' "$repo_root" "$site_url"
else
  (cd "$repo_root" && E2E_BASE_URL="$site_url" pnpm e2e:live) || {
    echo "ship.sh: the stack is up on $host but the live smoke of $site_url failed." >&2
    exit 1
  }
fi

step "done"
echo "The edge server block and the Cloudflare record are separate manual steps."
