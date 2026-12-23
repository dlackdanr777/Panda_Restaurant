# Directly owned, audited no-child collector only. This is not a process-tree
# supervisor and must not be used for an unreviewed script that starts children.
# No PID reopen, process enumeration, shell invocation, or redirected output pipe.
function Initialize-QaOwnedCollectorNative {
    if ('QaOwnedCollectorHandleV1' -as [type]) { return }
    Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
public static class QaOwnedCollectorHandleV1 {
 [StructLayout(LayoutKind.Sequential)] struct FT {public uint lo,hi;}
 [DllImport("kernel32.dll",SetLastError=true)] static extern uint WaitForSingleObject(IntPtr h,uint ms);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool TerminateProcess(IntPtr h,uint code);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetExitCodeProcess(IntPtr h,out uint code);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetProcessTimes(IntPtr h,out FT c,out FT e,out FT k,out FT u);
 public static bool Wait(IntPtr h,int ms){if(h==IntPtr.Zero||ms<0)throw new ArgumentException("owned collector handle/deadline");uint r=WaitForSingleObject(h,(uint)ms);if(r==0)return true;if(r==258)return false;throw new Win32Exception(Marshal.GetLastWin32Error(),"owned collector wait");}
 public static long CreationTicks(IntPtr h){FT c,e,k,u;if(!GetProcessTimes(h,out c,out e,out k,out u))throw new Win32Exception(Marshal.GetLastWin32Error(),"owned collector creation time");return DateTime.FromFileTimeUtc(((long)c.hi<<32)|c.lo).Ticks;}
 public static int ExitCode(IntPtr h){if(!Wait(h,0))throw new InvalidOperationException("owned collector exit not observed");uint c;if(!GetExitCodeProcess(h,out c))throw new Win32Exception(Marshal.GetLastWin32Error(),"owned collector exit code");return unchecked((int)c);}
 public static void RequestTermination(IntPtr h){if(Wait(h,0))return;if(!TerminateProcess(h,253)){int error=Marshal.GetLastWin32Error();if(Wait(h,0))return;throw new Win32Exception(error,"exact owned collector termination");}}
}
'@
}

