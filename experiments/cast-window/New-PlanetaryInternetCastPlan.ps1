[CmdletBinding(DefaultParameterSetName='Plan')]
param(
    [Parameter(Mandatory,ParameterSetName='Plan')][Parameter(Mandatory,ParameterSetName='Launch')][string]$GuestHost,
    [Parameter(Mandatory,ParameterSetName='Plan')][Parameter(Mandatory,ParameterSetName='Launch')][int]$GuestPort,
    [Parameter(Mandatory,ParameterSetName='Plan')][Parameter(Mandatory,ParameterSetName='Launch')][string]$GatewayExecutable,
    [Parameter(ParameterSetName='Plan')][Parameter(ParameterSetName='Launch')][string]$WindowTitle='Planetary Expeditions - Jezero, HiRISE terrain',
    [Parameter(ParameterSetName='Plan')][Parameter(ParameterSetName='Launch')][switch]$Tailnet,
    [Parameter(ParameterSetName='Plan')][Parameter(ParameterSetName='Launch')][string]$TailnetIP,
    [Parameter(ParameterSetName='Plan')][Parameter(ParameterSetName='Launch')][int]$MediaPort,
    [Parameter(Mandatory,ParameterSetName='Launch')][switch]$Launch,
    [Parameter(Mandatory,ParameterSetName='Launch')][ValidatePattern('^[0-9A-Fa-f]{64}$')][string]$GatewaySha256,
    [Parameter(Mandatory,ParameterSetName='Test')][switch]$SelfTest
)
$ErrorActionPreference='Stop'

