using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.IO;

// DuplicatePort preserves the existing notification-only API. Completion-port
// messages can be consumed by another reader and are not complete exit proof.
// RetainedOwnedGroup is a separately gated candidate for an exact Job observer.
public static class QaNotificationSupervisor {
 [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool DuplicateHandle(IntPtr source,IntPtr sourceHandle,IntPtr target,out IntPtr result,uint access,bool inherit,uint options);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetQueuedCompletionStatus(IntPtr port,out uint message,out UIntPtr key,out IntPtr value,uint timeout);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool CloseHandle(IntPtr handle);
 [StructLayout(LayoutKind.Sequential)] struct FT {public uint lo,hi;}
 [StructLayout(LayoutKind.Sequential)] struct Accounting {public long user,kernel,periodUser,periodKernel;public uint faults,total,active,terminated;}
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetProcessTimes(IntPtr p,out FT c,out FT e,out FT k,out FT u);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetExitCodeProcess(IntPtr p,out uint c);
 [DllImport("kernel32.dll",SetLastError=true)] static extern uint GetProcessId(IntPtr p);
 [DllImport("kernel32.dll",SetLastError=true)] static extern uint WaitForSingleObject(IntPtr p,uint ms);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool QueryFullProcessImageName(IntPtr p,uint flags,StringBuilder s,ref int n);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern uint GetFinalPathNameByHandle(IntPtr h,StringBuilder p,uint n,uint flags);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool IsProcessInJob(IntPtr p,IntPtr j,out bool member);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool QueryInformationJobObject(IntPtr j,int kind,out Accounting a,uint size,out uint used);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool TerminateJobObject(IntPtr j,uint code);
 [DllImport("kernel32.dll",SetLastError=true)] private static extern bool TerminateProcess(IntPtr process,uint code);
 public static IntPtr DuplicatePort(IntPtr directlyStartedManager,IntPtr itsPort){IntPtr result;if(directlyStartedManager==IntPtr.Zero||itsPort==IntPtr.Zero)throw new ArgumentException("missing handle");if(!DuplicateHandle(directlyStartedManager,itsPort,GetCurrentProcess(),out result,0,false,2))throw new Win32Exception(Marshal.GetLastWin32Error(),"duplicate owned notification port");return result;}
 public static string Read(IntPtr port,int ms){uint message;UIntPtr key;IntPtr value;if(!GetQueuedCompletionStatus(port,out message,out key,out value,(uint)ms)){int e=Marshal.GetLastWin32Error();if(e==258)return "TIMEOUT";throw new Win32Exception(e,"owned notification port read");}return message+":"+value.ToInt64();}
 public static void Close(IntPtr port){if(port!=IntPtr.Zero&&!CloseHandle(port))throw new Win32Exception(Marshal.GetLastWin32Error(),"notification port close");}
 static IntPtr Copy(IntPtr source,IntPtr handle){IntPtr result;if(source==IntPtr.Zero||handle==IntPtr.Zero)throw new ArgumentException("missing direct-owner handle");if(!DuplicateHandle(source,handle,GetCurrentProcess(),out result,0,false,2))throw new Win32Exception(Marshal.GetLastWin32Error(),"duplicate directly owned observation handle");return result;}
 static bool Exited(IntPtr p,int ms){uint r=WaitForSingleObject(p,(uint)ms);if(r==0)return true;if(r==258)return false;throw new Win32Exception(Marshal.GetLastWin32Error(),"retained owner wait");}
 static string Image(IntPtr p){var b=new StringBuilder(32768);int n=b.Capacity;if(!QueryFullProcessImageName(p,0,b,ref n))throw new Win32Exception(Marshal.GetLastWin32Error(),"retained owner image");return b.ToString();}
 static long CreationTicks(IntPtr p){FT c,e,k,u;if(!GetProcessTimes(p,out c,out e,out k,out u))throw new Win32Exception(Marshal.GetLastWin32Error(),"retained owner creation time");return DateTime.FromFileTimeUtc(((long)c.hi<<32)|c.lo).Ticks;}
 public static bool WaitDirectManager(IntPtr directlyStartedManager,int ms){if(directlyStartedManager==IntPtr.Zero||ms<0)throw new ArgumentException("direct manager handle/deadline");return Exited(directlyStartedManager,ms);}
 public static int DirectManagerExitCode(IntPtr directlyStartedManager){if(!WaitDirectManager(directlyStartedManager,0))throw new InvalidOperationException("direct manager exit unobserved");uint code;if(!GetExitCodeProcess(directlyStartedManager,out code))throw new Win32Exception(Marshal.GetLastWin32Error(),"direct manager exit code");return unchecked((int)code);}
 public static RetainedObservation DirectManagerIdentity(IntPtr directlyStartedManager){return new RetainedObservation{managerPid=checked((int)GetProcessId(directlyStartedManager)),managerImage=Image(directlyStartedManager),managerStartUtcTicks=CreationTicks(directlyStartedManager).ToString(System.Globalization.CultureInfo.InvariantCulture)};}
 static string NormalPath(string p){if(p.StartsWith(@"\\?\UNC\",StringComparison.OrdinalIgnoreCase))p=@"\\"+p.Substring(8);else if(p.StartsWith(@"\\?\",StringComparison.Ordinal))p=p.Substring(4);return Path.GetFullPath(p);}
 public sealed class RetainedObservation {public string ownershipId,managerImage,managerStartUtcTicks,childImage,childStartUtcTicks,childExitObservedUtc,jobTerminationRequestedUtc;public int managerPid,childPid;public long childCreationHandleValue;public bool managerExitObserved,childExitObserved,jobTerminationRequested,released;public int? managerExitCode,childExitCode;public uint active;}
 public sealed class RetainedExitEvidence {public string ownershipId,imagePath,startUtcTicks,observedUtc;public int pid;public long creationHandleValue;public bool exitObserved,processHandleReleased;public int? exitCode;}
 // Candidate API. Unlike DuplicatePort, this retains the exact original Job
 // and lease. It does not consume completion messages or write reservations.
 // Retaining a Job disables the assumption that manager death closes the last
 // Job handle: the surviving observer must explicitly drain this exact Job.
 public sealed class RetainedOwnedGroup : IDisposable {
  IntPtr manager,child,job,lease;readonly RetainedObservation record;readonly string leasePath;bool disposed;
  internal RetainedOwnedGroup(IntPtr source,IntPtr remoteJob,IntPtr remoteChild,IntPtr remoteLease,string ownershipId,int expectedChildPid,string expectedImage,long expectedCreationTicks,string expectedLockPath){
   if(!System.Text.RegularExpressions.Regex.IsMatch(ownershipId??"",@"^[a-f0-9]{32}$")||expectedChildPid<=0||!Path.IsPathRooted(expectedImage)||!Path.IsPathRooted(expectedLockPath))throw new ArgumentException("invalid exact-owner observation identity");
   leasePath=NormalPath(expectedLockPath);record=new RetainedObservation{ownershipId=ownershipId,childCreationHandleValue=remoteChild.ToInt64()};
   try{
    manager=Copy(GetCurrentProcess(),source);record.managerPid=checked((int)GetProcessId(manager));record.managerImage=Image(manager);record.managerStartUtcTicks=CreationTicks(manager).ToString(System.Globalization.CultureInfo.InvariantCulture);
    job=Copy(source,remoteJob);child=Copy(source,remoteChild);lease=Copy(source,remoteLease);
    bool member;if(!IsProcessInJob(child,job,out member)||!member)throw new InvalidOperationException("retained child not in exact duplicated Job");
    record.childPid=checked((int)GetProcessId(child));record.childStartUtcTicks=CreationTicks(child).ToString(System.Globalization.CultureInfo.InvariantCulture);record.childImage=Image(child);
    if(record.childPid!=expectedChildPid||record.childStartUtcTicks!=expectedCreationTicks.ToString(System.Globalization.CultureInfo.InvariantCulture)||!String.Equals(NormalPath(record.childImage),NormalPath(expectedImage),StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("retained child creation identity mismatch");
    var path=new StringBuilder(32768);uint used=GetFinalPathNameByHandle(lease,path,(uint)path.Capacity,0);if(used==0||used>=path.Capacity||!String.Equals(NormalPath(path.ToString()),NormalPath(expectedLockPath),StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("retained lease path mismatch");
    Active();
   }catch{CloseRaw(ref lease);CloseRaw(ref child);CloseRaw(ref job);CloseRaw(ref manager);throw;}
  }
  static void CloseRaw(ref IntPtr h){if(h!=IntPtr.Zero){CloseHandle(h);h=IntPtr.Zero;}}
  uint Active(){Accounting a;uint used;if(!QueryInformationJobObject(job,1,out a,(uint)Marshal.SizeOf(typeof(Accounting)),out used))throw new Win32Exception(Marshal.GetLastWin32Error(),"retained exact Job accounting");return a.active;}
  void CaptureExits(){if(!record.managerExitObserved&&Exited(manager,0)){uint c;if(!GetExitCodeProcess(manager,out c))throw new Win32Exception(Marshal.GetLastWin32Error(),"retained manager exit code");record.managerExitObserved=true;record.managerExitCode=unchecked((int)c);}if(!record.childExitObserved&&Exited(child,0)){uint c;if(!GetExitCodeProcess(child,out c))throw new Win32Exception(Marshal.GetLastWin32Error(),"retained child exit code");record.childExitObserved=true;record.childExitCode=unchecked((int)c);record.childExitObservedUtc=DateTime.UtcNow.ToString("o");CloseRaw(ref child);}}
  public RetainedObservation Observe(){if(disposed)return Snapshot();CaptureExits();record.active=Active();return Snapshot();}
  public RetainedObservation Snapshot(){return new RetainedObservation{ownershipId=record.ownershipId,managerPid=record.managerPid,managerImage=record.managerImage,managerStartUtcTicks=record.managerStartUtcTicks,childPid=record.childPid,childImage=record.childImage,childStartUtcTicks=record.childStartUtcTicks,childCreationHandleValue=record.childCreationHandleValue,managerExitObserved=record.managerExitObserved,managerExitCode=record.managerExitCode,childExitObserved=record.childExitObserved,childExitCode=record.childExitCode,childExitObservedUtc=record.childExitObservedUtc,jobTerminationRequested=record.jobTerminationRequested,jobTerminationRequestedUtc=record.jobTerminationRequestedUtc,active=record.active,released=record.released};}
  public string OwnershipId{get{return record.ownershipId;}} public int Id{get{return record.childPid;}} public string ImagePath{get{return record.childImage;}} public DateTime StartTime{get{return new DateTime(Int64.Parse(record.childStartUtcTicks,System.Globalization.CultureInfo.InvariantCulture),DateTimeKind.Utc);}}
  public bool HasExited{get{if(!disposed)CaptureExits();return record.childExitObserved;}} public int ExitCode{get{if(!HasExited)throw new InvalidOperationException("retained child exit unobserved");return record.childExitCode.Value;}}
  public uint ActiveJobMembers{get{if(!disposed)record.active=Active();return record.active;}}
  public bool IsLeaseFor(string path){return !disposed&&lease!=IntPtr.Zero&&String.Equals(leasePath,NormalPath(path),StringComparison.OrdinalIgnoreCase);}
  public RetainedExitEvidence GetDirectExitEvidence(){if(!disposed)CaptureExits();return new RetainedExitEvidence{ownershipId=record.ownershipId,pid=record.childPid,imagePath=record.childImage,startUtcTicks=record.childStartUtcTicks,creationHandleValue=record.childCreationHandleValue,exitObserved=record.childExitObserved,exitCode=record.childExitCode,observedUtc=record.childExitObservedUtc,processHandleReleased=child==IntPtr.Zero};}
  public bool WaitForJobEmpty(int ms){return WaitForRunEmpty(ms);}
  // Explicit test-only entry on an already retained exact group. The caller
  // must first authenticate its current single-run plan and ACK; this method
  // accepts no PID or arbitrary handle and is never used by normal cleanup.
  bool testManagerTerminationAttempted;
  public void RequestRetainedManagerTerminationForTest(){
   if(disposed||manager==IntPtr.Zero||child==IntPtr.Zero||job==IntPtr.Zero||lease==IntPtr.Zero)
    throw new InvalidOperationException("retained test owner unavailable");
   if(testManagerTerminationAttempted)throw new InvalidOperationException("one test request only");
   CaptureExits();record.active=Active();
   if(record.managerExitObserved||record.childExitObserved||record.active==0)
    throw new InvalidOperationException("retained manager or player already exited");
   testManagerTerminationAttempted=true;
   if(!TerminateProcess(manager,252))throw new Win32Exception(Marshal.GetLastWin32Error(),"direct retained manager termination request");
  }
  public void RequestOwnedTerminationAfterManagerExit(){if(disposed)throw new ObjectDisposedException("RetainedOwnedGroup");CaptureExits();if(!record.managerExitObserved)throw new InvalidOperationException("direct manager still alive; observer must not terminate its Job");record.active=Active();if(record.active==0||record.jobTerminationRequested)return;if(!TerminateJobObject(job,253))throw new Win32Exception(Marshal.GetLastWin32Error(),"retained exact Job termination");record.jobTerminationRequested=true;record.jobTerminationRequestedUtc=DateTime.UtcNow.ToString("o");}
  public bool WaitForEmpty(int ms){if(ms<0)throw new ArgumentOutOfRangeException("ms");if(disposed)return record.released;var clock=System.Diagnostics.Stopwatch.StartNew();while(true){CaptureExits();record.active=Active();if(record.managerExitObserved&&record.childExitObserved&&record.active==0)return true;if(clock.ElapsedMilliseconds>=ms)return false;System.Threading.Thread.Sleep(10);}}
  // NativeBatchOwner creates one new Job per run, never reuses this empty Job.
  // Release a completed run's duplicates while the manager continues its next
  // independent run. The top-level caller still owns the direct manager handle.
  public bool WaitForRunEmpty(int ms){if(ms<0)throw new ArgumentOutOfRangeException("ms");if(disposed)return record.released;var clock=System.Diagnostics.Stopwatch.StartNew();while(true){CaptureExits();record.active=Active();if(record.childExitObserved&&record.active==0)return true;if(clock.ElapsedMilliseconds>=ms)return false;System.Threading.Thread.Sleep(10);}}
  public void ReleaseCompletedRun(){if(disposed)return;if(!WaitForRunEmpty(0))throw new InvalidOperationException("retained run is not empty; keep original observer handles");record.released=true;disposed=true;CloseRaw(ref lease);CloseRaw(ref child);CloseRaw(ref job);CloseRaw(ref manager);}
  public void Dispose(){if(disposed)return;if(!WaitForEmpty(0))throw new InvalidOperationException("retained group not empty; retain exact observer and lease");record.released=true;disposed=true;CloseRaw(ref lease);CloseRaw(ref child);CloseRaw(ref job);CloseRaw(ref manager);}
 }
 public static RetainedOwnedGroup RetainOwnedGroup(IntPtr directlyStartedManager,IntPtr itsJob,IntPtr itsChild,IntPtr itsLease,string ownershipId,int childPid,string childImage,long childCreationTicks,string lockPath){return new RetainedOwnedGroup(directlyStartedManager,itsJob,itsChild,itsLease,ownershipId,childPid,childImage,childCreationTicks,lockPath);}
}
