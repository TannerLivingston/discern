#!/bin/sh
# Installs Discern on a Mac or Linux computer. Paste this into Terminal:
#
#   curl -fsSL https://github.com/TannerLivingston/discern/releases/latest/download/install.sh | sh
#
# It downloads the build for this computer from the GitHub release this script came with, checks
# it against the release's SHA-256 checksums, and puts `discern` in ~/.local/bin, adding that
# folder to your shell's PATH if it isn't there yet. On a Mac it also puts Discern.command in
# ~/Applications, which starts Discern in a Terminal window when double-clicked. Nothing needs
# sudo, and running it again updates Discern. To remove Discern, delete ~/.local/bin/discern
# (and ~/Applications/Discern.command on a Mac).
#
# The release workflow fills in the two values below. For testing, DISCERN_DOWNLOAD_URL can point
# at a folder of release files instead, and DISCERN_INSTALL_DIR at another install folder.

set -eu

repository="__REPOSITORY__"
tag="__TAG__"

say() { printf '%s\n' "$*"; }
fail() { printf 'Discern was not installed: %s\n' "$*" >&2; exit 1; }

if [ -n "${DISCERN_DOWNLOAD_URL:-}" ]; then
    base_url="${DISCERN_DOWNLOAD_URL%/}"
else
    case "$repository$tag" in
        *__*) fail "this copy of the script isn't from a release. Use the install line on the release page." ;;
    esac
    base_url="https://github.com/$repository/releases/download/$tag"
fi

# Which build this computer needs.
os="$(uname -s)"
arch="$(uname -m)"
case "$os/$arch" in
    Darwin/arm64)
        build="macos-apple-silicon"; label="Mac (Apple silicon)" ;;
    Darwin/x86_64)
        # A Terminal running under Rosetta reports Intel on an Apple silicon Mac.
        if [ "$(sysctl -n sysctl.proc_translated 2>/dev/null || echo 0)" = "1" ]; then
            build="macos-apple-silicon"; label="Mac (Apple silicon)"
        else
            build="macos-intel"; label="Mac (Intel)"
        fi ;;
    Linux/x86_64 | Linux/amd64)
        build="linux-x64"; label="Linux (x64)" ;;
    *)
        fail "there's no Discern build for this computer ($os, $arch) yet." ;;
esac
archive="discern-$build.tar.gz"

command -v curl >/dev/null 2>&1 || fail "curl isn't installed."
command -v tar >/dev/null 2>&1 || fail "tar isn't installed."
if command -v sha256sum >/dev/null 2>&1; then
    sha256() { sha256sum "$1" | cut -d ' ' -f 1; }
elif command -v shasum >/dev/null 2>&1; then
    sha256() { shasum -a 256 "$1" | cut -d ' ' -f 1; }
else
    fail "there's no sha256sum or shasum to check the download with."
fi

install_dir="${DISCERN_INSTALL_DIR:-$HOME/.local/bin}"
work="$(mktemp -d "${TMPDIR:-/tmp}/discern-install.XXXXXX")"
trap 'rm -rf "$work"' EXIT

say "Downloading Discern for $label..."
curl -fsSL "$base_url/$archive" -o "$work/$archive" || fail "couldn't download $base_url/$archive"
curl -fsSL "$base_url/SHA256SUMS.txt" -o "$work/SHA256SUMS.txt" || fail "couldn't download the release's checksums."

expected="$(awk -v name="$archive" '$2 == name || $2 == "*" name { print $1 }' "$work/SHA256SUMS.txt")"
[ -n "$expected" ] || fail "the release's checksums don't list $archive."
actual="$(sha256 "$work/$archive")"
[ "$actual" = "$expected" ] || fail "the download is damaged or has been changed (its checksum doesn't match). Try again."

tar -xzf "$work/$archive" -C "$work"
[ -f "$work/discern" ] || fail "the download doesn't contain discern."
mkdir -p "$install_dir"
chmod 755 "$work/discern"
# A move replaces the file in one step, so a copy of Discern that's running keeps working.
mv -f "$work/discern" "$install_dir/discern"
version="$("$install_dir/discern" --version 2>/dev/null)" || fail "the downloaded program wouldn't start."

