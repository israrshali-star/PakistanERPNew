param(
    [switch]$Check
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class WhatsAppWin {
  public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc lpEnumFunc, IntPtr lParam);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
}
"@

$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$jobPath = Join-Path $dir 'send-job.json'
$statusPath = Join-Path $dir 'send-status.json'
$sentPath = Join-Path $env:LOCALAPPDATA 'PakistanAccountingERP\whatsapp-sent-company3.json'

function Write-Status($status) {
    $status.at = (Get-Date).ToUniversalTime().ToString('o')
    ($status | ConvertTo-Json -Compress -Depth 6) | Set-Content -LiteralPath $statusPath -Encoding UTF8
}

function Read-Sent {
    if (-not (Test-Path -LiteralPath $sentPath)) { return @{} }
    try {
        $raw = Get-Content -LiteralPath $sentPath -Raw | ConvertFrom-Json
        $map = @{}
        if ($raw) {
            $raw.PSObject.Properties | ForEach-Object { $map[$_.Name] = $true }
        }
        return $map
    } catch {
        return @{}
    }
}

function Save-Sent([string]$digits) {
    $sent = Read-Sent
    $sent[$digits] = $true
    ($sent | ConvertTo-Json -Compress) | Set-Content -LiteralPath $sentPath -Encoding UTF8
}

function Get-Windows {
    $windows = New-Object System.Collections.Generic.List[object]
    [WhatsAppWin]::EnumWindows({
        param($h, $l)
        if (-not [WhatsAppWin]::IsWindowVisible($h)) { return $true }
        $sb = New-Object System.Text.StringBuilder 512
        [void][WhatsAppWin]::GetWindowText($h, $sb, $sb.Capacity)
        $title = $sb.ToString()
        if ([string]::IsNullOrWhiteSpace($title)) { return $true }
        $processId = 0
        [void][WhatsAppWin]::GetWindowThreadProcessId($h, [ref]$processId)
        $proc = Get-Process -Id $processId -ErrorAction SilentlyContinue
        if (-not $proc) { return $true }
        $windows.Add([pscustomobject]@{
            Handle = $h
            Title = $title
            ProcessName = $proc.ProcessName
            ProcessId = $processId
        }) | Out-Null
        return $true
    }, [IntPtr]::Zero) | Out-Null
    return $windows
}

function Get-AddressBarUrl($hwnd) {
    try {
        $root = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
        if (-not $root) { return '' }
        $cond = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'view_1012')
        $bar = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
        if (-not $bar) {
            $editCond = New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::Edit)
            $bar = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $editCond)
        }
        if (-not $bar) { return '' }
        $pattern = $bar.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
        return [string]$pattern.Current.Value
    } catch {
        return ''
    }
}

function Find-WebWindow {
    foreach ($window in Get-Windows) {
        if ($window.ProcessName -notin @('chrome', 'msedge')) { continue }
        if ($window.Title -notmatch 'WhatsApp') { continue }
        $url = Get-AddressBarUrl $window.Handle
        if ($url -match 'web\.whatsapp\.com' -or $window.Title -match 'WhatsApp') {
            return $window
        }
    }
    return $null
}

function Find-AppWindow {
    foreach ($window in Get-Windows) {
        if ($window.ProcessName -eq 'WhatsApp.Root' -and $window.Title -eq 'WhatsApp') {
            return $window
        }
    }
    $running = Get-Process -Name 'WhatsApp.Root' -ErrorAction SilentlyContinue
    if ($running) {
        return [pscustomobject]@{ Handle = [IntPtr]::Zero; Title = 'WhatsApp'; ProcessName = 'WhatsApp.Root'; ProcessId = $running[0].Id }
    }
    return $null
}

function Get-Connection {
    $web = Find-WebWindow
    if ($web) {
        return @{ channel = 'web'; ready = $true; message = 'WhatsApp Web is connected.' }
    }
    $app = Find-AppWindow
    if ($app) {
        return @{ channel = 'app'; ready = $true; message = 'WhatsApp app is connected.' }
    }
    return @{ channel = 'none'; ready = $false; message = 'Connect WhatsApp Web or open the WhatsApp app, then send again.' }
}

function Focus-Window($hwnd) {
    if ($hwnd -eq [IntPtr]::Zero) { return $false }
    [WhatsAppWin]::ShowWindow($hwnd, 9) | Out-Null
    [WhatsAppWin]::SetForegroundWindow($hwnd) | Out-Null
    Start-Sleep -Milliseconds 400
    return $true
}

function Get-ForegroundTitle {
    $hwnd = [WhatsAppWin]::GetForegroundWindow()
    $sb = New-Object System.Text.StringBuilder 512
    [void][WhatsAppWin]::GetWindowText($hwnd, $sb, $sb.Capacity)
    return $sb.ToString()
}

function Set-AddressBar($hwnd, [string]$url) {
    $root = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'view_1012')
    $bar = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    if (-not $bar) { throw 'WhatsApp Web address bar was not found.' }
    $pattern = $bar.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    $pattern.SetValue($url)
    $bar.SetFocus()
    Start-Sleep -Milliseconds 200
    [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
}

