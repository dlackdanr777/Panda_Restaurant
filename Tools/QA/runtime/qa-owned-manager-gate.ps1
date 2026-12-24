# Selection boundary only. This module does not launch or stop any process.
# The default legacy runner remains subject to its existing reservation and UI gates.
# The scoped observe mode and the explicitly supervised chaos mode are not
# general release approval; each additionally requires the plan and arm gate.
function Assert-QaExecutionManagerSelection([string]$mode) {
    if ($mode -ceq 'legacy') { return }
    if ($mode -ceq 'joblist-v3') {
        # A supervised chaos fixture uses the entry point's additional
        # exact-build and 30-second limits. This flag is not ownership proof.
        if ([Environment]::GetEnvironmentVariable('PANDA_QA_CHAOS_SUPERVISED') -ceq '1') { return }
        throw 'BLOCKED: joblist-v3 ownership manager and QA execution boundary are not yet independently verified; no Player will be started.'
    }
    if ($mode -ceq 'observe-job-v3') { return }
    if ($mode -ceq 'development-v4') {
        # A first bounded development observation is permitted only after the
        # entry's full payload/service preflight. This is not user release.
        if([Environment]::GetEnvironmentVariable('PANDA_QA_DEVELOPMENT_VALIDATION') -ceq '1'){return}
        throw 'BLOCKED: bounded development validation was not explicitly selected.'
    }
    throw 'BLOCKED: unknown or noncanonical execution manager selection.'
}
function Assert-QaObserveDiagnosticPlan([string]$buildId,[int]$count,[int]$seconds,[string]$seedMode,[string]$goal,[string]$policy,[string]$tutorial,[int]$stopAfter,[int]$watchdogDelay) {
    $prior = $buildId -ceq '9d102cd2f4ff4125b554216d3ae2713a' -and $policy -ceq 'goal' -and $tutorial -ceq 'skip' -and
        (($count -eq 1 -and (($seconds -ge 30 -and $seconds -le 60) -or $seconds -eq 120)) -or ($count -in @(3,10) -and $seconds -eq 30))
    # A separate, narrowly scoped real observation; the entry point still
    # independently checks the selected build and manifest hashes before launch.
    $tutorialGrowth = $buildId -ceq '27ee0fcbe64342fdbc99e14624310817' -and $count -eq 1 -and $seconds -eq 600 -and $tutorial -ceq 'observe-complete' -and $policy -cin @('goal','operations')
    if((!$prior -and !$tutorialGrowth) -or $seedMode -cne 'fixed' -or $goal -cne 'TABLE01_02' -or
       $stopAfter -ne 0 -or $watchdogDelay -ne 0){throw 'BLOCKED: only the specifically reviewed single-run QA observations are allowed.'}
    # Operational arm only; does not replace build, identity, or data guards.
    if([Environment]::GetEnvironmentVariable('PANDA_QA_OBSERVE_ARMED') -cne '1'){throw 'BLOCKED: diagnostic observation is not armed in this process.'}
}

# Job Object is not a release requirement. The direct-handle alternative has
# synthetic evidence only; prior-run interference and actual Player behavior
# are still unverified. Keep real launches blocked until those independent
# conditions have been resolved and the reviewed execution path is enabled.
function Assert-QaLegacyPlayerLaunchAllowed {
    throw 'BLOCKED: actual Player ownership lifecycle or previous-run isolation not yet verified.'
}
