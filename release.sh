#!/usr/bin/env bash
# Creates the Forgejo release for the current version tag and uploads the artefacts from ./dist.
# Usage: FORGEJO_TOKEN=... ./release.sh      (token needs scope write:repository)
# Note: the reverse proxy must allow large request bodies (Angie/nginx: client_max_body_size 512m;).
set -euo pipefail
cd "$(dirname "$0")"
API="${FORGEJO_API:-https://git.localnet.in/api/v1}"
REPO="${FORGEJO_REPO:-NIXschool/virtualdisk-inspector}"
VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
TAG="v$VERSION"
: "${FORGEJO_TOKEN:?FORGEJO_TOKEN not set}"
AUTH=(-H "Authorization: token $FORGEJO_TOKEN")
NOTES="dist/RELEASE-NOTES-$VERSION.md"
BODY=$(python3 -c 'import json,sys; print(json.dumps({"tag_name":sys.argv[1],"name":"VirtualDisk Inspector "+sys.argv[2],"body":open(sys.argv[3],encoding="utf-8").read(),"draft":False,"prerelease":False}))' "$TAG" "$VERSION" "$NOTES")
ID=$(curl -fsS "${AUTH[@]}" "$API/repos/$REPO/releases/tags/$TAG" 2>/dev/null | python3 -c 'import json,sys; print(json.load(sys.stdin)["id"])' 2>/dev/null || true)
if [ -z "$ID" ]; then
  ID=$(curl -fsS "${AUTH[@]}" -H "Content-Type: application/json" -d "$BODY" "$API/repos/$REPO/releases" | python3 -c 'import json,sys; print(json.load(sys.stdin)["id"])')
  echo "Release $TAG created (id $ID)"
fi
EXISTING=$(curl -fsS "${AUTH[@]}" "$API/repos/$REPO/releases/$ID/assets" | python3 -c 'import json,sys; print("\n".join(a["name"] for a in json.load(sys.stdin)))')
for f in "dist/VirtualDiskInspector-$VERSION-setup.exe" "dist/VirtualDiskInspector-$VERSION-portable.exe" "dist/vdinspect-$VERSION-win-x64.exe" "dist/SHA256SUMS-$VERSION.txt"; do
  if grep -qxF "$(basename "$f")" <<<"$EXISTING"; then echo "Skipping $(basename "$f") (already uploaded)"; continue; fi
  echo "Uploading $(basename "$f") ..."
  curl -fsS "${AUTH[@]}" -F "attachment=@$f" "$API/repos/$REPO/releases/$ID/assets?name=$(basename "$f")" >/dev/null
done
echo "Done: ${API%/api/v1}/$REPO/releases/tag/$TAG"
