# Robot Wars Sync - opened by "Robot Wars Sync.bat" in the project folder.
# Works from wherever the project is cloned. Keep this file plain ASCII (Windows PowerShell 5.1).
$ErrorActionPreference = 'Stop'   # a start-up problem ends the script, and the .bat then shows it
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()

$script:Root = Split-Path -Parent $PSScriptRoot
$script:Busy = $false
$env:GIT_TERMINAL_PROMPT = '0'   # never hang on a hidden password prompt

function Write-Log([string]$Text) {
    $logBox.AppendText(($Text -replace "`r?`n", "`r`n") + "`r`n")
}

function Set-Status([string]$Text, [string]$Color = 'Black') {
    $statusLabel.Text = $Text
    $statusLabel.ForeColor = [System.Drawing.Color]::FromName($Color)
}

# Runs git without freezing the window. Arguments are fixed strings, never user text.
function Invoke-Git([string]$Arguments, [switch]$Quiet) {
    if (-not $Quiet) { Write-Log "> git $Arguments" }
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = 'git'
    $info.Arguments = $Arguments
    $info.WorkingDirectory = $script:Root
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = $info.StandardErrorEncoding = [System.Text.Encoding]::UTF8
    $proc = [System.Diagnostics.Process]::Start($info)
    $out = $proc.StandardOutput.ReadToEndAsync()
    $err = $proc.StandardError.ReadToEndAsync()
    while (-not ($proc.HasExited -and $out.IsCompleted -and $err.IsCompleted)) {
        [System.Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 30
    }
    $text = ($out.Result + $err.Result).Trim()
    if ($text -and -not $Quiet) { Write-Log $text }
    [pscustomobject]@{ Ok = ($proc.ExitCode -eq 0); Text = $text; Out = $out.Result }
}

# Returns what this PC is missing, or nothing when all is well.
function Get-SetupProblem {
    if (-not (Get-Command git -CommandType Application -ErrorAction SilentlyContinue)) {
        return "Git is not installed on this PC.`n`nInstall it from git-scm.com (keep all the normal choices), then open this again."
    }
    if (-not (Test-Path -LiteralPath (Join-Path $script:Root '.git'))) {
        return "This folder is a plain copy (such as a ZIP download), so it cannot get or send changes.`n`nClone the project with GitHub Desktop and open Robot Wars Sync from that folder."
    }
}

function Test-Merging { (Invoke-Git 'rev-parse -q --verify MERGE_HEAD' -Quiet).Ok }

# Unity keeps this file locked while the project is open.
function Test-UnityOpen {
    $lock = Join-Path $script:Root 'Temp\UnityLockfile'
    if (-not (Test-Path -LiteralPath $lock)) { return $false }
    try { [System.IO.File]::Open($lock, 'Open', 'ReadWrite', 'None').Close(); $false } catch { $true }
}

function Find-Unity {
    $file = Join-Path $script:Root 'ProjectSettings\ProjectVersion.txt'
    $version = [regex]::Match((Get-Content -Raw -LiteralPath $file), 'm_EditorVersion:\s*(\S+)').Groups[1].Value
    $folders = @("$env:ProgramFiles\Unity\Hub\Editor")
    $custom = "$env:APPDATA\UnityHub\secondaryInstallPath.json"
    if (Test-Path -LiteralPath $custom) {
        $path = (Get-Content -Raw -LiteralPath $custom).Trim() | ConvertFrom-Json
        if ($path) { $folders += $path }
    }
    $exe = $folders | ForEach-Object { "$_\$version\Editor\Unity.exe" } |
        Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    [pscustomobject]@{ Version = $version; Exe = $exe }
}

# Lists from git, one entry per file, whatever characters the names contain.
function Get-GitList([string]$Arguments) {
    $result = Invoke-Git $Arguments -Quiet
    if (-not $result.Ok) { throw "git $Arguments failed: $($result.Text)" }
    @($result.Out.Split([char]0) | Where-Object { $_ })
}

# Runs a git command on exactly these files.
function Invoke-GitFiles([string]$Arguments, [string[]]$Files) {
    $list = [System.IO.Path]::GetTempFileName()
    try {
        [System.IO.File]::WriteAllText($list, ($Files -join "`0"), (New-Object System.Text.UTF8Encoding $false))
        $result = Invoke-Git "--literal-pathspecs $Arguments --pathspec-from-file=`"$list`" --pathspec-file-nul"
    } finally { Remove-Item -LiteralPath $list }
    if (-not $result.Ok) { throw "git $Arguments failed: $($result.Text)" }
}

# Files with unsaved-to-git changes here that GitHub's version also changes.
function Get-BlockedFiles {
    $mine = @(Get-GitList 'diff --name-only --no-renames -z HEAD') + @(Get-GitList 'ls-files --others --exclude-standard -z')
    $theirs = @(Get-GitList 'diff --name-only --no-renames -z HEAD...@{u}')
    @($mine | Where-Object { $theirs -contains $_ } | Sort-Object -Unique)
}

# Copies this PC's versions into the hidden .git folder, so Overwrite can always be undone by hand.
function Backup-Files([string[]]$Files) {
    $folder = Join-Path $script:Root ('.git\sync-backup\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
    foreach ($file in $Files) {
        $from = Join-Path $script:Root $file
        if (-not (Test-Path -LiteralPath $from -PathType Leaf)) { continue }
        $to = Join-Path $folder $file
        $null = [System.IO.Directory]::CreateDirectory((Split-Path -Parent $to))
        Copy-Item -LiteralPath $from -Destination $to -Force -ErrorAction Stop
    }
    Write-Log "Your old versions were copied to: $folder"
    $folder
}

# Puts back what Backup-Files kept. Files that were deleted here are deleted again.
function Restore-Files([string]$Folder, [string[]]$Files) {
    foreach ($file in $Files) {
        $from = Join-Path $Folder $file
        $to = Join-Path $script:Root $file
        if (Test-Path -LiteralPath $from) {
            $null = [System.IO.Directory]::CreateDirectory((Split-Path -Parent $to))
            Copy-Item -LiteralPath $from -Destination $to -Force -ErrorAction Stop
        }
        elseif (Test-Path -LiteralPath $to) { Remove-Item -LiteralPath $to -Force -ErrorAction Stop }
    }
}

# Settles every file that is still in conflict by taking one side: 2 = this PC, 3 = GitHub.
function Resolve-Conflicts([int]$Side) {
    $has = @{}
    foreach ($line in (Get-GitList 'ls-files -u -z')) {
        $info, $file = $line -split "`t", 2
        if (-not $has.ContainsKey($file)) { $has[$file] = $false }
        if ($info.EndsWith(" $Side")) { $has[$file] = $true }
    }
    $keep = @($has.Keys | Where-Object { $has[$_] })
    $gone = @($has.Keys | Where-Object { -not $has[$_] })
    if ($keep) {
        Invoke-GitFiles $(if ($Side -eq 2) { 'checkout --ours' } else { 'checkout --theirs' }) $keep
        Invoke-GitFiles 'add' $keep
    }
    if ($gone) { Invoke-GitFiles 'rm -q -f' $gone }
    if (Test-Merging) {
        $commit = Invoke-Git 'commit --no-edit'
        if (-not $commit.Ok) { throw "Could not finish the merge: $($commit.Text)" }
    }
}

# Asks what to do about files changed on both sides. Returns Overwrite, Merge or Abort.
function Show-Choice([string[]]$Files) {
    $ask = New-Object System.Windows.Forms.Form
    $ask.Text = 'Files changed in both places'
    $ask.ClientSize = New-Object System.Drawing.Size(560, 400)
    $ask.FormBorderStyle = 'FixedDialog'
    $ask.MaximizeBox = $ask.MinimizeBox = $false
    $ask.StartPosition = 'CenterParent'
    $ask.Font = $form.Font
    $add = {
        param($Type, $Y, $H, $Text)
        $c = New-Object "System.Windows.Forms.$Type"
        $c.SetBounds(20, $Y, 520, $H)
        $c.Text = $Text
        $ask.Controls.Add($c)
        $c
    }
    $null = & $add Label 14 24 'These files were changed on this PC and on GitHub:'
    $list = & $add TextBox 42 120 ($Files -join "`r`n")
    $list.Multiline = $list.ReadOnly = $true
    $list.ScrollBars = 'Both'
    $list.WordWrap = $false
    $list.TabStop = $false
    $null = & $add Label 174 150 ("OVERWRITE: use GitHub's version of these files. A copy of yours is kept.`n`n" +
        "MERGE: combine both. Where you both changed the same lines, yours is kept.`n`n" +
        'ABORT: stop and leave your files as they are.')
    $x = 20
    foreach ($name in 'Overwrite', 'Merge', 'Abort') {
        $button = New-Object System.Windows.Forms.Button
        $button.SetBounds($x, 338, 166, 44)
        $button.Text = $name.ToUpper()
        $button.Font = $bold
        $button.DialogResult = @{ Overwrite = 'Yes'; Merge = 'No'; Abort = 'Cancel' }[$name]
        $ask.Controls.Add($button)
        if ($name -eq 'Abort') { $ask.CancelButton = $button; $ask.ActiveControl = $button }
        $x += 177
    }
    $answer = $ask.ShowDialog($form)
    $ask.Dispose()
    switch ("$answer") { 'Yes' { 'Overwrite' } 'No' { 'Merge' } default { 'Abort' } }
}

# Gets the latest version. If both sides changed the same files, asks what to do with them.
function Invoke-Pull {
    if (Test-Merging) {
        Set-Status 'A merge is already half finished. Get help before syncing.' 'Firebrick'
        return $false
    }
    if (-not (Invoke-Git 'fetch').Ok) {
        Set-Status 'Could not reach GitHub. See the log below.' 'Firebrick'
        return $false
    }
    $stopped = 'Stopped. Your files are as they were, and nothing was downloaded or uploaded.'
    $choice = $null
    $folder = $null
    $null = Invoke-Git 'reset -q' -Quiet   # only un-stages; files are not touched
    $blocked = @(Get-BlockedFiles)
    if ($blocked) {
        $choice = Show-Choice $blocked
        if ($choice -eq 'Abort') { Set-Status $stopped 'DarkOrange'; return $false }
        if ($choice -eq 'Merge') {
            Invoke-GitFiles 'add' $blocked
            $commit = Invoke-Git 'commit -m "My changes before syncing"'
            if (-not $commit.Ok) {
                $null = Invoke-Git 'reset -q' -Quiet
                Set-Status 'Could not save your changes before merging. See the log.' 'Firebrick'
                return $false
            }
        } else {
            $folder = Backup-Files $blocked
            $tracked = @(Get-GitList 'ls-files -z' | Where-Object { $blocked -contains $_ })
            $extra = @($blocked | Where-Object { $tracked -notcontains $_ })
            if ($tracked) { Invoke-GitFiles 'checkout HEAD' $tracked }
            foreach ($file in $extra) { Remove-Item -LiteralPath (Join-Path $script:Root $file) -Force -ErrorAction Stop }
        }
    }
    try {
        if ((Invoke-Git 'merge --no-edit @{u}').Ok) { return $true }
        if (-not (Test-Merging)) { throw 'git could not merge.' }
        $files = @(Get-GitList 'diff --name-only --diff-filter=U -z')
        if (-not (Invoke-Git 'merge --abort').Ok) { throw 'The merge could not be undone.' }
        if ($choice -ne 'Merge') { $choice = Show-Choice $files }
        if ($choice -eq 'Abort') {
            if ($folder) { Restore-Files $folder $blocked }
            Set-Status $stopped 'DarkOrange'
            return $false
        }
        if ($choice -eq 'Overwrite') {
            $null = Backup-Files $files
            $null = Invoke-Git 'merge --no-edit @{u}'
            Resolve-Conflicts 3
        } else {
            $null = Invoke-Git 'merge --no-edit -X ours @{u}'
            Resolve-Conflicts 2
        }
        if (-not (Invoke-Git 'merge-base --is-ancestor @{u} HEAD' -Quiet).Ok) { throw 'git could not merge.' }
        return $true
    } catch {
        Write-Log "ERROR: $($_.Exception.Message)"
        if (Test-Merging) { $null = Invoke-Git 'merge --abort' }
        if ($folder) { Restore-Files $folder $blocked }
        Set-Status 'Could not get the latest changes. Your files were kept. See the log.' 'Firebrick'
        return $false
    }
}

function Start-Work {
    Set-Status 'Getting latest changes...'
    if (-not (Invoke-Pull)) { return }
    $unity = Find-Unity
    if (-not $unity.Exe) {
        Set-Status "Up to date, but Unity $($unity.Version) was not found. Open it from Unity Hub." 'DarkOrange'
        return
    }
    Start-Process -FilePath $unity.Exe -ArgumentList "-projectPath `"$($script:Root)`""
    Set-Status 'Up to date. Unity is opening...' 'ForestGreen'
}

function Complete-Work([string]$Message) {
    if (Test-Merging) {
        Set-Status 'A merge is already half finished. Get help before syncing.' 'Firebrick'
        return
    }
    Set-Status 'Saving your changes...'
    if (-not (Invoke-Git 'add -A').Ok) { Set-Status 'Could not add your files. See the log.' 'Firebrick'; return }
    if ((Invoke-Git 'diff --cached --quiet' -Quiet).Ok) {
        Write-Log 'No new changes to commit.'
    } else {
        $file = [System.IO.Path]::GetTempFileName()
        try {
            [System.IO.File]::WriteAllText($file, $Message, (New-Object System.Text.UTF8Encoding $false))
            $commit = Invoke-Git "commit -F `"$file`""
        } finally { Remove-Item -LiteralPath $file }
        if (-not $commit.Ok) { Set-Status 'Could not commit. See the log below.' 'Firebrick'; return }
        $messageBox.Clear()
    }
    Set-Status 'Getting latest changes...'
    if (-not (Invoke-Pull)) { return }
    Set-Status 'Uploading...'
    if ((Invoke-Git 'push').Ok) {
        Set-Status 'Done! Everything is on GitHub.' 'ForestGreen'
    } else {
        Set-Status 'Saved on this PC, but the upload failed. See the log below.' 'Firebrick'
    }
}

