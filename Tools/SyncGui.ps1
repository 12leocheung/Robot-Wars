# Robot Wars Sync - opened by "Robot Wars Sync.bat" in the project folder.
# Works from wherever the project is cloned. Keep this file plain ASCII (Windows PowerShell 5.1).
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
    $proc = [System.Diagnostics.Process]::Start($info)
    $out = $proc.StandardOutput.ReadToEndAsync()
    $err = $proc.StandardError.ReadToEndAsync()
    while (-not ($proc.HasExited -and $out.IsCompleted -and $err.IsCompleted)) {
        [System.Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 30
    }
    $text = ($out.Result + $err.Result).Trim()
    if ($text -and -not $Quiet) { Write-Log $text }
    [pscustomobject]@{ Ok = ($proc.ExitCode -eq 0); Text = $text }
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

# Pulls. If both people changed the same thing, undoes the merge so no files are left broken.
function Invoke-Pull {
    if (Test-Merging) {
        Set-Status 'A merge is already half finished. Get help before syncing.' 'Firebrick'
        return $false
    }
    if ((Invoke-Git 'pull --no-rebase --no-edit').Ok) { return $true }
    if (Test-Merging) {
        $undo = Invoke-Git 'merge --abort'
        if ($undo.Ok) {
            Set-Status 'CONFLICT: you both changed the same file. Nothing was lost; get help merging.' 'Firebrick'
        } else {
            Set-Status 'CONFLICT, and it could not be undone. Get help before continuing.' 'Firebrick'
        }
    } else {
        Set-Status 'Could not get the latest changes. See the log below.' 'Firebrick'
    }
    return $false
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
if ($MyInvocation.InvocationName -ne '.') { $null = $form.ShowDialog() }
