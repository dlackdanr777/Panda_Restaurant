if(-not ('QaDirectMemoryV1' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class QaDirectMemoryV1 {
 [StructLayout(LayoutKind.Sequential)] public struct Counters {
  public uint cb, PageFaultCount; public UIntPtr PeakWorkingSetSize, WorkingSetSize,
   QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage, QuotaPeakNonPagedPoolUsage,
   QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage, PrivateUsage;
 }
 [DllImport("psapi.dll", SetLastError=true)] static extern bool GetProcessMemoryInfo(IntPtr process, out Counters counters, uint size);
 public static ulong[] Sample(IntPtr process) {
  if(process == IntPtr.Zero) throw new ArgumentException("No owned handle.");
  Counters c; uint size=(uint)Marshal.SizeOf(typeof(Counters));
  if(!GetProcessMemoryInfo(process,out c,size)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
  if(c.cb != size) throw new InvalidOperationException("Memory counter size mismatch.");
  return new ulong[]{c.WorkingSetSize.ToUInt64(),c.PrivateUsage.ToUInt64()};
 }
}
'@
}
function Get-QaDirectMemoryObservation([IntPtr]$handle,[string]$batchId,[string]$runId,$identity) {
 $v=[ordered]@{schemaVersion=1;type='SAMPLE';batchId=$batchId;runId=$runId;pid=[int]$identity.pid;
  startUtcTicks=([string]$identity.startUtcTicks);exeSha256=[string]$identity.exeHash;
  observedUtc=[DateTime]::UtcNow.ToString('o');identitySource='LIVE_DIRECT_PROCESS_HANDLE';
  scope='Direct QA Player only; sampled values, not host or Job total.';workingSetBytes=$null;privateBytes=$null;error=$null}
 try {
  if($identity.identitySource -cne 'LIVE_DIRECT_PROCESS_HANDLE' -or [IntPtr]$identity.handle -ne $handle){throw 'Direct owned handle identity mismatch.'}
  $n=[QaDirectMemoryV1]::Sample($handle);$v.workingSetBytes=$n[0];$v.privateBytes=$n[1]
 }
 catch {$v.type='SAMPLE_UNAVAILABLE';$v.error=$_.Exception.Message}
 return $v
}
function Write-QaDirectMemoryObservation([string]$runDirectory,[IntPtr]$handle,[string]$batchId,[string]$runId,$identity) {
 $v=Get-QaDirectMemoryObservation $handle $batchId $runId $identity
 $bytes=[Text.UTF8Encoding]::new($false).GetBytes(($v|ConvertTo-Json -Compress)+"`n")
 $path=Join-Path $runDirectory 'owned-process-memory-v1.jsonl'
 $stream=[IO.File]::Open($path,[IO.FileMode]::Append,[IO.FileAccess]::Write,[IO.FileShare]::Read)
 try{$stream.Write($bytes,0,$bytes.Length);$stream.Flush($true)}finally{$stream.Dispose()}
}
