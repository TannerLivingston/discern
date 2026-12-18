# Homebrew and winget

How Discern gets into Homebrew (Mac and Linux) and winget (Windows), for the repository's owner.
The Homebrew tap is set up (since 0.3.0): its steps below are kept for setting it up again, for
example with a new token. winget is prepared, and nothing is published there until you do its steps. Why these two, and
what Homebrew's main catalogue would need later, is in [ROADMAP.md](../ROADMAP.md).

Checked on 2026-12-16 with Homebrew 7.0.20 and winget's manifest schema 1.28.0 (the version the
newest manifests in `microsoft/winget-pkgs` use).

## What's already in place

| File | What it does |
|---|---|
| `packaging/homebrew/render-formula.sh` | Writes the Homebrew formula for a release, from its `SHA256SUMS.txt` |
| `packaging/winget/make-manifests.sh` | Writes the three winget manifests for a release, from its `SHA256SUMS.txt` |
| `.github/workflows/release.yml`, job `packages` | Runs both for each tag and attaches `homebrew-discern.rb` and `winget-manifests.zip` to the draft release; runs `brew style` on the formula |
| `.github/workflows/winget.yml` | When a release is published, opens its winget pull request. Does nothing until the `WINGET_TOKEN` secret exists and winget has the package |
| `.github/workflows/homebrew-tap.yml` | When a release is published, puts its formula in the tap, then installs and tests it on Mac and Linux. Does nothing until the `HOMEBREW_TAP_TOKEN` secret exists |
| `.github/workflows/tests.yml`, job `install-scripts` | ShellCheck on both scripts, and makes the files from made-up checksums on every pull request |
| `src/Extras.Core/Updates/Installation.cs` | Recognises a copy Homebrew or winget installed, and shows `brew upgrade discern` or `winget upgrade discern` instead of updating itself |

To make the files by hand for any published release:

```bash
gh release download v0.2.0 --repo TannerLivingston/discern --pattern SHA256SUMS.txt
packaging/homebrew/render-formula.sh TannerLivingston/discern v0.2.0 SHA256SUMS.txt > discern.rb
packaging/winget/make-manifests.sh TannerLivingston/discern v0.2.0 SHA256SUMS.txt winget
```

## Homebrew: the tap

A tap is a GitHub repository named `homebrew-tap` holding `Formula/discern.rb`. People install
from it with `brew install TannerLivingston/tap/discern`. No one at Homebrew reviews a tap.

The formula installs the release's own builds (it doesn't build from source), checked against the
release's checksums: Apple silicon and Intel Macs, and Linux x64. On Linux ARM, Homebrew says the
formula needs an x86_64 machine. Its notes after installing send people to makemkv.com for
MakeMKV, which Homebrew doesn't have (it disabled its MakeMKV cask on 2026-09-01). Its test checks
the version, the `--help` text, and that Discern stops with a message when there's no terminal.

### 1. Create the tap repository

1. On GitHub, choose **New repository**.
2. Owner `TannerLivingston`, name `homebrew-tap`, **Public**. Tick **Add a README file**, so the
   repository has a `main` branch for the workflow to push to.
3. Create it. Nothing else is needed in it; the workflow adds `Formula/discern.rb`.

### 2. Make a token that can push to it

1. GitHub, **Settings** (your account) > **Developer settings** > **Personal access tokens** >
   **Fine-grained tokens** > **Generate new token**.
2. Name it e.g. "Discern tap updates". Pick an expiry, and put a reminder in your calendar to
   make a new one before then: when it expires, the tap simply stops updating.
3. **Repository access**: **Only select repositories**, and pick `homebrew-tap` only.
4. **Permissions** > **Repository permissions** > **Contents**: **Read and write**. (Metadata,
   read-only, is added by itself.) Nothing else.
5. Generate it and copy it.

### 3. Give it to Discern's workflows

1. In the `discern` repository: **Settings** > **Secrets and variables** > **Actions** >
   **New repository secret**.
2. Name `HOMEBREW_TAP_TOKEN`, and paste the token as the secret.

### 4. Put the current release in the tap

1. In the `discern` repository: **Actions** > **Update the Homebrew tap** > **Run workflow**.
   It takes the latest published release. (v0.2.0 came out before formulas were attached to
   releases, so the workflow makes its formula from its checksums.)
2. Its first job pushes `Formula/discern.rb` to the tap, with a commit named `discern 0.2.0`.
   Then two more install it with `brew install`, run `brew test` and `brew audit --strict
   --online` on a Mac and on Linux. If those pass, the tap works.
3. Try it on your own Mac:

   ```bash
   brew install TannerLivingston/tap/discern
   ```

   Homebrew 7 only loads formulas from taps you trust. Naming the formula in full, as above,
   trusts it; `brew tap TannerLivingston/tap` followed by `brew install discern` would ask you to
   run `brew trust TannerLivingston/tap` first. So the README should give the full name.

   If Discern is also installed with the install line, that copy (`~/.local/bin/discern`) comes
   first on PATH. Delete it, and `~/Applications/Discern.command`, so the Homebrew copy runs.

### From then on

Each published release (not a pre-release) runs the workflow again: the tap gets the formula that
was attached to the release, and `brew upgrade` finds the new version. Check its run in the
Actions tab after publishing. The formula itself is made by `render-formula.sh`: change it there,
not in the tap.

