# Discern on Ubuntu or Linux Mint

Discern itself installs with one line, as on a Mac. MakeMKV takes a few more steps on Linux: it
isn't in Ubuntu's or Mint's software store, so you build it from MakeMKV's own download. That takes
about five minutes. These steps are for Ubuntu 24.04 and Linux Mint 22, and should work on other
recent versions of either.

Each step is a command to paste into the Terminal (Ctrl+Alt+T opens one) and run with Enter.
Commands that start with `sudo` ask for your password.

## 1. Install MakeMKV

First, the tools and libraries MakeMKV needs to build:

```bash
sudo apt install build-essential pkg-config libc6-dev libssl-dev libexpat1-dev libavcodec-dev libgl1-mesa-dev qtbase5-dev zlib1g-dev
```

Then download the two files linked at the top of MakeMKV's
[Linux page](https://forum.makemkv.com/forum/viewtopic.php?f=3&t=224):
`makemkv-oss-….tar.gz` and `makemkv-bin-….tar.gz`. Their version numbers can differ slightly;
that's normal. Save both in your Downloads folder, then build and install them:

```bash
cd ~/Downloads && tar xzf makemkv-oss-*.tar.gz && tar xzf makemkv-bin-*.tar.gz
```

```bash
cd ~/Downloads/makemkv-oss-*/ && ./configure && make && sudo make install
```

```bash
cd ~/Downloads/makemkv-bin-*/ && make && sudo make install
```

The last one shows MakeMKV's licence first: read it, press **q**, then type **yes**.

Check it's installed. This should print `/usr/bin/makemkvcon`:

```bash
which makemkvcon
```

**Why not the Flatpak or Snap?** Flathub's MakeMKV is a community package, and it can only save
into your Videos folder, not your library folder or NAS. Its `makemkvcon` also isn't where Discern
looks. MakeMKV's own build has neither problem.

## 2. Register MakeMKV

MakeMKV needs a key, the same as on a Mac or Windows. Open **MakeMKV** from your apps menu, choose
**Help → Register**, and paste either your purchased key or the free beta key from MakeMKV's
[beta key page](https://forum.makemkv.com/forum/viewtopic.php?f=5&t=1053). The beta key lasts
a few months at a time; when it runs out, MakeMKV says so, and you paste the new one the same way.
Then close MakeMKV: only one program can use the drive at a time.

## 3. Check MakeMKV can see the drive

Put a disc in and run:

```bash
makemkvcon -r info disc:9999 | grep DRV:
```

A line with your drive's name and the disc's title means it's working. If no line names your
drive, Linux isn't letting MakeMKV talk to it yet. Two things fix that:

- MakeMKV talks to drives through Linux's `sg` module. Load it now, and at every start-up:

  ```bash
  sudo modprobe sg && echo sg | sudo tee /etc/modules-load.d/sg.conf
  ```

- Your user needs to be in the `cdrom` group. It is on most installs. Check with `groups`; if
  `cdrom` isn't listed, add it, then log out and back in:

  ```bash
  sudo usermod -aG cdrom $USER
  ```

For 4K UHD discs, the drive needs firmware MakeMKV can use (LibreDrive), as on any computer.

## 4. Install Discern

```bash
curl -fsSL https://github.com/TannerLivingston/discern/releases/latest/download/install.sh | sh
```

Then open a new Terminal window and type `discern`. To pick folders in a window rather than typing
their path, Discern uses zenity, which Ubuntu and Mint include. If it's missing:
`sudo apt install zenity`.

## 5. A library on a NAS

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
- **MakeMKV:** download the two new files from its Linux page and repeat the build commands in
  step 1. Delete the old files and folders from Downloads first, so the commands find only the new ones.