function Invoke-Action([scriptblock]$Action) {
    if ($script:Busy) { return }
    $script:Busy = $true
    $startButton.Enabled = $finishButton.Enabled = $messageBox.Enabled = $false
    try { & $Action } catch {
        Write-Log "ERROR: $($_.Exception.Message)"
        Set-Status 'Something went wrong. Is Git installed? See the log below.' 'Firebrick'
    } finally {
        $startButton.Enabled = $finishButton.Enabled = $messageBox.Enabled = $true
        $script:Busy = $false
    }
}

function Show-Message([string]$Text, [string]$Buttons = 'OK') {
    [System.Windows.Forms.MessageBox]::Show($form, $Text, 'Robot Wars Sync', $Buttons)
}

# --- Window ---
function New-Control([string]$Type, [int]$X, [int]$Y, [int]$W, [int]$H, [string]$Text) {
    $c = New-Object "System.Windows.Forms.$Type"
    $c.SetBounds($X, $Y, $W, $H)
    $c.Text = $Text
    $form.Controls.Add($c)
    $c
}

$form = New-Object System.Windows.Forms.Form
$form.Text = 'Robot Wars Sync'
$form.ClientSize = New-Object System.Drawing.Size(560, 470)
$form.FormBorderStyle = 'FixedSingle'
$form.MaximizeBox = $false
$form.StartPosition = 'CenterScreen'
$form.Font = New-Object System.Drawing.Font('Segoe UI', 10)
$bold = New-Object System.Drawing.Font('Segoe UI', 11, [System.Drawing.FontStyle]::Bold)