To check a formula by hand, `brew style` reads it as a formula when it's in a folder named
`Formula`. `brew audit` only works on a tapped formula, so run
`brew audit --strict --online TannerLivingston/tap/discern` once it's in the tap.

To remove it: `brew uninstall discern`, then `brew untap TannerLivingston/tap`.

## winget

winget's catalogue is the `microsoft/winget-pkgs` repository. A new package, and each new version,
is a pull request adding three manifest files. There's no popularity bar and authors submit their
own apps.

The manifests describe Discern as a **portable** app inside the release's Windows zip: winget
unpacks `discern.exe` into its own folder (`%LOCALAPPDATA%\Microsoft\WinGet\Packages\...`) and
makes `discern` work in any new terminal. The package is `TannerLivingston.Discern`, with the
moniker `discern`, so `winget install discern` and `winget upgrade discern` work. Only an x64
installer is listed; winget uses it on Windows on ARM too. MakeMKV (`GuinpinSoft.MakeMKV` in
winget) isn't made a dependency: winget would then try to install it, which needs an
administrator, even for people who already have it from makemkv.com. The description says
Discern needs it instead.

### 1. Check the Windows build with a virus scanner

winget's checks include malware scans, and anything they flag is refused, however legitimate.
Unsigned single-file programs can trip antivirus heuristics, so look first:

1. Download `discern-windows-x64.zip` from the release.
2. Upload it to [VirusTotal](https://www.virustotal.com) and wait for every engine to finish.
3. If any flags it, especially Microsoft Defender, report it as a false positive (Defender's is at
   https://www.microsoft.com/en-us/wdsi/filesubmission), wait for the fix, and only then submit.

### 2. Get the manifests

From the release: download `winget-manifests.zip` and unpack it. (For v0.2.0, which doesn't have
one, make them with the commands at the top of this page.) It contains
`manifests/t/TannerLivingston/Discern/<version>/`, the same folders as in `winget-pkgs`, with
`TannerLivingston.Discern.yaml`, `.installer.yaml` and `.locale.en-US.yaml`. Read them over:
the publisher is your GitHub name and the licence is `GPL-3.0-only`.

### 3. Try them on a Windows PC (optional, but it catches problems before the moderators do)

In PowerShell **as administrator**, from the unpacked folder:

```powershell
winget validate --manifest manifests\t\TannerLivingston\Discern\0.2.0
winget settings --enable LocalManifestFiles
winget install --manifest manifests\t\TannerLivingston\Discern\0.2.0
```

Open a new terminal and run `discern --version`. Then `discern --update` should say to use
`winget upgrade discern` when there's a newer release, rather than updating itself.
`winget uninstall TannerLivingston.Discern` removes it again.

### 4. Submit them

Either way, the first pull request you open asks you to sign Microsoft's contributor licence
agreement: a bot comments on it, and you reply with the line it gives, of the form
`@microsoft-github-policy-service agree`. That's once, for all later submissions.

**With wingetcreate (easiest):**

```powershell
winget install Microsoft.WingetCreate
wingetcreate submit manifests\t\TannerLivingston\Discern\0.2.0
```

It asks you to sign in to GitHub in the browser, forks `winget-pkgs` for you, and opens the pull
request. (It can take a token with `--token` instead.)

**By hand, in the browser:**

1. Fork https://github.com/microsoft/winget-pkgs.
2. In your fork, **Add file** > **Upload files**, into `manifests/t/TannerLivingston/Discern/0.2.0/`
   (type the folders into the file name box), and upload the three files. Commit them to a new
   branch.
3. Open a pull request to `microsoft/winget-pkgs`, titled `New package: TannerLivingston.Discern
   version 0.2.0`, and tick the template's checklist.

### 5. Wait for the checks and a moderator

winget's pipeline checks the manifests, that the download comes from the project's own releases,
scans it for malware, and installs it on a test machine. It labels the pull request as it goes
and comments if anything fails (fix the files in the same branch and it runs again). Then a
volunteer moderator approves it. Once it's merged, `winget install discern` works within a few
hours.

### Later versions

Once the first version is merged, `.github/workflows/winget.yml` submits each published release
(not a pre-release) by itself: it takes the release's `winget-manifests.zip` and opens an
`Update: TannerLivingston.Discern to <version>` pull request with `wingetcreate submit`, from your
fork. It does nothing while winget doesn't have the package, or already has that version or an
open pull request for it. Updates go through the same checks and a moderator, so look at the pull
request after publishing, in case they ask something.

It needs a token, once:

1. GitHub, **Settings** (your account) > **Developer settings** > **Personal access tokens** >
   **Tokens (classic)** > **Generate new token (classic)**. wingetcreate doesn't take fine-grained
   tokens.
2. Name it e.g. "Discern winget updates", pick an expiry (and a calendar reminder), and tick
   **public_repo** only. It can then act on all your public repositories, which is why it's a
   secret in this repository and nowhere else.
3. In the `discern` repository, add it as the Actions secret `WINGET_TOKEN`, the same way as
   `HOMEBREW_TAP_TOKEN`.
4. **Actions** > **Update winget** > **Run workflow**, with **Dry run** ticked: it checks the
   latest release's manifests and wingetcreate without opening a pull request.

Without the secret, or when the workflow fails, submit by hand from Windows: download the
release's `winget-manifests.zip`, unpack it, and run
`wingetcreate submit manifests\t\TannerLivingston\Discern\<version>`.
