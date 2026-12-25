# A read-only adapter for the existing Delta LAN Cast path. It cannot start a server or cast.
[CmdletBinding(DefaultParameterSetName = 'Plan')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Plan')]
    [ValidateNotNullOrEmpty()]
    [string] $Receiver,
    [Parameter(ParameterSetName = 'Plan')]
    [string] $WindowTitle = 'Planetary Expeditions - Jezero, HiRISE terrain',
    [Parameter(Mandatory, ParameterSetName = 'Test')]
    [switch] $SelfTest
)

$ErrorActionPreference = 'Stop'
$expectedExe = 'PlanetaryExpeditions.exe'

function New-PlanetaryCastPlan {
    param(
        [Parameter(Mandatory)][string] $Title,
        [Parameter(Mandatory)][string] $ReceiverName,
        [Parameter(Mandatory)][AllowEmptyCollection()][object[]] $Windows
    )

    if (!$Title.StartsWith('Planetary Expeditions - ', [StringComparison]::Ordinal)) {
        throw 'The selected title must be a Planetary Expeditions title.'
    }
    if ([string]::IsNullOrWhiteSpace($ReceiverName) -or $ReceiverName.Length -gt 128 -or
        $ReceiverName -match '[\x00-\x1f\x7f]') {
        throw 'Give one explicit Chromecast name, as shown by Delta or Chrome.'
    }
    $matches = @($Windows | Where-Object {
        $_.Title -ceq $Title -and $_.Exe -ieq $expectedExe -and $_.Handle -ne 0 -and $_.Pid -gt 0
    })
    if ($matches.Count -ne 1) {
        throw "Expected one visible Planetary window with the exact title; found $($matches.Count). No capture started."
    }

    # The Delta process re-resolves its own window immediately before starting capture.
    # HWND/PID are diagnostics; never use them as cached authority.
    [ordered]@{
        schema = 1
        status = 'PLAN_ONLY'
        window = [ordered]@{ title = $Title; exe = $expectedExe; pid = $matches[0].Pid; hwnd = "$($matches[0].Handle)" }
        delta = [ordered]@{
            windowArgs = @('-title', $Title, '-exe', $expectedExe)
            requiresIsolatedState = $true
            control = [ordered]@{
                find = 'POST /tv/find'
                start = 'POST /tv/start'
                startBody = [ordered]@{ name = $ReceiverName }
                state = 'POST /tv/state'
                stop = 'POST /tv/stop'
                requiresUniqueDiscoveredName = $true
                ownerLoopbackOnly = $true
            }
        }
        publicExposure = $false
    }
}

if ($SelfTest) {
    $title = 'Planetary Expeditions - Jezero, HiRISE terrain'
    $one = [pscustomobject]@{ Title = $title; Exe = $expectedExe; Pid = 123; Handle = 456 }
    $other = [pscustomobject]@{ Title = $title; Exe = 'not-planetary.exe'; Pid = 124; Handle = 457 }
    $hidden = [pscustomobject]@{ Title = $title; Exe = $expectedExe; Pid = 125; Handle = 0 }
    $two = [pscustomobject]@{ Title = $title; Exe = $expectedExe; Pid = 126; Handle = 458 }
    $plan = New-PlanetaryCastPlan $title 'Salon' @($one, $other, $hidden)
    if ($plan.status -ne 'PLAN_ONLY' -or $plan.window.hwnd -cne '456' -or
        !$plan.delta.requiresIsolatedState -or !$plan.delta.control.requiresUniqueDiscoveredName -or
        $plan.delta.control.startBody.name -cne 'Salon' -or $plan.publicExposure) {
        throw 'Expected the exact single window and explicit receiver, plan only.'
    }
    function Assert-Rejected([scriptblock] $Action, [string] $Reason) {
        try { & $Action | Out-Null } catch {
            if ($_.Exception.Message -notmatch $Reason) { throw }
            return
        }
        throw "Expected refusal: $Reason"
    }
    Assert-Rejected { New-PlanetaryCastPlan $title 'Salon' @() } 'found 0'
    Assert-Rejected { New-PlanetaryCastPlan $title 'Salon' @($other, $hidden) } 'found 0'
    Assert-Rejected { New-PlanetaryCastPlan $title 'Salon' @($one, $two) } 'found 2'
    Assert-Rejected { New-PlanetaryCastPlan $title '   ' @($one) } 'explicit Chromecast'
    Assert-Rejected { New-PlanetaryCastPlan $title "Salon`nAutre" @($one) } 'explicit Chromecast'
    Assert-Rejected { New-PlanetaryCastPlan 'Other application' 'Salon' @($one) } 'Planetary Expeditions title'
    'PASS 7/7: exact match, no window, wrong process/hidden, ambiguous window, blank receiver, control characters, other app'
    return
}

$windows = @(Get-Process -Name PlanetaryExpeditions -ErrorAction SilentlyContinue | ForEach-Object {
    # The owning image name must be available; an inaccessible window is not a match.
    try {
        [pscustomobject]@{
            Title = $_.MainWindowTitle
            Exe = [IO.Path]::GetFileName($_.Path)
            Pid = $_.Id
            Handle = $_.MainWindowHandle.ToInt64()
        }
    } catch { }
})
New-PlanetaryCastPlan $WindowTitle $Receiver $windows | ConvertTo-Json -Depth 7
