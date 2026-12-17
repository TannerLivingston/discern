#!/bin/sh
# Writes the three winget manifest files for one Discern release: the version, installer and
# default-locale (en-US) manifests. They describe the release's Windows zip as a portable app,
# so `winget install discern` unpacks discern.exe and makes `discern` work in any new terminal,
# and `winget upgrade discern` updates it. The release workflow runs this for every tag and
# attaches the result to the draft release as winget-manifests.zip. Nothing here submits them
# to winget: see docs/packaging.md.
#
# Usage:
#
#   packaging/winget/make-manifests.sh TannerLivingston/discern v0.2.0 SHA256SUMS.txt out
#
# writes out/manifests/t/TannerLivingston/Discern/0.2.0/, the same folders as in
# https://github.com/microsoft/winget-pkgs, so the folder can be copied into a clone of it.

set -eu

if [ $# -ne 4 ]; then
    echo "Usage: $0 <owner/repository> <tag, e.g. v0.2.0> <the release's SHA256SUMS.txt> <output folder>" >&2
    exit 2
fi
repository="$1"
tag="$2"
sums="$3"
output="$4"

# The schema version of the manifests: the one winget-pkgs' newest manifests use.
schema="1.28.0"

version="${tag#v}"
if ! printf '%s\n' "$version" | grep -Eq '^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$'; then
    echo "$tag isn't a version like v1.2.3 or v1.2.3-beta.1." >&2
    exit 1
fi
[ -f "$sums" ] || { echo "There's no $sums." >&2; exit 1; }

case "$repository" in
    ?*/?*) ;;
    *) echo "$repository isn't <owner>/<repository>." >&2; exit 1 ;;
esac
owner="${repository%%/*}"
identifier="$owner.Discern"
archive="discern-windows-x64.zip"

# winget manifests write checksums in upper case.
sha256="$(awk -v name="$archive" '$2 == name || $2 == "*" name { print $1; exit }' "$sums")"
if ! printf '%s\n' "$sha256" | grep -Eq '^[0-9A-Fa-f]{64}$'; then
    echo "$sums has no SHA-256 checksum for $archive." >&2
    exit 1
fi
sha256="$(printf '%s\n' "$sha256" | tr 'a-f' 'A-F')"

first_letter="$(printf '%s' "$owner" | cut -c 1 | tr 'A-Z' 'a-z')"
folder="$output/manifests/$first_letter/$owner/Discern/$version"
mkdir -p "$folder"
made_by="# Made by packaging/winget/make-manifests.sh in https://github.com/$repository"

cat > "$folder/$identifier.yaml" <<EOF
$made_by
# yaml-language-server: \$schema=https://aka.ms/winget-manifest.version.$schema.schema.json

PackageIdentifier: $identifier
PackageVersion: $version
DefaultLocale: en-US
ManifestType: version
ManifestVersion: $schema
EOF

cat > "$folder/$identifier.installer.yaml" <<EOF
$made_by
# yaml-language-server: \$schema=https://aka.ms/winget-manifest.installer.$schema.schema.json

PackageIdentifier: $identifier
PackageVersion: $version
InstallerType: zip
NestedInstallerType: portable
NestedInstallerFiles:
- RelativeFilePath: discern.exe
  PortableCommandAlias: discern
Commands:
- discern
Installers:
- Architecture: x64
  InstallerUrl: https://github.com/$repository/releases/download/$tag/$archive
  InstallerSha256: $sha256
ManifestType: installer
ManifestVersion: $schema
EOF

cat > "$folder/$identifier.locale.en-US.yaml" <<EOF
$made_by
# yaml-language-server: \$schema=https://aka.ms/winget-manifest.defaultLocale.$schema.schema.json

PackageIdentifier: $identifier
PackageVersion: $version
PackageLocale: en-US
Publisher: $owner
PublisherUrl: https://github.com/$owner
PublisherSupportUrl: https://github.com/$repository/issues
PackageName: Discern
PackageUrl: https://github.com/$repository
License: GPL-3.0-only
LicenseUrl: https://github.com/$repository/blob/HEAD/LICENSE
ShortDescription: Rips discs with MakeMKV, then names and files every title.
Description: |-
  A terminal app that works out what every title on a DVD or Blu-ray is before you rip it: the film, its other cuts and each extra.
  It looks the disc up on TheDiscDB, or matches its titles by length to the film's extras on dvdcompare.net, then has MakeMKV rip only the titles you pick, saving each one under its proper name in the folders a media server such as Jellyfin expects.
  It needs MakeMKV, from makemkv.com or with: winget install GuinpinSoft.MakeMKV
Moniker: discern
Tags:
- blu-ray
- dvd
- jellyfin
- makemkv
- media-library
- ripping
ReleaseNotesUrl: https://github.com/$repository/releases/tag/$tag
ManifestType: defaultLocale
ManifestVersion: $schema
EOF

echo "$folder"