function New-InternetPlan {
    param([string]$Title,[string]$HostName,[int]$Port,[string]$Executable,[AllowEmptyCollection()][object[]]$Windows,[bool]$TailnetOnly=$false,[string]$MediaIP='',[int]$UDPPort=0)
    if (!$Title.StartsWith('Planetary Expeditions - ',[StringComparison]::Ordinal) -or
        [string]::IsNullOrWhiteSpace($Title.Substring('Planetary Expeditions - '.Length)) -or $Title.Length -gt 240 -or $Title -match '[\x00\r\n]') {
        throw 'An exact Planetary window title is required.'
    }
    $label='[a-zA-Z0-9]([a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?'
    $ip=$null
    if($TailnetOnly){
        if(!($HostName -match "^(?<name>$label(\.$label)+):(?<port>[0-9]{1,5})$")){throw 'An explicit .ts.net HTTPS hostname and port is required.'}
        $httpsPort=[int]$matches.port; $dnsName=$matches.name
        if(!$dnsName.EndsWith('.ts.net',[StringComparison]::OrdinalIgnoreCase) -or $httpsPort -lt 1024 -or $httpsPort -gt 65535 -or $httpsPort -eq 8443){throw 'A new explicit .ts.net HTTPS port outside existing 443/8443 is required.'}
        if(![Net.IPAddress]::TryParse($MediaIP,[ref]$ip)){throw 'An explicit Tailscale IP is required for media.'}
        $bytes=$ip.GetAddressBytes(); $v4=$bytes.Count -eq 4 -and $bytes[0] -eq 100 -and $bytes[1] -ge 64 -and $bytes[1] -le 127
        $v6=$bytes.Count -eq 16 -and ($bytes[0..5] -join ',') -eq '253,122,17,92,161,224'
        if(!$v4 -and !$v6){throw 'Media IP must be in an explicit Tailscale address range.'}
        if($UDPPort -lt 1024 -or $UDPPort -gt 65535 -or ($UDPPort -ge 8810 -and $UDPPort -le 8815)){throw 'A dedicated media UDP port outside Delta is required.'}
    }else{
        if($MediaIP -or $UDPPort){throw 'MediaIP/UDPPort require Tailnet mode.'}
        if ($HostName.Length -gt 253 -or $HostName -notmatch "^$label(\.$label)+$" -or [Net.IPAddress]::TryParse($HostName,[ref]$ip)) {
            throw 'An explicit authorized HTTPS guest hostname is required, not a URL or IP.'
        }
    }
    if ($Port -lt 1024 -or $Port -gt 65535 -or ($Port -ge 8810 -and $Port -le 8815)) {
        throw 'A dedicated guest port outside Delta 8810-8815 is required.'
    }
    if (![IO.Path]::IsPathFullyQualified($Executable) -or [IO.Path]::GetFileName($Executable) -ine 'planetary-remote.exe') {
        throw 'Give the full path to the separately built planetary-remote.exe.'
    }
    $found=@($Windows | Where-Object {$_.Title -ceq $Title -and $_.Exe -ieq 'PlanetaryExpeditions.exe' -and $_.Handle -ne 0 -and $_.Pid -gt 0})
    if($found.Count -ne 1){throw "Expected one exact visible Planetary window; found $($found.Count). No gateway started."}
    $arguments=@('-planetary-private','-title',$Title,'-guest-host',$HostName,'-guest-port',[string]$Port)
    $requirements=@('Separately built Brickyard Planetary private profile','Dedicated Planetary TURN credential; no Delta fallback','Owner-authorized HTTPS tunnel to this loopback origin only')
    if($TailnetOnly){
        $arguments+=@('-tailnet','-ip',$MediaIP,'-udp',[string]$UDPPort)
        $requirements=@('Separately built Brickyard Planetary private profile','Viewer already authorized on same Tailnet; no TURN credential','Owner-authorized separate HTTPS Serve port to this loopback origin; no Funnel')
    }
    [ordered]@{
        schema=1; status='PRIVATE_PLAN_ONLY'; window=[ordered]@{title=$Title;exe='PlanetaryExpeditions.exe';pid=$found[0].Pid}
        gateway=[ordered]@{executable=$Executable;arguments=$arguments;origin="http://127.0.0.1:$Port"}
        viewer=[ordered]@{httpsHost=$HostName;videoOnly=$true;invite='terminal-only, single use, expiring';ownerCommands=@('invite','end','quit')}
        transport=if($TailnetOnly){'TAILNET_DIRECT'}else{'TURN_PRIVATE'}; media=if($TailnetOnly){[ordered]@{ip=$MediaIP;udpPort=$UDPPort}}else{$null}
        requirements=$requirements
        startsTunnel=$false;startsCapture=$false;sharesCredentials=$false
    }
}

