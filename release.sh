#!/usr/bin/env bash
# Publishes the current version (Directory.Build.props) as a release with the artefacts from ./dist.
#
#   ./release.sh               all targets that have a token
#   ./release.sh forgejo       only Forgejo
#   ./release.sh github        only GitHub
#
# For each target: pushes main + tag v<version> to its git remote, creates the release
# (notes from dist/RELEASE-NOTES-<version>.md) if missing, uploads assets that are not there yet.
#
# Configuration via environment or an untracked file .release.env next to this script:
#   FORGEJO_TOKEN   token with write:repository          FORGEJO_URL    (default https://git.localnet.in)
#   FORGEJO_REPO    (default NIXschool/virtualdisk-inspector)   FORGEJO_REMOTE (default origin)
#   GITHUB_TOKEN    fine-grained token, Contents: read/write  GITHUB_REPO  (default NIXschool/virtualdisk-inspector)
#   GITHUB_REMOTE   (default github)
# Note: a reverse proxy in front of Forgejo must allow large bodies (client_max_body_size 512m;).
set -euo pipefail
cd "$(dirname "$0")"
[ -f .release.env ] && . ./.release.env

FORGEJO_URL="${FORGEJO_URL:-https://git.localnet.in}"
FORGEJO_REPO="${FORGEJO_REPO:-NIXschool/virtualdisk-inspector}"
FORGEJO_REMOTE="${FORGEJO_REMOTE:-origin}"
GITHUB_REPO="${GITHUB_REPO:-NIXschool/virtualdisk-inspector}"
GITHUB_REMOTE="${GITHUB_REMOTE:-github}"

VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
TAG="v$VERSION"
NOTES="dist/RELEASE-NOTES-$VERSION.md"
# All artefacts of this version (Windows + Linux), checksums last.
mapfile -t ASSETS < <(ls dist/VirtualDiskInspector-"$VERSION"-* dist/vdinspect-"$VERSION"-* dist/virtualdisk-inspector_"$VERSION"_* 2>/dev/null | sort)
ASSETS+=("dist/SHA256SUMS-$VERSION.txt")
for f in "$NOTES" "${ASSETS[@]}"; do [ -f "$f" ] || { echo "Missing $f – run ./build.sh first" >&2; exit 1; }; done
git rev-parse -q --verify "refs/tags/$TAG" >/dev/null || { echo "Tag $TAG missing: git tag -a $TAG -m \"VirtualDisk Inspector $VERSION\"" >&2; exit 1; }

json_body() {
  python3 -c 'import json,sys; print(json.dumps({"tag_name":sys.argv[1],"name":"VirtualDisk Inspector "+sys.argv[2],"body":open(sys.argv[3],encoding="utf-8").read(),"draft":False,"prerelease":False}))' "$TAG" "$VERSION" "$NOTES"
}
json_get() { python3 -c 'import json,sys
try: d=json.load(sys.stdin)
except Exception: d={}
print(d.get(sys.argv[1],"") if isinstance(d,dict) else "")' "$1"; }
asset_names() { python3 -c 'import json,sys; print("\n".join(a["name"] for a in json.load(sys.stdin)))'; }

push_remote() {
  local remote=$1
  echo "[$remote] pushing main and $TAG"
  git push -q "$remote" main "$TAG"
}

release_forgejo() {
  : "${FORGEJO_TOKEN:?FORGEJO_TOKEN not set}"
  local api="$FORGEJO_URL/api/v1/repos/$FORGEJO_REPO" auth=(-H "Authorization: token $FORGEJO_TOKEN")
  push_remote "$FORGEJO_REMOTE"
  local id
  id=$(curl -fsS "${auth[@]}" "$api/releases/tags/$TAG" 2>/dev/null | json_get id || true)
  if [ -z "$id" ]; then
    id=$(json_body | curl -fsS "${auth[@]}" -H "Content-Type: application/json" -d @- "$api/releases" | json_get id)
    echo "[forgejo] release $TAG created (id $id)"
  fi
  local existing; existing=$(curl -fsS "${auth[@]}" "$api/releases/$id/assets" | asset_names)
  for f in "${ASSETS[@]}"; do
    local n; n=$(basename "$f")
    if grep -qxF "$n" <<<"$existing"; then echo "[forgejo] skip $n (already uploaded)"; continue; fi
    echo "[forgejo] uploading $n"
    curl -fsS "${auth[@]}" -F "attachment=@$f" "$api/releases/$id/assets?name=$n" >/dev/null
  done
  echo "[forgejo] done: $FORGEJO_URL/$FORGEJO_REPO/releases/tag/$TAG"
}

release_github() {
  : "${GITHUB_TOKEN:?GITHUB_TOKEN not set}"
  local api="https://api.github.com/repos/$GITHUB_REPO"
  local auth=(-H "Authorization: Bearer $GITHUB_TOKEN" -H "Accept: application/vnd.github+json" -H "X-GitHub-Api-Version: 2022-11-28")
  push_remote "$GITHUB_REMOTE"
  local id
  id=$(curl -fsS "${auth[@]}" "$api/releases/tags/$TAG" 2>/dev/null | json_get id || true)
  if [ -z "$id" ]; then
    id=$(json_body | curl -fsS "${auth[@]}" -d @- "$api/releases" | json_get id)
    echo "[github] release $TAG created (id $id)"
  fi
  local existing; existing=$(curl -fsS "${auth[@]}" "$api/releases/$id/assets?per_page=100" | asset_names)
  for f in "${ASSETS[@]}"; do
    local n; n=$(basename "$f")
    if grep -qxF "$n" <<<"$existing"; then echo "[github] skip $n (already uploaded)"; continue; fi
    echo "[github] uploading $n"
    curl -fsS "${auth[@]}" -H "Content-Type: application/octet-stream" --data-binary "@$f" \
      "https://uploads.github.com/repos/$GITHUB_REPO/releases/$id/assets?name=$n" >/dev/null
  done
  echo "[github] done: https://github.com/$GITHUB_REPO/releases/tag/$TAG"
}

targets=("$@")
if [ ${#targets[@]} -eq 0 ]; then
  [ -n "${FORGEJO_TOKEN:-}" ] && targets+=(forgejo)
  [ -n "${GITHUB_TOKEN:-}" ] && targets+=(github)
  [ ${#targets[@]} -gt 0 ] || { echo "No token set (FORGEJO_TOKEN / GITHUB_TOKEN)" >&2; exit 1; }
fi
for t in "${targets[@]}"; do
  case "$t" in
    forgejo) release_forgejo ;;
    github) release_github ;;
    *) echo "Unknown target: $t (forgejo|github)" >&2; exit 1 ;;
  esac
done
