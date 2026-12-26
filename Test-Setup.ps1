# Smoke-test setup on the disposable Windows CI runner. No app, driver or
# thermal-mode operation is started; task fixtures are disabled.
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:ProgramFiles 'Legion Go Control Center'
$app = Join-Path $root 'LegionGo2-Installer.exe'
$startLink = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'Legion Go Control Center.lnk'
$desktopLink = Join-Path ([Environment]::GetFolderPath('CommonDesktopDirectory')) 'Legion Go Control Center.lnk'
$key = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{01E8D2CD-84F0-4861-BA08-BE9C45CC81C9}_is1'
$sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$task = "LegionGoControlCenter-PowerMode-$sid"
$otherTask = "$task-ci-portable"
$log = Join-Path $env:RUNNER_TEMP 'LegionGoSetup-test.log'
$uninstallLog = Join-Path $env:RUNNER_TEMP 'LegionGoUninstall-test.log'

function Require([bool]$condition, [string]$message) {
    if (!$condition) { throw $message }
}
function Exists-Task([string]$name) {
    return $null -ne (Get-ScheduledTask -TaskPath '\' -TaskName $name -ErrorAction SilentlyContinue)
}
function Register-DisabledFixture([string]$name, [string]$exe) {
    $escapedExe = [Security.SecurityElement]::Escape($exe)
    $escapedDir = [Security.SecurityElement]::Escape((Split-Path -Parent $exe))
    $xml = @"
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo><Description>Legion Go Control Center: user-enabled Automatic Power Mode at sign-in</Description></RegistrationInfo>
  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>$sid</UserId></LogonTrigger></Triggers>
  <Principals><Principal id="InteractiveUser"><UserId>$sid</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
  <Settings><Enabled>false</Enabled><Hidden>false</Hidden><ExecutionTimeLimit>PT0S</ExecutionTimeLimit></Settings>
  <Actions Context="InteractiveUser"><Exec><Command>$escapedExe</Command><Arguments>--power-monitor</Arguments><WorkingDirectory>$escapedDir</WorkingDirectory></Exec></Actions>
</Task>
"@
    Register-ScheduledTask -TaskPath '\' -TaskName $name -Xml $xml | Out-Null
}
try {
    Require (!(Test-Path $root)) 'Expected a fresh CI runner.'
    $setup = (Resolve-Path '.\dist\LegionGo-Control-Center-Setup.exe').Path
    $p = Start-Process -FilePath $setup -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/TASKS=desktopicon',"/LOG=`"$log`"") -PassThru -Wait
    Require ($p.ExitCode -eq 0) "Setup failed: $($p.ExitCode)"
    Require (Test-Path $app) 'Installed executable missing.'
    Require ((Get-FileHash $app).Hash -eq (Get-FileHash '.\LegionGo2-Installer.exe').Hash) 'Installed binary differs from portable build.'
    Require (Test-Path $startLink) 'Start menu shortcut missing.'
    Require (Test-Path $desktopLink) 'Desktop shortcut missing.'
    Require (Test-Path $key) 'Installed Apps registration missing.'
    Require (!(Exists-Task $task)) 'Setup must not create a startup task without consent.'
    & .\UpdateTests.exe --test-installed-startup $app
    Require ($LASTEXITCODE -eq 0) 'Installed startup task registration or migration test failed.'
    Require (!(Exists-Task $task)) 'Startup integration test must remove its task.'

    Register-DisabledFixture $task $app
    Register-DisabledFixture $otherTask (Join-Path $env:RUNNER_TEMP 'portable\LegionGo2-Installer.exe')
    Require (Exists-Task $task) 'Could not create disabled startup test fixture.'
    $uninstaller = Get-ChildItem $root -Filter 'unins*.exe' | Select-Object -First 1
    Require ($null -ne $uninstaller) 'Uninstaller missing.'
    $p = Start-Process -FilePath $uninstaller.FullName -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',"/LOG=`"$uninstallLog`"") -PassThru -Wait
    Require ($p.ExitCode -eq 0) "Uninstall failed: $($p.ExitCode)"
    Require (!(Test-Path $app)) 'Application not removed.'
    Require (!(Test-Path $startLink)) 'Start menu shortcut not removed.'
    Require (!(Test-Path $desktopLink)) 'Desktop shortcut not removed.'
    Require (!(Test-Path $key)) 'Installed Apps registration not removed.'
    Require (!(Exists-Task $task)) 'Installed power startup task not removed.'
    Require (Exists-Task $otherTask) 'Unrelated portable task must be preserved.'
    Write-Host 'Setup smoke test passed: installed binary, shortcuts, registration, opt-in startup and targeted uninstall cleanup.'
} catch {
    foreach ($path in @($log,$uninstallLog)) {
        if (Test-Path $path) { Get-Content $path -Tail 80 }
    }
    throw
} finally {
    foreach ($name in @($task,$otherTask)) {
        Unregister-ScheduledTask -TaskPath '\' -TaskName $name -Confirm:$false -ErrorAction SilentlyContinue
    }
}
