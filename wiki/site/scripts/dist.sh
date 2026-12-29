#!/usr/bin/env bash
# The full static output: content, the app build, the prerendered routes and
# the search index, in one pass.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(cd "$here/.." && pwd)"
cd "$repo_root"

pnpm --filter @exwiki/content exec tsx src/distGuard.ts preflight
# A page whose source is gone stays in an earlier run's output.
rm -rf apps/site/src/content
pnpm content
pnpm --filter @exwiki/content exec tsx src/distGuard.ts status
pnpm --filter @exwiki/content build
pnpm --filter @exwiki/site build
# --experimental-strip-types: native TS stripping is default only from
# Node 23.6; the floor in package.json's engines is 22, which needs the flag.
node --experimental-strip-types scripts/prerender.mts
node scripts/site-paths.mjs
pnpm exec pagefind --site apps/site/dist
# The site draws its own results; pagefind's UI and highlight scripts are served to nobody.
rm apps/site/dist/pagefind/pagefind-*ui.{js,css} apps/site/dist/pagefind/pagefind-highlight.js