function Invoke-QaOwnedCollector {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][Diagnostics.ProcessStartInfo]$StartInfo,
        [Parameter(Mandatory)][ValidateRange(1,3600000)][int]$TimeoutMs,
        [ValidateRange(0,10000)][int]$GraceMs=1000,
        [ValidateRange(1,30000)][int]$TerminationWaitMs=5000,
        [string]$EvidencePath,
        [scriptblock]$RequestStop
    )
    if ($StartInfo.UseShellExecute -or $StartInfo.RedirectStandardOutput -or
        $StartInfo.RedirectStandardError -or $StartInfo.RedirectStandardInput -or !$StartInfo.CreateNoWindow -or
        ![IO.Path]::IsPathRooted($StartInfo.FileName)) {
        throw 'Owned collector requires an absolute executable, UseShellExecute=false, CreateNoWindow=true and no redirected pipes.'
    }
    if ($EvidencePath -and (!(Test-Path -LiteralPath ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($EvidencePath))) -PathType Container) -or (Test-Path -LiteralPath $EvidencePath))) {
        throw 'Collector evidence requires an existing directory and a new file.'
    }
    Initialize-QaOwnedCollectorNative
    $process=[Diagnostics.Process]::new();$process.StartInfo=$StartInfo
    $handle=[IntPtr]::Zero;$started=$false;$exitObserved=$false;$failure=$null;$exitCode=$null;$terminationWaitPerformed=$false
    $evidence=[ordered]@{schemaVersion=1;scope='DIRECT_CREATED_NO_CHILD_COLLECTOR';ownershipId=[Guid]::NewGuid().ToString('N');executable=[IO.Path]::GetFullPath($StartInfo.FileName);creationAttempted=$false;processCreated=$false;pid=$null;startUtcTicks=$null;creationHandleValue=$null;startedUtc=[DateTime]::UtcNow.ToString('o');timeoutMs=$TimeoutMs;graceMs=$GraceMs;terminationWaitMs=$TerminationWaitMs;normalCloseRequested=$false;normalCloseSupported=$null;terminationRequested=$false;exitObserved=$false;exitCode=$null;occupancy='STARTING';finishedUtc=$null;elapsedMs=0;error=$null}
    $watch=[Diagnostics.Stopwatch]::StartNew()
    try {
        $evidence.creationAttempted=$true
        if (!$process.Start()) { throw 'Collector process creation did not return a new process resource.' }
        $started=$true;$evidence.processCreated=$true
        # Process.Start retains its own creation handle. Cache it before any wait;
        # this exact handle is the only native termination target in this helper.
        $handle=$process.Handle;$evidence.creationHandleValue=$handle.ToInt64();$evidence.pid=$process.Id
        $evidence.startUtcTicks=[QaOwnedCollectorHandleV1]::CreationTicks($handle).ToString([Globalization.CultureInfo]::InvariantCulture)
        $evidence.occupancy='RUNNING'
        $remaining=[Math]::Max(0,$TimeoutMs-[int][Math]::Min([int]::MaxValue,$watch.ElapsedMilliseconds))
        $exitObserved=[QaOwnedCollectorHandleV1]::Wait($handle,$remaining)
        if (!$exitObserved) {
            $evidence.occupancy='STOPPING';$evidence.normalCloseRequested=$true
            # Hidden command-line collectors have no safe window-close route.
            # A caller may supply an audited cooperative file/control signal;
            # never look up a window by PID after the process creation race.
            $evidence.normalCloseSupported=($null -ne $RequestStop)
            if ($RequestStop) { $null = & $RequestStop $evidence }
            $exitObserved=[QaOwnedCollectorHandleV1]::Wait($handle,$GraceMs)
            if (!$exitObserved) {
                # Requests and observations are separate. A request is never
                # treated as an exit and the original handle remains retained.
                $evidence.terminationRequested=$true
                [QaOwnedCollectorHandleV1]::RequestTermination($handle)
                $terminationWaitPerformed=$true
                $exitObserved=[QaOwnedCollectorHandleV1]::Wait($handle,$TerminationWaitMs)
            }
            $failure=[TimeoutException]::new('Owned collector exceeded its real elapsed-time limit.')
        }
        if ($exitObserved) { $exitCode=[QaOwnedCollectorHandleV1]::ExitCode($handle) }
    } catch { $failure=$_.Exception }
    finally {
        # Any identity/observation error after creation still owns a possible
        # collector. Make one bounded, exact-handle cleanup attempt, never a PID
        # lookup. This cannot prove the lifetime of unaudited descendants.
        if ($started -and !$exitObserved -and $handle -ne [IntPtr]::Zero) {
            try {
                $exitObserved=[QaOwnedCollectorHandleV1]::Wait($handle,0)
                if (!$exitObserved -and !$evidence.terminationRequested) {
                    $evidence.terminationRequested=$true
                    [QaOwnedCollectorHandleV1]::RequestTermination($handle)
                }
                if (!$exitObserved -and !$terminationWaitPerformed) {
                    $terminationWaitPerformed=$true
                    $exitObserved=[QaOwnedCollectorHandleV1]::Wait($handle,$TerminationWaitMs)
                }
                if ($exitObserved) { $exitCode=[QaOwnedCollectorHandleV1]::ExitCode($handle) }
            } catch {
                if (!$failure) { $failure=$_.Exception }
                else { $failure.Data['QaCollectorCleanupError']=$_.Exception.ToString() }
            }
        }
        $evidence.exitObserved=$exitObserved;$evidence.exitCode=$exitCode
        $unconfirmed=$evidence.creationAttempted -and !$exitObserved
        $evidence.occupancy=if($unconfirmed){'OCCUPANCY_UNCONFIRMED'}else{'RELEASE_CONFIRMED'}
        $evidence.finishedUtc=[DateTime]::UtcNow.ToString('o');$evidence.elapsedMs=$watch.ElapsedMilliseconds
        if ($unconfirmed -and !$failure) { $failure=[InvalidOperationException]::new('Owned collector occupancy could not be confirmed.') }
        if ($failure) {
            $evidence.error=$failure.Message
            $failure.Data['QaOccupancyUnconfirmed']=$unconfirmed
            $failure.Data['QaCollectorEvidence']=$evidence
            if ($unconfirmed) {
                # Caller must retain this exception/Process until direct-handle
                # exit is observed. Do not Dispose it or reopen the saved PID.
                $failure.Data['QaOwnedCollectorProcess']=$process
                $failure.Data['QaOwnedCollectorHandleValue']=$handle.ToInt64()
            }
        }
        if ($EvidencePath) {
            try {
                $bytes=[Text.UTF8Encoding]::new($false).GetBytes(($evidence|ConvertTo-Json -Depth 8))
                $stream=[IO.File]::Open($EvidencePath,'CreateNew','Write','None')
                try { $stream.Write($bytes,0,$bytes.Length);$stream.Flush($true) } finally { $stream.Dispose() }
            } catch {
                # Optional diagnostics must not erase a known exit or replace
                # the original timeout/collection failure.
                if ($failure) { $failure.Data['QaCollectorDiagnosticWriteError']=$_.Exception.ToString() }
                else { Write-Warning ('Collector diagnostic write failed: '+$_.Exception.Message) }
            }
        }
        if (!$unconfirmed) { $process.Dispose() }
    }
    if ($failure) { throw $failure }
    return [int]$exitCode
}