if($SelfTest){
    $title='Planetary Expeditions - Jezero, HiRISE terrain';$path='C:\example\planetary-remote.exe'
    $one=[pscustomobject]@{Title=$title;Exe='PlanetaryExpeditions.exe';Pid=123;Handle=456}
    $other=[pscustomobject]@{Title=$title;Exe='explorer.exe';Pid=124;Handle=457}
    $hidden=[pscustomobject]@{Title=$title;Exe='PlanetaryExpeditions.exe';Pid=125;Handle=0}
    $two=[pscustomobject]@{Title=$title;Exe='PlanetaryExpeditions.exe';Pid=126;Handle=789}
    $p=New-InternetPlan $title 'planetary.example.test' 18812 $path @($one,$other,$hidden)
    if($p.status -cne 'PRIVATE_PLAN_ONLY' -or $p.gateway.arguments[0] -cne '-planetary-private' -or $p.gateway.origin -cne 'http://127.0.0.1:18812' -or !$p.viewer.videoOnly -or $p.startsTunnel -or $p.startsCapture -or $p.sharesCredentials){throw 'Plan contract failed.'}
    function Refuse([scriptblock]$action,[string]$reason){try{& $action|Out-Null}catch{if($_.Exception.Message -notmatch $reason){throw};return};throw "Expected refusal: $reason"}
    Refuse {New-InternetPlan $title 'planetary.example.test' 18812 $path @()} 'found 0'
    Refuse {New-InternetPlan $title 'planetary.example.test' 18812 $path @($one,$two)} 'found 2'
    Refuse {New-InternetPlan $title 'planetary.example.test' 18812 $path @($other,$hidden)} 'found 0'
    Refuse {New-InternetPlan 'Desktop' 'planetary.example.test' 18812 $path @($one)} 'exact Planetary'
    Refuse {New-InternetPlan $title 'https://planetary.example.test/path' 18812 $path @($one)} 'hostname'
    Refuse {New-InternetPlan $title '8.8.8.8' 18812 $path @($one)} 'hostname'
    Refuse {New-InternetPlan $title 'planetary.example.test' 8812 $path @($one)} 'dedicated guest port'
    Refuse {New-InternetPlan $title 'planetary.example.test' 18812 'C:\example\delta-remote.exe' @($one)} 'planetary-remote.exe'
    $tail=New-InternetPlan $title 'viewer.example.ts.net:9443' 18812 $path @($one) $true '100.64.0.10' 18811
    if($tail.transport -cne 'TAILNET_DIRECT' -or '-tailnet' -notin $tail.gateway.arguments -or $tail.media.ip -cne '100.64.0.10' -or $tail.media.udpPort -ne 18811 -or $tail.requirements[1] -notmatch 'no TURN'){throw 'Tailnet contract failed.'}
    $tail6=New-InternetPlan $title 'viewer.example.ts.net:9443' 18812 $path @($one) $true 'fd7a:115c:a1e0::1' 18811
    if($tail6.media.ip -cne 'fd7a:115c:a1e0::1'){throw 'IPv6 Tailnet failed.'}
    Refuse {New-InternetPlan $title 'viewer.example.ts.net:9443' 18812 $path @($one) $true '192.168.1.1' 18811} 'Tailscale address'
    Refuse {New-InternetPlan $title 'viewer.example.ts.net:9443' 18812 $path @($one) $true '8.8.8.8' 18811} 'Tailscale address'
    Refuse {New-InternetPlan $title 'viewer.example.ts.net:8443' 18812 $path @($one) $true '100.64.0.10' 18811} 'new explicit'
    Refuse {New-InternetPlan $title 'not-tail.example.net:9443' 18812 $path @($one) $true '100.64.0.10' 18811} 'new explicit'
    Refuse {New-InternetPlan $title 'viewer.example.ts.net:9443' 18812 $path @($one) $true '100.64.0.10' 8811} 'dedicated media'
    'PASS 16/16 - private plan and Tailnet direct mode, explicit ranges, ports, separate gateway.'
    return
}

$windows=@(Get-Process -Name PlanetaryExpeditions -ErrorAction SilentlyContinue | ForEach-Object{
    try{[pscustomobject]@{Title=$_.MainWindowTitle;Exe=[IO.Path]::GetFileName($_.Path);Pid=$_.Id;Handle=$_.MainWindowHandle.ToInt64()}}catch{}
})
$plan=New-InternetPlan $WindowTitle $GuestHost $GuestPort $GatewayExecutable $windows ([bool]$Tailnet) $TailnetIP $MediaPort
if(!$Launch){$plan|ConvertTo-Json -Depth 7;return}
if(!(Test-Path -LiteralPath $plan.gateway.executable -PathType Leaf)){throw 'Build the private gateway first.'}
$hash=(Get-FileHash -LiteralPath $plan.gateway.executable -Algorithm SHA256).Hash
if($hash -ine $GatewaySha256){throw 'Gateway hash is not the explicitly verified build.'}
# No process is launched by default; -Launch is explicit and foreground.
# The gateway re-resolves the window, validates the selected transport profile,
# starts only its loopback guest listener and waits for owner terminal commands.
$argv=$plan.gateway.arguments
& $plan.gateway.executable @argv
exit $LASTEXITCODE