# Make `discern` work in new terminal windows.
display_dir="$(echo "$install_dir" | sed "s|^$HOME|~|")"
case ":${PATH}:" in
    *":$install_dir:"*)
        on_path=yes ;;
    *)
        on_path=no
        shell_name="$(basename "${SHELL:-sh}")"
        case "$shell_name" in
            zsh) profile="$HOME/.zshrc" ;;
            bash) if [ "$os" = Darwin ]; then profile="$HOME/.bash_profile"; else profile="$HOME/.bashrc"; fi ;;
            fish) profile="$HOME/.config/fish/config.fish" ;;
            *) profile="$HOME/.profile" ;;
        esac
        # Written as $HOME/... when it's in the home folder, as other installers do.
        path_text="$install_dir"
        case "$install_dir" in
            "$HOME"/*) path_text="\$HOME${install_dir#"$HOME"}" ;;
        esac
        if [ "$shell_name" = fish ]; then
            line="fish_add_path \"$path_text\""
        else
            line="export PATH=\"$path_text:\$PATH\""
        fi
        if ! grep -qsF "$line" "$profile"; then
            mkdir -p "$(dirname "$profile")"
            printf '\n# Added by the Discern installer\n%s\n' "$line" >> "$profile"
        fi ;;
esac

# On a Mac, a file to double-click (or keep in the Dock) that opens Terminal and starts Discern.
# It's made here, not downloaded, so macOS has nothing to block. It runs the program by its path,
# which `discern --update` replaces in place, so it keeps working after updates. A second install
# leaves an unchanged launcher alone (keeping it in the Dock), and rewrites one that has changed.
# Discern still installs if this fails.
make_launcher() {
    launcher_dir="$HOME/Applications"
    launcher="$launcher_dir/Discern.command"
    quoted_program="'$(printf '%s' "$install_dir/discern" | sed "s/'/'\\\\''/g")'"
    case "$repository" in
        *__*) project_page="https://github.com/TannerLivingston/discern" ;;
        *) project_page="https://github.com/$repository" ;;
    esac
    cat > "$work/Discern.command" <<EOF || return 1
#!/bin/sh
# Starts Discern in a Terminal window: double-click this file, or drag it to the Dock.
# Made by the Discern installer, which remakes it when run again. To remove it, delete it.
discern=$quoted_program
if [ -x "\$discern" ]; then
    "\$discern" "\$@"
else
    echo "Discern isn't in \$discern any more. To install it again, see $project_page"
fi
# Keep the window open, so the last thing Discern said can be read.
printf '\nPress Return to close this window.'
read -r _
exit 0
EOF
    if ! cmp -s "$work/Discern.command" "$launcher"; then
        mkdir -p "$launcher_dir" && cp "$work/Discern.command" "$launcher" || return 1
    fi
    chmod 755 "$launcher"
}
launcher=""
if [ "$os" = Darwin ]; then
    make_launcher || launcher=""
fi

say ""
say "Discern $version is installed in $display_dir."
if [ "$on_path" = yes ]; then
    say "Type discern to start it."
else
    say "Open a new Terminal window, then type discern to start it."
fi
if [ -n "$launcher" ]; then
    say "Or double-click Discern.command in ~/Applications (drag it to the Dock to keep it handy)."
fi

case "$os" in
    Darwin)
        if [ ! -d /Applications/MakeMKV.app ] && [ ! -d "$HOME/Applications/MakeMKV.app" ]; then
            say ""
            say "Discern needs MakeMKV, which isn't installed yet: https://www.makemkv.com/download/"
        fi ;;
    Linux)
        if ! command -v makemkvcon >/dev/null 2>&1; then
            say ""
            say "Discern needs MakeMKV, which isn't installed yet. How to install it on Linux:"
            say "https://github.com/TannerLivingston/discern/blob/main/docs/linux.md"
        fi ;;
esac