function Send-Web([string]$digits, [string]$message) {
    $window = Find-WebWindow
    if (-not $window) { throw 'WhatsApp Web is not open.' }
    Focus-Window $window.Handle | Out-Null
    $url = 'https://web.whatsapp.com/send?phone=' + $digits + '&text=' + [uri]::EscapeDataString($message)
    Set-AddressBar $window.Handle $url
    Start-Sleep -Seconds 6
    $fresh = Find-WebWindow
    if (-not $fresh) { throw 'WhatsApp Web closed before the message was sent.' }
    Focus-Window $fresh.Handle | Out-Null
    $title = Get-ForegroundTitle
    if ($title -notmatch 'WhatsApp') { throw 'WhatsApp Web is not in front, so the message was not sent.' }
    $current = Get-AddressBarUrl $fresh.Handle
    if ($current -and $current -notmatch [regex]::Escape($digits) -and $current -notmatch 'web\.whatsapp\.com') {
        throw 'WhatsApp Web did not open that customer chat.'
    }
    [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
    Start-Sleep -Seconds 2
}

function Start-WhatsAppApp {
    $pkg = Get-AppxPackage '5319275A.WhatsAppDesktop' -ErrorAction SilentlyContinue
    if ($pkg) {
        Start-Process ("shell:AppsFolder\" + $pkg.PackageFamilyName + "!App")
        return
    }
    Start-Process 'whatsapp:'
}

function Send-App([string]$digits, [string]$message) {
    if (-not (Find-AppWindow)) { Start-WhatsAppApp }
    Start-Process ("whatsapp://send?phone=" + $digits)
    Start-Sleep -Seconds 4
    $window = Find-AppWindow
    if ($window -and $window.Handle -ne [IntPtr]::Zero) {
        Focus-Window $window.Handle | Out-Null
    }
    $title = Get-ForegroundTitle
    if ($title -notmatch 'WhatsApp') { throw 'WhatsApp app is not in front, so the message was not sent.' }
    [System.Windows.Forms.Clipboard]::SetText($message)
    Start-Sleep -Milliseconds 200
    [System.Windows.Forms.SendKeys]::SendWait('^v')
    Start-Sleep -Milliseconds 400
    [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
    Start-Sleep -Seconds 2
}

if ($Check) {
    Get-Connection | ConvertTo-Json -Compress
    exit 0
}

if (-not (Test-Path -LiteralPath $jobPath)) {
    Write-Status @{ state = 'failed'; message = 'No WhatsApp send job was found.' }
    exit 1
}

$job = Get-Content -LiteralPath $jobPath -Raw | ConvertFrom-Json
$message = [string]$job.message
$numbers = @($job.numbers | ForEach-Object { ([string]$_) -replace '\D', '' } | Where-Object { $_ -match '^923\d{9}$' } | Select-Object -Unique)
if ([string]::IsNullOrWhiteSpace($message) -or $numbers.Count -eq 0) {
    Write-Status @{ state = 'failed'; message = 'No message or customers to send.' }
    exit 1
}

$connection = Get-Connection
if (-not $connection.ready) {
    Write-Status @{ state = 'failed'; message = $connection.message }
    exit 1
}

$already = Read-Sent
$pending = @($numbers | Where-Object { -not $already.ContainsKey($_) })
$sentNumbers = New-Object System.Collections.Generic.List[string]
$failedNumbers = New-Object System.Collections.Generic.List[string]
Write-Status @{
    state = 'sending'
    channel = $connection.channel
    sent = 0
    failed = 0
    total = $pending.Count
    sentNumbers = @()
    failedNumbers = @()
    message = $connection.message
}

for ($i = 0; $i -lt $pending.Count; $i++) {
    $digits = $pending[$i]
    Write-Status @{
        state = 'sending'
        channel = $connection.channel
        sent = $sentNumbers.Count
        failed = $failedNumbers.Count
        total = $pending.Count
        current = $digits
        sentNumbers = @($sentNumbers)
        failedNumbers = @($failedNumbers)
    }
    try {
        if ($connection.channel -eq 'web') {
            Send-Web $digits $message
        } else {
            Send-App $digits $message
        }
        Save-Sent $digits
        $sentNumbers.Add($digits) | Out-Null
    } catch {
        $failedNumbers.Add($digits) | Out-Null
        Write-Status @{
            state = 'sending'
            channel = $connection.channel
            sent = $sentNumbers.Count
            failed = $failedNumbers.Count
            total = $pending.Count
            current = $digits
            message = $_.Exception.Message
            sentNumbers = @($sentNumbers)
            failedNumbers = @($failedNumbers)
        }
    }
    if ($i -lt $pending.Count - 1) {
        Start-Sleep -Seconds 5
    }
}

$doneMessage = if ($failedNumbers.Count -and -not $sentNumbers.Count) {
    'No messages were sent. Keep WhatsApp Web or the WhatsApp app connected, then send again.'
} elseif ($failedNumbers.Count) {
    "Sent $($sentNumbers.Count). $($failedNumbers.Count) could not be sent."
} else {
    "Sent $($sentNumbers.Count) message(s), one by one."
}

Write-Status @{
    state = if ($failedNumbers.Count -and -not $sentNumbers.Count) { 'failed' } else { 'done' }
    channel = $connection.channel
    sent = $sentNumbers.Count
    failed = $failedNumbers.Count
    total = $pending.Count
    sentNumbers = @($sentNumbers)
    failedNumbers = @($failedNumbers)
    message = $doneMessage
}

if ($failedNumbers.Count -and -not $sentNumbers.Count) { exit 1 }
exit 0