$startButton = New-Control Button 20 20 520 54 'START: get latest and open Unity'
$startButton.Font = $bold
$null = New-Control Label 20 92 520 24 'What did you change?'
$messageBox = New-Control TextBox 20 118 520 28 ''
$finishButton = New-Control Button 20 156 520 54 'FINISH: save and upload my changes'
$finishButton.Font = $bold
$statusLabel = New-Control Label 20 222 520 44 'Ready.'
$statusLabel.TextAlign = 'MiddleLeft'
$logBox = New-Control TextBox 20 270 520 180 ''
$logBox.Multiline = $true
$logBox.ReadOnly = $true
$logBox.ScrollBars = 'Vertical'
$logBox.Height = 180
$logBox.Font = New-Object System.Drawing.Font('Consolas', 9)

$startButton.Add_Click({
    if (Test-UnityOpen) {
        $null = Show-Message 'This project is already open in Unity. Save and close it first, then press START.'
        return
    }
    Invoke-Action { Start-Work }
})
$finishButton.Add_Click({
    $text = $messageBox.Text.Trim()
    if (-not $text) {
        $null = Show-Message 'Type a short note about what you changed first.'
        $null = $messageBox.Focus()
        return
    }
    if (Test-UnityOpen) {
        $null = Show-Message 'Unity is still open. Save your scene (Ctrl+S), use File > Save Project, close Unity, then press FINISH.'
        return
    }
    Invoke-Action { Complete-Work $text }
})
$form.Add_FormClosing({ if ($script:Busy) { $_.Cancel = $true } })

# Dot-sourcing loads the functions without showing the window (used for testing).
$ErrorActionPreference = 'Continue'
if ($MyInvocation.InvocationName -ne '.') {
    $form.Add_Shown({
        $form.Activate()
        $problem = Get-SetupProblem
        if ($problem) {
            $startButton.Enabled = $finishButton.Enabled = $false
            Set-Status 'Not set up on this PC yet.' 'Firebrick'
            Write-Log $problem
            $null = Show-Message $problem
        }
    })
    $null = $form.ShowDialog()
}
