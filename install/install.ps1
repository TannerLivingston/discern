# Installs Discern on Windows. Paste this into PowerShell:
#
#   irm https://github.com/TannerLivingston/discern/releases/latest/download/install.ps1 | iex
#
# It downloads the Windows build from the GitHub release this script came with, checks it against
# the release's SHA-256 checksums, puts discern.exe in %LOCALAPPDATA%\Programs\Discern and adds
# that folder to your PATH, so `discern` works in PowerShell and Command Prompt. It also adds
# Discern to the Start menu. No administrator rights are needed, and running it again updates
# Discern. To remove Discern, delete that folder and the Start menu's Discern shortcut.
#
# The release workflow fills in the two values below. For testing, DISCERN_DOWNLOAD_URL can point
# at a web address serving release files instead, and DISCERN_INSTALL_DIR at another install folder.
#
# Works in Windows PowerShell 5.1 and PowerShell 7. It runs inside the window it's pasted into, so
# it never calls exit (that would close the window) and keeps its variables to itself.

& {
    $ErrorActionPreference = 'Stop'
    # Windows PowerShell downloads very slowly while it draws a progress bar.
    $ProgressPreference = 'SilentlyContinue'

    $repository = '__REPOSITORY__'
    $tag = '__TAG__'
    $failure = 'Discern was not installed: '

    function Fail([string] $message) { throw ($failure + $message) }

    function Test-SameFolder([string] $a, [string] $b) {
        [Environment]::ExpandEnvironmentVariables($a).TrimEnd('\') -ieq [Environment]::ExpandEnvironmentVariables($b).TrimEnd('\')
    }

    $work = $null
    try {
        if ($env:DISCERN_DOWNLOAD_URL) {
            $baseUrl = $env:DISCERN_DOWNLOAD_URL.TrimEnd('/')
        } elseif (($repository + $tag).Contains('__')) {
            Fail "this copy of the script isn't from a release. Use the install line on the release page."
        } else {
            $baseUrl = "https://github.com/$repository/releases/download/$tag"
        }

        # The x64 build also runs on Windows on ARM, through Windows' own emulation.
        $arch = $env:PROCESSOR_ARCHITECTURE
        if ($env:PROCESSOR_ARCHITEW6432) { $arch = $env:PROCESSOR_ARCHITEW6432 }
        if ($arch -notin 'AMD64', 'ARM64') { Fail "there's no Discern build for this computer ($arch) yet." }

        # Older Windows PowerShell setups don't offer TLS 1.2, which GitHub requires, by default.
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

        $archive = 'discern-windows-x64.zip'
        $installDir = Join-Path $env:LOCALAPPDATA 'Programs\Discern'
        if ($env:DISCERN_INSTALL_DIR) { $installDir = $env:DISCERN_INSTALL_DIR }
        $work = Join-Path ([IO.Path]::GetTempPath()) ('discern-install-' + [guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $work | Out-Null

        Write-Host 'Downloading Discern for Windows...'
        try {
            Invoke-WebRequest -Uri "$baseUrl/$archive" -OutFile (Join-Path $work $archive) -UseBasicParsing
            Invoke-WebRequest -Uri "$baseUrl/SHA256SUMS.txt" -OutFile (Join-Path $work 'SHA256SUMS.txt') -UseBasicParsing
        } catch {
            Fail "couldn't download it from $baseUrl ($($_.Exception.Message))"
        }

        $expected = $null
        foreach ($line in Get-Content -Path (Join-Path $work 'SHA256SUMS.txt')) {
            $parts = $line.Trim() -split '\s+', 2
            if ($parts.Count -eq 2 -and $parts[1].TrimStart('*') -eq $archive) { $expected = $parts[0] }
        }
        if (-not $expected) { Fail "the release's checksums don't list $archive." }
        $actual = (Get-FileHash -Algorithm SHA256 -Path (Join-Path $work $archive)).Hash
        if ($actual -ne $expected) { Fail "the download is damaged or has been changed (its checksum doesn't match). Try again." }

        Expand-Archive -Path (Join-Path $work $archive) -DestinationPath (Join-Path $work 'unpacked') -Force
        $downloaded = Join-Path $work 'unpacked\discern.exe'
        if (-not (Test-Path $downloaded)) { Fail "the download doesn't contain discern.exe." }

        New-Item -ItemType Directory -Path $installDir -Force | Out-Null
        $exe = Join-Path $installDir 'discern.exe'
        try {
            Copy-Item -Path $downloaded -Destination $exe -Force
        } catch {
            Fail "couldn't replace $exe. If Discern is open, close it, then run the installer again."
        }
        Unblock-File -Path $exe

        $version = (& $exe --version | Out-String).Trim()
        if ($LASTEXITCODE -ne 0 -or -not $version) { Fail "the downloaded program wouldn't start." }

        # Add the folder to the user's PATH for new windows. The registry is edited directly so
        # entries such as %USERPROFILE%\bin stay as they are, rather than being written back expanded.
        $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment', $true)
        try {
            $current = [string] $key.GetValue('Path', '', [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
            $entries = @($current -split ';' | Where-Object { $_ })
            $listed = @($entries | Where-Object { Test-SameFolder $_ $installDir })
            if ($listed.Count -eq 0) {
                $kind = [Microsoft.Win32.RegistryValueKind]::ExpandString
                if ($current) { $kind = $key.GetValueKind('Path') }
                $key.SetValue('Path', (($entries + $installDir) -join ';'), $kind)

                # Tell Windows the PATH changed, so windows opened from now on see it.
                if (-not ('DiscernInstaller.NativeMethods' -as [type])) {
                    Add-Type -Namespace DiscernInstaller -Name NativeMethods -MemberDefinition @'
[DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, UIntPtr wParam, string lParam, uint flags, uint timeout, out UIntPtr result);
'@
                }
                $result = [UIntPtr]::Zero
                [DiscernInstaller.NativeMethods]::SendMessageTimeout([IntPtr] 0xffff, 0x1A, [UIntPtr]::Zero, 'Environment', 2, 5000, [ref] $result) | Out-Null
            }
        } finally {
            $key.Close()
        }

        # And for this window, so `discern` works straight away.
        if (-not @($env:Path -split ';' | Where-Object { $_ -and (Test-SameFolder $_ $installDir) })) {
            $env:Path = $env:Path.TrimEnd(';') + ';' + $installDir
        }

        # A Start menu shortcut, for starting Discern without typing. It runs discern.exe through
        # Command Prompt with /k, so the window stays open when Discern finishes and its last words
        # can be read. It points at discern.exe by its path, which `discern --update` replaces in
        # place. Saving it again on a second install updates the same shortcut. Discern still
        # installs if this fails.
        $shortcut = $null
        try {
            $programs = [Environment]::GetFolderPath('Programs')
            if ($programs) {
                $shortcut = Join-Path $programs 'Discern.lnk'
                $link = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
                $link.TargetPath = Join-Path $env:SystemRoot 'System32\cmd.exe'
                $link.Arguments = '/s /k ""' + $exe + '" & echo. & echo Discern has finished. You can close this window."'
                $link.WorkingDirectory = $env:USERPROFILE
                $link.IconLocation = "$exe,0"
                $link.Description = 'Rips discs with MakeMKV, then names and files every title'
                $link.Save()
            }
        } catch {
            $shortcut = $null
        }

        Write-Host ''
        Write-Host "Discern $version is installed in $installDir."
        Write-Host 'Type discern to start it. Windows that were already open need closing and opening again first.'
        if ($shortcut) { Write-Host 'Or start it from the Start menu: type Discern there.' }

        $makeMkv = @(${env:ProgramFiles(x86)}, $env:ProgramFiles) | Where-Object { $_ } |
            ForEach-Object { Join-Path $_ 'MakeMKV\makemkvcon64.exe' } | Where-Object { Test-Path $_ }
        if (-not $makeMkv) {
            Write-Host ''
            Write-Host "Discern needs MakeMKV, which isn't installed yet: https://www.makemkv.com/download/"
        }
    } catch {
        $message = $_.Exception.Message
        if (-not $message.StartsWith($failure)) { $message = $failure + $message }
        Write-Host $message -ForegroundColor Red
    } finally {
        if ($work -and (Test-Path $work)) { Remove-Item -Path $work -Recurse -Force -ErrorAction SilentlyContinue }
    }
}
