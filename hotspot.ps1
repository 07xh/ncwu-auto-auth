# Requires Windows PowerShell 5.1 (WinRT).
[CmdletBinding()]
param(
    [ValidateSet('status','on')][string]$Action='status',
    [ValidateRange(1,2147483647)][int]$InterfaceIndex
)
$ErrorActionPreference='Stop'
function Output-State([string]$state,[string]$result){ Write-Output "STATE=$state RESULT=$result" }
$stageTag = 'INTERFACE'
try {
    if($InterfaceIndex -le 0){ throw 'Missing uplink' }
    Add-Type -AssemblyName System.Runtime.WindowsRuntime
    $null=[Windows.Networking.Connectivity.NetworkInformation,Windows.Networking.Connectivity,ContentType=WindowsRuntime]
    $null=[Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager,Windows.Networking.NetworkOperators,ContentType=WindowsRuntime]
    $adapter=@([System.Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces() | Where-Object {
        if($_.OperationalStatus -ne 'Up' -or $_.NetworkInterfaceType -notin @('Ethernet','GigabitEthernet','Wireless80211','FastEthernetT','FastEthernetFx')){return $false}
        if(($_.Name + ' ' + $_.Description) -match 'FlClash|Mihomo|Tunnel|TAP|Tailscale|vEthernet|Hyper-V|Wi-Fi Direct|Virtual|Bluetooth'){return $false}
        try{return $_.GetIPProperties().GetIPv4Properties().Index -eq $InterfaceIndex}catch{return $false}
    })
    if($adapter.Count -ne 1){ throw 'Uplink is not an active physical adapter' }
    $guid=[guid]$adapter[0].Id
    $stageTag = 'PROFILE'
    $profiles=@([Windows.Networking.Connectivity.NetworkInformation]::GetConnectionProfiles() | Where-Object {$_.NetworkAdapter -and $_.NetworkAdapter.NetworkAdapterId -eq $guid})
    if($profiles.Count -ne 1){ throw 'Cannot identify a unique uplink profile' }
    $profile=$profiles[0]
    $stageTag = 'MANAGER'
    $manager=[Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager]::CreateFromConnectionProfile($profile)
    $stageTag = 'STATE'
    $state=[string]$manager.TetheringOperationalState
    if($Action -eq 'status'){Output-State $state 'READ_ONLY';exit 0}
    if($state -eq 'On'){Output-State 'On' 'ALREADY_ON';exit 0}
    if($state -ne 'Off'){Output-State $state 'NOT_STARTED';exit 2}
    if([string]$profile.GetNetworkConnectivityLevel() -ne 'InternetAccess'){Output-State $state 'NO_INTERNET';exit 3}
    $resultType=[Windows.Networking.NetworkOperators.NetworkOperatorTetheringOperationResult,Windows.Networking.NetworkOperators,ContentType=WindowsRuntime]
    $asTask=[System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
        $_.Name -eq 'AsTask' -and $_.IsGenericMethod -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -like 'IAsyncOperation*'
    } | Select-Object -First 1
    if(!$asTask){throw 'WinRT async bridge unavailable'}
    $operation=$manager.StartTetheringAsync()
    $task=$asTask.MakeGenericMethod($resultType).Invoke($null,@($operation))
    if(!$task.Wait(12000)){Output-State 'Unknown' 'TIMEOUT';exit 4}
    for($i=0;$i -lt 12 -and [string]$manager.TetheringOperationalState -ne 'On';$i++){Start-Sleep -Milliseconds 350}
    $stageTag = 'STATE'
    $state=[string]$manager.TetheringOperationalState
    if($state -eq 'On'){Output-State 'On' 'STARTED';exit 0}
    Output-State $state ([string]$task.Result.Status)
    exit 5
} catch {Output-State 'Unknown' ($stageTag+'_UNAVAILABLE');exit 6}