# The actual game collector uses a separate runspace in this manager process.
# It never creates an unobserved OS child that could outlive a dead manager.
# Only reviewed no-child scripts belong here; ScriptPath/Parameters are data,
# not interpolated shell source. The old direct-child helper remains for its
# existing limited fixtures and callers that explicitly own such a collector.
function Invoke-QaInProcessCollector {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ScriptPath,
        [Parameter(Mandatory)][hashtable]$Parameters,
        [Parameter(Mandatory)][ValidateRange(1,3600000)][int]$TimeoutMs,
        [ValidateRange(1,30000)][int]$StopWaitMs=5000,
        [string]$EvidencePath
    )
    $scriptFull=[IO.Path]::GetFullPath($ScriptPath)
    if(![IO.Path]::IsPathRooted($ScriptPath) -or !(Test-Path -LiteralPath $scriptFull -PathType Leaf) -or ((Get-Item -LiteralPath $scriptFull -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'In-process collector script missing, relative or reparse.'}
    if($EvidencePath -and (!(Test-Path -LiteralPath ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($EvidencePath))) -PathType Container) -or (Test-Path -LiteralPath $EvidencePath))){throw 'In-process collector evidence requires a new file in an existing directory.'}
    $shell=[Management.Automation.PowerShell]::Create();$async=$null;$stopAsync=$null;$terminal=$false;$failure=$null;$exitCode=$null;$stopWaitPerformed=$false
    $evidence=[ordered]@{schemaVersion=1;scope='IN_PROCESS_MANAGER_RUNSPACE_NO_OS_CHILD';ownershipId=[Guid]::NewGuid().ToString('N');scriptPath=$scriptFull;scriptSha256=(Get-FileHash -LiteralPath $scriptFull -Algorithm SHA256).Hash.ToLowerInvariant();startedUtc=[DateTime]::UtcNow.ToString('o');timeoutMs=$TimeoutMs;stopWaitMs=$StopWaitMs;invocationStarted=$false;stopRequested=$false;pipelineTerminalObserved=$false;invocationState=$null;exitCode=$null;occupancy='STARTING';finishedUtc=$null;elapsedMs=0;error=$null}
    $watch=[Diagnostics.Stopwatch]::StartNew()
    try {
        $null=$shell.AddScript(@'
param($CollectorPath,$CollectorParameters)
$ErrorActionPreference='Stop'
$global:LASTEXITCODE=0
& $CollectorPath @CollectorParameters | Out-Null
[pscustomobject]@{QaCollectorEnvelope=1;ExitCode=[int]$global:LASTEXITCODE}
'@).AddArgument($scriptFull).AddArgument($Parameters)
        $evidence.invocationStarted=$true;$evidence.occupancy='RUNNING'
        $async=$shell.BeginInvoke()
        $remaining=[Math]::Max(0,$TimeoutMs-[int][Math]::Min([int]::MaxValue,$watch.ElapsedMilliseconds))
        if(!$async.AsyncWaitHandle.WaitOne($remaining)) {
            $evidence.stopRequested=$true;$evidence.occupancy='STOPPING'
            $stopAsync=$shell.BeginStop($null,$null)
            $stopWaitPerformed=$true
            if($stopAsync.AsyncWaitHandle.WaitOne($StopWaitMs)){$shell.EndStop($stopAsync);$terminal=$async.IsCompleted}
            $failure=[TimeoutException]::new('In-process collector exceeded its real elapsed-time limit.')
        } else {
            $terminal=$true
            $output=@($shell.EndInvoke($async))
            if($shell.InvocationStateInfo.State -ne [Management.Automation.PSInvocationState]::Completed){throw 'In-process collector pipeline failed.'}
            if($output.Count -ne 1 -or $output[0].QaCollectorEnvelope -ne 1){throw 'In-process collector exit envelope missing or ambiguous.'}
            $exitCode=[int]$output[0].ExitCode
            # Embedded `exit 1` sets HadErrors even when the pipeline completed
            # and no ErrorRecord exists. Preserve that explicit nonzero result;
            # a claimed exit 0 with errors is still not successful collection.
            if($exitCode -eq 0 -and $shell.HadErrors){throw 'In-process collector claimed success with pipeline errors.'}
        }
    } catch { $failure=$_.Exception }
    finally {
        if($async -and !$terminal){
            try {
                $terminal=$async.IsCompleted
                if(!$terminal -and !$evidence.stopRequested){$evidence.stopRequested=$true;$stopAsync=$shell.BeginStop($null,$null)}
                if(!$terminal -and !$stopWaitPerformed -and $stopAsync){$stopWaitPerformed=$true;if($stopAsync.AsyncWaitHandle.WaitOne($StopWaitMs)){$shell.EndStop($stopAsync);$terminal=$async.IsCompleted}}
            } catch {if(!$failure){$failure=$_.Exception}else{$failure.Data['QaCollectorStopError']=$_.Exception.Message}}
        }
        if(!$async -and !$evidence.invocationStarted){$terminal=$true}
        $evidence.pipelineTerminalObserved=$terminal;$evidence.invocationState=$shell.InvocationStateInfo.State.ToString();$evidence.exitCode=$exitCode
        $evidence.occupancy=if($terminal){'RELEASE_CONFIRMED'}else{'OCCUPANCY_UNCONFIRMED'};$evidence.finishedUtc=[DateTime]::UtcNow.ToString('o');$evidence.elapsedMs=$watch.ElapsedMilliseconds
        if(!$terminal -and !$failure){$failure=[InvalidOperationException]::new('In-process collector terminal state remains unconfirmed.')}
        if($failure){$evidence.error=$failure.Message;$failure.Data['QaOccupancyUnconfirmed']=!$terminal;$failure.Data['QaCollectorEvidence']=$evidence
            if(!$terminal){$failure.Data['QaOwnedCollectorPowerShell']=$shell;$failure.Data['QaOwnedCollectorAsyncResult']=$async;$failure.Data['QaOwnedCollectorStopAsyncResult']=$stopAsync}}
        if($EvidencePath){try{$bytes=[Text.UTF8Encoding]::new($false).GetBytes(($evidence|ConvertTo-Json -Depth 8));$stream=[IO.File]::Open($EvidencePath,'CreateNew','Write','None');try{$stream.Write($bytes,0,$bytes.Length);$stream.Flush($true)}finally{$stream.Dispose()}}catch{if($failure){$failure.Data['QaCollectorDiagnosticWriteError']=$_.Exception.Message}else{Write-Warning ('Collector diagnostic write failed: '+$_.Exception.Message)}}}
        # Dispose can synchronously stop a running pipeline. Never call it until
        # its terminal signal has already been observed; retain the exact object
        # above if a native/blocking operation did not respond to BeginStop.
        if($terminal){$shell.Dispose()}
    }
    if($failure){throw $failure}
    return [int]$exitCode
}
