#!/usr/bin/env bash
# Copies the files of a commit onto the "public" branch as ONE new commit, for the public repo.
#
#   build/public-snapshot.sh <ref> "<message>" [<version>]
#
# The public branch has its own short history: no private commits, and every commit is signed
# with the GitHub "noreply" address from `git config todont.publicEmail` (local, never tracked),
# never the real email. With <version>, it also creates the annotated tag public/v<version>,
# which is pushed to the public repo as v<version>.
#
# It only changes the local repository. Pushing is done by hand (see CLAUDE.md, "Public repo").
set -euo pipefail

if [ $# -lt 2 ] || [ $# -gt 3 ]; then
    echo "usage: build/public-snapshot.sh <ref> \"<message>\" [<version>]" >&2
    exit 2
fi
ref="$1" message="$2" version="${3:-}"

name="$(git config user.name)"
email="$(git config todont.publicEmail || true)"
case "$email" in
    *@users.noreply.github.com) ;;
    *)
        echo "Set your GitHub noreply address first. GitHub shows it under Settings > Emails;" >&2
        echo "it ends in users.noreply.github.com. Then run:" >&2
        echo "  git config todont.publicEmail <that address>" >&2
        exit 1
        ;;
esac

if [ -n "$version" ]; then
    case "$version" in
        *[!0-9.]* | "" | .* | *. ) echo "Version must look like 0.1.0" >&2; exit 1 ;;
    esac
    if git rev-parse -q --verify "refs/tags/public/v$version" >/dev/null; then
        echo "The tag public/v$version already exists. A published version is never changed." >&2
        exit 1
    fi
fi

tree="$(git rev-parse --verify "$ref^{tree}")"
parent="$(git rev-parse -q --verify refs/heads/public || true)"
if [ -n "$parent" ] && [ "$(git rev-parse "$parent^{tree}")" = "$tree" ]; then
    echo "The public branch already has exactly these files. Nothing to do."
    commit="$parent"
else
    export GIT_AUTHOR_NAME="$name" GIT_AUTHOR_EMAIL="$email"
    export GIT_COMMITTER_NAME="$name" GIT_COMMITTER_EMAIL="$email"
    commit="$(git commit-tree "$tree" ${parent:+-p "$parent"} -m "$message")"
    git update-ref refs/heads/public "$commit" ${parent:+"$parent"}
    echo "public is now at $(git rev-parse --short "$commit"): $message"
fi

if [ -n "$version" ]; then
    GIT_COMMITTER_NAME="$name" GIT_COMMITTER_EMAIL="$email" \
        git tag -a "public/v$version" "$commit" -m "ToDon't Export $version"
    echo "Tagged public/v$version (pushed to the public repo as v$version)."
fi

# Last check: no private email anywhere in the public history.
real="$(git config user.email)"
if git log --format='%ae%n%ce' public | grep -qiF -- "$real"; then
    echo "WARNING: your real email is in the public branch history. Do not push it." >&2
    exit 1
fi
