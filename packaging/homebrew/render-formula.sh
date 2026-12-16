#!/bin/sh
# Writes Discern's Homebrew formula for one release to standard output. It goes in the tap
# repository (<owner>/homebrew-tap) as Formula/discern.rb, so people can install Discern with
#
#   brew install <owner>/tap/discern
#
# and update it with `brew upgrade`. The formula installs the release's own builds for Macs
# (Apple silicon and Intel) and Linux (x64), checked against the release's SHA256SUMS.txt; it
# doesn't build Discern from source. The release workflow runs this for every tag and attaches
# the result to the draft release as homebrew-discern.rb. See docs/packaging.md.
#
# Usage:
#
#   packaging/homebrew/render-formula.sh TannerLivingston/discern v0.2.0 SHA256SUMS.txt > discern.rb

set -eu

if [ $# -ne 3 ]; then
    echo "Usage: $0 <owner/repository> <tag, e.g. v0.2.0> <the release's SHA256SUMS.txt>" >&2
    exit 2
fi
repository="$1"
tag="$2"
sums="$3"

version="${tag#v}"
if ! printf '%s\n' "$version" | grep -Eq '^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$'; then
    echo "$tag isn't a version like v1.2.3 or v1.2.3-beta.1." >&2
    exit 1
fi
[ -f "$sums" ] || { echo "There's no $sums." >&2; exit 1; }

# The checksum SHA256SUMS.txt lists for a file, in lower case as Homebrew writes them.
checksum() {
    sum="$(awk -v name="$1" '$2 == name || $2 == "*" name { print $1; exit }' "$sums")"
    if ! printf '%s\n' "$sum" | grep -Eq '^[0-9A-Fa-f]{64}$'; then
        echo "$sums has no SHA-256 checksum for $1." >&2
        exit 1
    fi
    printf '%s\n' "$sum" | tr 'A-F' 'a-f'
}
macos_apple_silicon="$(checksum discern-macos-apple-silicon.tar.gz)"
macos_intel="$(checksum discern-macos-intel.tar.gz)"
linux_x64="$(checksum discern-linux-x64.tar.gz)"

downloads="https://github.com/$repository/releases/download/$tag"

# Homebrew reads a release's version from its download address, except a pre-release's
# (v1.2.3-beta.1), so only those state it.
version_line=""
case "$version" in
    *-*) version_line="
  version \"$version\"" ;;
esac

cat <<EOF
# Discern's Homebrew formula for $tag, made by packaging/homebrew/render-formula.sh in
# https://github.com/$repository
# Each release replaces this file: change that script instead.
class Discern < Formula
  desc "Rips discs with MakeMKV, then names and files every title"
  homepage "https://github.com/$repository"
  # The Linux build: on a Mac, on_macos below gives the Mac build instead.
  url "$downloads/discern-linux-x64.tar.gz"$version_line
  sha256 "$linux_x64"
  license "GPL-3.0-only"

  livecheck do
    url :stable
    strategy :github_latest
  end

  on_macos do
    on_arm do
      url "$downloads/discern-macos-apple-silicon.tar.gz"
      sha256 "$macos_apple_silicon"
    end
    on_intel do
      url "$downloads/discern-macos-intel.tar.gz"
      sha256 "$macos_intel"
    end
  end

  # There's only an x64 build for Linux. Homebrew refuses it on ARM, with a message saying why.
  on_linux do
    depends_on arch: :x86_64
  end

  def install
    bin.install "discern"
  end

  def caveats
    <<~EOS
      Discern needs MakeMKV, which Homebrew doesn't install. Download it from:
        https://www.makemkv.com/download/
      Quit the MakeMKV app before starting Discern: they can't both use the drive.
    EOS
  end

  test do
    assert_equal version.to_s, shell_output("#{bin}/discern --version").strip

    help = shell_output("#{bin}/discern --help")
    assert_match "Usage:", help
    assert_match "discern --update", help
    assert_match "Discern/settings.json", help

    # With no terminal to ask its questions in, it says so and stops before looking for a drive.
    assert_match "run it in a terminal window", pipe_output("#{bin}/discern 2>&1", "", 1)
  end
end
EOF
