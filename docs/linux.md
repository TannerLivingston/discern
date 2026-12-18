# Discern on Linux

Discern installs with one line, as on a Mac. What takes a little more on Linux is MakeMKV, which
Discern runs to read and rip discs, and which most distributions' software stores don't have. This
page covers what Discern needs from MakeMKV, and the Linux-specific things around Discern itself.

The commands go in a terminal. Those starting with `sudo` ask for your password. Where a command
installs a package it's written for Ubuntu and Mint (`apt`): on Fedora use `dnf`, on Arch `pacman`.

## 1. MakeMKV

Discern needs MakeMKV's command-line program, `makemkvcon`, installed as an ordinary program: it
looks in `/usr/bin`, `/usr/local/bin` and the folders on your PATH. Two ways to get it:

- **Build it from MakeMKV's own download.** This works on any distribution and takes a few minutes.
  MakeMKV's [Linux page](https://forum.makemkv.com/forum/viewtopic.php?f=3&t=224) has the
  downloads, the build steps, and the packages to install first on Ubuntu, Mint and Debian. On
  other distributions, install their equivalents of those packages.
- **Or your distribution's own package,** where there is one: `makemkv` in the
  [AUR](https://aur.archlinux.org/packages/makemkv) on Arch, `media-video/makemkv` on
  [Gentoo](https://packages.gentoo.org/packages/media-video/makemkv), and `makemkv` on NixOS.
  Volunteers keep these up, so they can lag behind MakeMKV's own releases.

Not the Flatpak or the Snap: their sandbox keeps `makemkvcon` where Discern can't run it, and lets
MakeMKV save only into a few folders (Flathub's, only your Videos folder), not your library.

Check it's installed. This should print where `makemkvcon` is:

```bash
which makemkvcon
```

Then register MakeMKV as on any computer: open the MakeMKV app, choose **Help → Register**, and
paste your key or the free [beta key](https://forum.makemkv.com/forum/viewtopic.php?f=5&t=1053).
Close the MakeMKV app before starting Discern: only one program can use the drive at a time.

If MakeMKV is somewhere Discern doesn't look, set `MakeMkvPath` in Discern's settings file,
`~/.config/Discern/settings.json`, to its full path.

## 2. If Discern finds no drive

Put a disc in and ask MakeMKV which drives it sees:

```bash
makemkvcon -r info disc:9999 | grep DRV:
```

A line with your drive's name and the disc's title means it's working. If no line names your
drive, Linux isn't letting MakeMKV talk to it yet. Two things fix that:

- MakeMKV talks to drives through Linux's `sg` module. Load it now, and at every start-up:

  ```bash
  sudo modprobe sg && echo sg | sudo tee /etc/modules-load.d/sg.conf
  ```

- Your user may need to be in the `cdrom` group, though most desktops give the person logged in
  the drive anyway. Check with `groups`; if `cdrom` isn't listed and the drive still isn't seen,
  add it, then log out and back in:

  ```bash
  sudo usermod -aG cdrom $USER
  ```

For 4K UHD discs, the drive needs firmware MakeMKV can use (LibreDrive), as on any computer.

## 3. Install Discern

```bash
curl -fsSL https://github.com/TannerLivingston/discern/releases/latest/download/install.sh | sh
```

Then open a new terminal window and type `discern`. It's built for x64 Linux. To pick folders in a
window rather than typing their path, Discern uses zenity or kdialog, which most desktops include.
If you have neither: `sudo apt install zenity`.

## 4. A library on a NAS

Skip this if your library is on this computer or a drive plugged into it. When you open a NAS
share in the Files app, it's reached through a path like
`/run/user/1000/gvfs/smb-share:server=nas,share=movies`. That path only exists while you're logged
in, and it's slow to write large files to. Mounting the share as an ordinary folder works better.
For a Windows-style (SMB) share:

```bash
sudo apt install cifs-utils && sudo mkdir -p /mnt/nas
```

Put the NAS's user name and password in a file only you can read:

```bash
printf 'username=YOUR_NAS_USER\npassword=YOUR_NAS_PASSWORD\n' > ~/.nas-credentials && chmod 600 ~/.nas-credentials
```

Then add the share to `/etc/fstab`, replacing `NAS` with your NAS's name or IP address and
`Movies` with the share's name:

```bash
echo "//NAS/Movies /mnt/nas cifs credentials=$HOME/.nas-credentials,uid=$(id -u),gid=$(id -g),iocharset=utf8,nofail,x-systemd.automount 0 0" | sudo tee -a /etc/fstab
```

```bash
sudo systemctl daemon-reload && ls /mnt/nas
```

The last command should list what's on the share. From now on it's at `/mnt/nas` whenever the NAS
is reachable. Choose that folder (or the folder for your films inside it) as your library when
Discern asks. If your NAS shares over NFS instead, its own help pages give the line for `/etc/fstab`.

## Updating

- **Discern** says when there's a newer version when it starts. Press **U** to update.
- **MakeMKV:** the way you installed it. A build from MakeMKV's download is updated by building the
  new version the same way. The beta key runs out every few months: MakeMKV says so, and you paste
  the new one from the beta key page.
