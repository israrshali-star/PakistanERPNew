param(
    [switch]$Check,
    [switch]$Listen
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
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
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
        if (-not [WhatsAppWin]::IsWindowVisible($h) -and -not [WhatsAppWin]::IsIconic($h)) { return $true }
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

function Find-WhatsAppTab($hwnd) {
    try {
        $root = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
        if (-not $root) { return $null }
        $tabCond = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::TabItem)
        $tabs = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $tabCond)
        for ($i = 0; $i -lt $tabs.Count; $i++) {
            if ($tabs.Item($i).Current.Name -match 'WhatsApp') {
                return $tabs.Item($i)
            }
        }
    } catch {
    }
    return $null
}

function Select-WhatsAppTab($hwnd) {
    $tab = Find-WhatsAppTab $hwnd
    if (-not $tab) { return $false }
    try {
        $pattern = $tab.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
        $pattern.Select()
        Start-Sleep -Milliseconds 500
        return $true
    } catch {
        return $false
    }
}

function Find-WebWindow {
    foreach ($window in Get-Windows) {
        if ($window.ProcessName -notin @('chrome', 'msedge', 'firefox')) { continue }
        $url = ''
        if ($window.Title -match 'WhatsApp') {
            $url = Get-AddressBarUrl $window.Handle
        }
        if ($window.Title -match 'WhatsApp' -or $url -match 'web\.whatsapp\.com' -or (Find-WhatsAppTab $window.Handle)) {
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

function Get-WhatsAppUiWindows {
    $windows = New-Object System.Collections.Generic.List[object]
    [WhatsAppWin]::EnumWindows({
        param($h, $l)
        $sb = New-Object System.Text.StringBuilder 512
        [void][WhatsAppWin]::GetWindowText($h, $sb, $sb.Capacity)
        $title = $sb.ToString()
        $processId = 0
        [void][WhatsAppWin]::GetWindowThreadProcessId($h, [ref]$processId)
        $proc = Get-Process -Id $processId -ErrorAction SilentlyContinue
        if (-not $proc) { return $true }
        $isApp = $proc.ProcessName -in @('WhatsApp.Root', 'msedgewebview2') -and $title -match 'WhatsApp'
        $isWeb = $proc.ProcessName -in @('chrome', 'msedge', 'firefox') -and $title -match 'WhatsApp'
        if ($isApp -or $isWeb) {
            $windows.Add([pscustomobject]@{ Handle = $h; Title = $title; ProcessName = $proc.ProcessName }) | Out-Null
        }
        return $true
    }, [IntPtr]::Zero) | Out-Null
    return $windows
}

function Test-WhatsAppHasName([string[]]$names) {
    foreach ($window in Get-WhatsAppUiWindows) {
        if ($window.Handle -eq [IntPtr]::Zero) { continue }
        try {
            $root = [System.Windows.Automation.AutomationElement]::FromHandle($window.Handle)
            if (-not $root) { continue }
            foreach ($name in $names) {
                $cond = New-Object System.Windows.Automation.PropertyCondition(
                    [System.Windows.Automation.AutomationElement]::NameProperty, $name)
                $found = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
                if ($found) { return $true }
            }
        } catch {
        }
    }
    return $false
}

function Get-WhatsAppUiText {
    $parts = New-Object System.Collections.Generic.List[string]
    foreach ($window in Get-WhatsAppUiWindows) {
        if ($window.Handle -eq [IntPtr]::Zero) { continue }
        try {
            $root = [System.Windows.Automation.AutomationElement]::FromHandle($window.Handle)
            if (-not $root) { continue }
            $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
            $limit = [Math]::Min(80, $all.Count)
            for ($i = 0; $i -lt $limit; $i++) {
                $name = $all.Item($i).Current.Name
                if (-not [string]::IsNullOrWhiteSpace($name)) { $parts.Add($name) }
            }
        } catch {
        }
    }
    return ($parts -join "`n")
}

function Test-WhatsAppLoginScreen {
    return Test-WhatsAppHasName @(
        'Welcome to WhatsApp',
        'Log in to WhatsApp',
        'Log in with phone number',
        'Scan this QR code to link a device',
        'Log in'
    )
}

function Test-WhatsAppChatScreen {
    return Test-WhatsAppHasName @(
        'Search or start a new chat',
        'Search or start new chat',
        'New chat',
        'Chat list',
        'Chats'
    )
}

function Restore-WhatsAppWindow {
    $app = Find-AppWindow
    if ($app -and $app.Handle -ne [IntPtr]::Zero) {
        [WhatsAppWin]::ShowWindow($app.Handle, 9) | Out-Null
        Start-Sleep -Milliseconds 700
    }
    $web = Find-WebWindow
    if ($web -and $web.Handle -ne [IntPtr]::Zero) {
        [WhatsAppWin]::ShowWindow($web.Handle, 9) | Out-Null
        Start-Sleep -Milliseconds 400
        Select-WhatsAppTab $web.Handle | Out-Null
    }
}

function Get-Connection {
    param([switch]$StartIfMissing)

    $web = Find-WebWindow
    $app = Find-AppWindow
    if (-not $web -and -not $app -and $StartIfMissing) {
        Start-WhatsAppApp
        for ($wait = 0; $wait -lt 12; $wait++) {
            Start-Sleep -Milliseconds 500
            $web = Find-WebWindow
            $app = Find-AppWindow
            if ($web -or $app) { break }
        }
    }
    if (-not $web -and -not $app) {
        return @{ channel = 'none'; ready = $false; message = 'Connect your phone to WhatsApp on this computer, then send again.' }
    }

    if ($web -and $StartIfMissing) {
        Select-WhatsAppTab $web.Handle | Out-Null
    }

    $channel = if ($web) { 'web' } else { 'app' }
    for ($attempt = 0; $attempt -lt 3; $attempt++) {
        if (Test-WhatsAppLoginScreen) {
            return @{ channel = $channel; ready = $false; message = 'WhatsApp is open, but your phone is not connected. Scan the QR code, then send again.' }
        }
        if (Test-WhatsAppChatScreen) {
            $message = if ($channel -eq 'web') { 'WhatsApp Web is connected.' } else { 'WhatsApp app is connected.' }
            return @{ channel = $channel; ready = $true; message = $message }
        }
        if ($attempt -eq 0) {
            Restore-WhatsAppWindow
        } else {
            Start-Sleep -Milliseconds 400
        }
    }

    return @{ channel = $channel; ready = $false; message = 'WhatsApp is open, but your phone is not connected. Scan the QR code, then send again.' }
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

function Test-NumberNotOnWhatsApp {
    if (Test-WhatsAppHasName @(
        'Phone number shared via url is invalid.',
        'The phone number shared via url is invalid.',
        'Invite to WhatsApp'
    )) {
        return $true
    }
    $text = Get-WhatsAppUiText
    return [bool]($text -match "isn't on WhatsApp|is not on WhatsApp|not on WhatsApp|shared via url is invalid")
}

function Dismiss-WhatsAppNotice {
    foreach ($window in Get-Windows) {
        $isApp = $window.ProcessName -in @('WhatsApp.Root', 'msedgewebview2') -and $window.Title -match 'WhatsApp'
        $isWeb = $window.ProcessName -in @('chrome', 'msedge', 'firefox') -and $window.Title -match 'WhatsApp'
        if (-not ($isApp -or $isWeb)) { continue }
        if ($window.Handle -eq [IntPtr]::Zero) { continue }
        try {
            $root = [System.Windows.Automation.AutomationElement]::FromHandle($window.Handle)
            if (-not $root) { continue }
            $cond = New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::NameProperty, 'OK')
            $button = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
            if ($button) {
                $pattern = $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
                $pattern.Invoke()
                Start-Sleep -Milliseconds 400
                return
            }
        } catch {
        }
    }
    [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
    Start-Sleep -Milliseconds 300
}

function Assert-NumberOnWhatsApp {
    for ($attempt = 0; $attempt -lt 4; $attempt++) {
        if (Test-NumberNotOnWhatsApp) {
            Dismiss-WhatsAppNotice
            throw 'NOT_ON_WHATSAPP'
        }
        Start-Sleep -Milliseconds 400
    }
}

function Send-Web([string]$digits, [string]$message) {
    $window = Find-WebWindow
    if (-not $window) { throw 'WhatsApp Web is not open.' }
    Focus-Window $window.Handle | Out-Null
    Select-WhatsAppTab $window.Handle | Out-Null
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
    Assert-NumberOnWhatsApp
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
    Assert-NumberOnWhatsApp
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

function Write-HttpResponse($stream, [int]$statusCode, [string]$body, [string]$origin) {
    $statusText = if ($statusCode -eq 200) { 'OK' } elseif ($statusCode -eq 204) { 'No Content' } elseif ($statusCode -eq 409) { 'Conflict' } else { 'Bad Request' }
    $allowOrigin = if ([string]::IsNullOrWhiteSpace($origin)) { '*' } else { $origin }
    $payload = [System.Text.Encoding]::UTF8.GetBytes($(if ($null -eq $body) { '' } else { $body }))
    $header = "HTTP/1.1 $statusCode $statusText`r`nContent-Type: application/json; charset=utf-8`r`nAccess-Control-Allow-Origin: $allowOrigin`r`nAccess-Control-Allow-Methods: GET, POST, OPTIONS`r`nAccess-Control-Allow-Headers: content-type`r`nAccess-Control-Allow-Private-Network: true`r`nContent-Length: $($payload.Length)`r`nConnection: close`r`n`r`n"
    $headerBytes = [System.Text.Encoding]::ASCII.GetBytes($header)
    $stream.Write($headerBytes, 0, $headerBytes.Length)
    if ($payload.Length -gt 0) {
        $stream.Write($payload, 0, $payload.Length)
    }
}

function Read-HttpRequest($stream) {
    $headerBytes = New-Object System.Collections.Generic.List[byte]
    while ($true) {
        $value = $stream.ReadByte()
        if ($value -lt 0) { return $null }
        $headerBytes.Add([byte]$value)
        $count = $headerBytes.Count
        if ($count -ge 4 -and $headerBytes[$count - 4] -eq 13 -and $headerBytes[$count - 3] -eq 10 -and $headerBytes[$count - 2] -eq 13 -and $headerBytes[$count - 1] -eq 10) {
            break
        }
        if ($count -gt 65536) { return $null }
    }
    $headerText = [System.Text.Encoding]::ASCII.GetString($headerBytes.ToArray())
    $lines = $headerText -split "`r`n"
    if ($lines.Count -lt 1 -or [string]::IsNullOrWhiteSpace($lines[0])) { return $null }
    $parts = $lines[0].Split(' ')
    if ($parts.Count -lt 2) { return $null }
    $headers = @{}
    for ($i = 1; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ([string]::IsNullOrEmpty($line)) { continue }
        $sep = $line.IndexOf(':')
        if ($sep -gt 0) {
            $headers[$line.Substring(0, $sep).Trim().ToLowerInvariant()] = $line.Substring($sep + 1).Trim()
        }
    }
    $body = ''
    $length = 0
    if ($headers.ContainsKey('content-length')) {
        [void][int]::TryParse($headers['content-length'], [ref]$length)
    }
    if ($length -gt 0) {
        $bytes = New-Object byte[] $length
        $read = 0
        while ($read -lt $length) {
            $n = $stream.Read($bytes, $read, $length - $read)
            if ($n -le 0) { break }
            $read += $n
        }
        $body = [System.Text.Encoding]::UTF8.GetString($bytes, 0, $read)
    }
    return @{
        Method = $parts[0]
        Path = $parts[1]
        Origin = $headers['origin']
        Body = $body
    }
}

function Test-SendRunning {
    if (-not (Test-Path -LiteralPath $statusPath)) { return $false }
    try {
        $status = Get-Content -LiteralPath $statusPath -Raw | ConvertFrom-Json
        return $status.state -in @('starting', 'sending', 'connected')
    } catch {
        return $false
    }
}

function Start-SendJob([string]$message, $numbers) {
    $clean = @($numbers | ForEach-Object { ([string]$_) -replace '\D', '' } | Where-Object { $_ -match '^923\d{9}$' } | Select-Object -Unique)
    if ([string]::IsNullOrWhiteSpace($message) -or $clean.Count -eq 0) {
        throw 'No message or customers to send.'
    }
    @{ message = $message; numbers = $clean } | ConvertTo-Json -Compress | Set-Content -LiteralPath $jobPath -Encoding UTF8
    Write-Status @{ state = 'starting'; sent = 0; failed = 0; total = $clean.Count }
    Start-Process -FilePath 'powershell' -ArgumentList '-NoProfile -STA -ExecutionPolicy Bypass -File send-one-by-one.ps1' -WorkingDirectory $dir -WindowStyle Hidden
}

if ($Listen) {
    $listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, 17865)
    $listener.Start()
    while ($true) {
        $client = $listener.AcceptTcpClient()
        try {
            $stream = $client.GetStream()
            $request = Read-HttpRequest $stream
            if (-not $request) { continue }
            $origin = [string]$request.Origin
            if ($request.Method -eq 'OPTIONS') {
                Write-HttpResponse $stream 204 '' $origin
                continue
            }
            if ($request.Method -eq 'GET' -and $request.Path -eq '/connection') {
                Write-HttpResponse $stream 200 ((Get-Connection | ConvertTo-Json -Compress)) $origin
                continue
            }
            if ($request.Method -eq 'GET' -and $request.Path -eq '/status') {
                $status = if (Test-Path -LiteralPath $statusPath) { (Get-Content -LiteralPath $statusPath -Raw).TrimStart([char]0xFEFF) } else { '{"state":"idle"}' }
                Write-HttpResponse $stream 200 $status $origin
                continue
            }
            if ($request.Method -eq 'POST' -and $request.Path -eq '/send') {
                if (Test-SendRunning) {
                    Write-HttpResponse $stream 409 '{"message":"WhatsApp is already sending. Wait until that send finishes."}' $origin
                    continue
                }
                $job = $request.Body | ConvertFrom-Json
                Start-SendJob ([string]$job.message) $job.numbers
                Write-HttpResponse $stream 200 '{"success":true,"message":"Sending one by one through WhatsApp on this computer."}' $origin
                continue
            }
            Write-HttpResponse $stream 400 '{"message":"Unknown WhatsApp helper request."}' $origin
        } catch {
            try { Write-HttpResponse $client.GetStream() 400 ('{"message":"' + ($_.Exception.Message -replace '"', '') + '"}') '' } catch {}
        } finally {
            $client.Close()
        }
    }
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

Restore-WhatsAppWindow
$connection = Get-Connection -StartIfMissing
if (-not $connection.ready) {
    Write-Status @{ state = 'failed'; message = $connection.message }
    exit 1
}

$already = Read-Sent
$pending = @($numbers | Where-Object { -not $already.ContainsKey($_) })
$sentNumbers = New-Object System.Collections.Generic.List[string]
$failedNumbers = New-Object System.Collections.Generic.List[string]
$skippedNumbers = New-Object System.Collections.Generic.List[string]
Write-Status @{
    state = 'sending'
    channel = $connection.channel
    sent = 0
    failed = 0
    skipped = 0
    total = $pending.Count
    sentNumbers = @()
    failedNumbers = @()
    skippedNumbers = @()
    message = $connection.message
}

for ($i = 0; $i -lt $pending.Count; $i++) {
    $digits = $pending[$i]
    Write-Status @{
        state = 'sending'
        channel = $connection.channel
        sent = $sentNumbers.Count
        failed = $failedNumbers.Count
        skipped = $skippedNumbers.Count
        total = $pending.Count
        current = $digits
        sentNumbers = @($sentNumbers)
        failedNumbers = @($failedNumbers)
        skippedNumbers = @($skippedNumbers)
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
        if ($_.Exception.Message -eq 'NOT_ON_WHATSAPP') {
            $skippedNumbers.Add($digits) | Out-Null
            Write-Status @{
                state = 'sending'
                channel = $connection.channel
                sent = $sentNumbers.Count
                failed = $failedNumbers.Count
                skipped = $skippedNumbers.Count
                total = $pending.Count
                current = $digits
                message = 'This number is not on WhatsApp. Skipping to the next customer.'
                sentNumbers = @($sentNumbers)
                failedNumbers = @($failedNumbers)
                skippedNumbers = @($skippedNumbers)
            }
        } else {
            $failedNumbers.Add($digits) | Out-Null
            Write-Status @{
                state = 'sending'
                channel = $connection.channel
                sent = $sentNumbers.Count
                failed = $failedNumbers.Count
                skipped = $skippedNumbers.Count
                total = $pending.Count
                current = $digits
                message = $_.Exception.Message
                sentNumbers = @($sentNumbers)
                failedNumbers = @($failedNumbers)
                skippedNumbers = @($skippedNumbers)
            }
        }
    }
    if ($i -lt $pending.Count - 1) {
        Start-Sleep -Seconds 5
    }
}

$doneParts = @("Sent $($sentNumbers.Count) message(s), one by one.")
if ($skippedNumbers.Count) {
    $doneParts += "$($skippedNumbers.Count) skipped because the number is not on WhatsApp."
}
if ($failedNumbers.Count) {
    $doneParts += "$($failedNumbers.Count) could not be sent."
}
$doneMessage = $doneParts -join ' '
if (-not $sentNumbers.Count -and -not $skippedNumbers.Count) {
    $doneMessage = 'No messages were sent. Keep WhatsApp Web or the WhatsApp app connected, then send again.'
}

Write-Status @{
    state = if (-not $sentNumbers.Count -and -not $skippedNumbers.Count -and $failedNumbers.Count) { 'failed' } else { 'done' }
    channel = $connection.channel
    sent = $sentNumbers.Count
    failed = $failedNumbers.Count
    skipped = $skippedNumbers.Count
    total = $pending.Count
    sentNumbers = @($sentNumbers)
    failedNumbers = @($failedNumbers)
    skippedNumbers = @($skippedNumbers)
    message = $doneMessage
}

if (-not $sentNumbers.Count -and -not $skippedNumbers.Count -and $failedNumbers.Count) { exit 1 }
exit 0
