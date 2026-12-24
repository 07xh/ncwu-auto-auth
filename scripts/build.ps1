param([switch]$Test)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $fw)) { $fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (!(Test-Path -LiteralPath $fw)) { throw '.NET Framework C# compiler not found.' }
$ref = @('/r:System.dll','/r:System.Core.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Web.Extensions.dll','/r:System.Security.dll')
$src = @('Config','PortalClient','UiTheme','UiControls','MainForm','Recovery','Services','Connection','WindowsIntegration','Program' | ForEach-Object { Join-Path $root "src\$_.cs" })
& $fw /nologo /codepage:65001 /target:winexe "/out:$root\CampusAuth.exe" @ref $src
if($LASTEXITCODE){throw 'Application build failed'}
if($Test) {
  $out = Join-Path $root '.build'
  $null = New-Item -ItemType Directory -Force -Path $out
  foreach($file in 'AdapterRegression','PortalRegression','AutoRegression','TimerRegression','WirelessRegression','StabilityRegression','EdgeRegression','PipeRegression','NetworkStateRegression','FollowupRegression','RecoveryRegression','IdleRegression','AdapterHttpRegression') {
    $main = if($file -eq 'AdapterRegression') {'ProbeRegression'} else {$file}
    & $fw /nologo /codepage:65001 /target:exe "/main:CampusAuth.$main" "/out:$out\$file.exe" @ref $src "$root\tests\$file.cs"
    if($LASTEXITCODE){throw "$file did not compile"}
    & "$out\$file.exe"
    if($LASTEXITCODE){throw "$file failed"}
  }
}
