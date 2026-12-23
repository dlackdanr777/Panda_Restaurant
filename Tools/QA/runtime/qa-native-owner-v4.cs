using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Collections.Generic;
using System.Threading;

// QA candidate. Job automatic termination is OFF except for a fixed synthetic
// child or an explicitly validated QA build; production launch gate stays shut.
// No process enumeration, PID reopen, or implicit access to user processes.
public sealed class QaNativeBatchOwner : IDisposable {
 [StructLayout(LayoutKind.Sequential)] struct Sec { public int size; public IntPtr descriptor; public int inherit; }
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct Startup { public int cb; public string reserved,desktop,title; public int x,y,xsize,ysize,xchars,ychars,fill,flags; public short show,reserved2; public IntPtr reservedPtr,input,output,error; }
 [StructLayout(LayoutKind.Sequential)] struct StartupEx { public Startup startup; public IntPtr attributes; }
 [StructLayout(LayoutKind.Sequential)] struct Info { public IntPtr process,thread; public uint pid,tid; }
 [StructLayout(LayoutKind.Sequential)] struct FT { public uint lo,hi; }
 [StructLayout(LayoutKind.Sequential)] struct Accounting { public long user,kernel,periodUser,periodKernel;public uint faults,total,active,terminated; }
 [StructLayout(LayoutKind.Sequential)] struct BasicLimits {public long processTime,jobTime;public uint flags;public UIntPtr min,max;public uint active;public UIntPtr affinity;public uint priority,scheduling;}
 [StructLayout(LayoutKind.Sequential)] struct IoCounters {public ulong a,b,c,d,e,f;}
 [StructLayout(LayoutKind.Sequential)] struct ExtendedLimits {public BasicLimits basic;public IoCounters io;public UIntPtr processMemory,jobMemory,peakProcessMemory,peakJobMemory;}
 [StructLayout(LayoutKind.Sequential)] struct CompletionAssociation {public IntPtr key,port;}
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr CreateFile(string path,uint access,uint share,ref Sec sec,uint creation,uint flags,IntPtr template);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr CreateJobObject(ref Sec sec,string name);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool InitializeProcThreadAttributeList(IntPtr list,int count,int flags,ref IntPtr size);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool UpdateProcThreadAttribute(IntPtr list,uint flags,IntPtr attr,IntPtr value,IntPtr size,IntPtr prev,IntPtr ret);
 [DllImport("kernel32.dll")] static extern void DeleteProcThreadAttributeList(IntPtr list);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,EntryPoint="CreateProcessW",SetLastError=true)] static extern bool CreateProcess(string app,StringBuilder command,IntPtr pa,IntPtr ta,bool inherit,uint flags,IntPtr env,string cwd,ref StartupEx startup,out Info info);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool IsProcessInJob(IntPtr p,IntPtr j,out bool member);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool QueryInformationJobObject(IntPtr j,int kind,out Accounting a,uint size,out uint used);
 [DllImport("kernel32.dll",EntryPoint="QueryInformationJobObject",SetLastError=true)] static extern bool QueryJobList(IntPtr j,int kind,IntPtr buffer,uint size,out uint used);
 [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool SetInformationJobObject(IntPtr j,int kind,ref ExtendedLimits l,uint size);
 [DllImport("kernel32.dll",EntryPoint="SetInformationJobObject",SetLastError=true)] static extern bool AssociateJobPort(IntPtr j,int kind,ref CompletionAssociation a,uint size);
 [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr CreateIoCompletionPort(IntPtr file,IntPtr existing,UIntPtr key,uint threads);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetQueuedCompletionStatus(IntPtr port,out uint message,out UIntPtr key,out IntPtr value,uint milliseconds);
 [DllImport("kernel32.dll",SetLastError=true)] static extern uint ResumeThread(IntPtr thread);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool TerminateProcess(IntPtr process,uint code);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool TerminateJobObject(IntPtr job,uint code);
 [DllImport("kernel32.dll",SetLastError=true)] static extern uint WaitForSingleObject(IntPtr h,uint ms);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetExitCodeProcess(IntPtr h,out uint code);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetProcessTimes(IntPtr h,out FT c,out FT e,out FT k,out FT u);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool QueryFullProcessImageName(IntPtr h,uint flags,StringBuilder path,ref int size);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool CloseHandle(IntPtr h);
 static Exception Err(string at){return new Win32Exception(Marshal.GetLastWin32Error(),at);}
 static string ExtendedPath(string path){string p=Path.GetFullPath(path);if(p.StartsWith(@"\\?\",StringComparison.Ordinal))return p;if(p.StartsWith(@"\\",StringComparison.Ordinal))return @"\\?\UNC\"+p.Substring(2);return @"\\?\"+p;}
 static string Quote(string s) { if(s==null) throw new ArgumentNullException("argument"); var b=new StringBuilder("\"");int slashes=0;foreach(char c in s){if(c=='\\'){slashes++;continue;}if(c=='\"'){b.Append('\\',slashes*2+1);b.Append(c);}else{b.Append('\\',slashes);b.Append(c);}slashes=0;}b.Append('\\',slashes*2);return b.Append('\"').ToString(); }
 static string ValidatedQaRoot(string lockPath){
  string root=Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(lockPath)));
  if(root==null)throw new InvalidOperationException("QA project root unavailable");
  string marker=Path.Combine(root,"Tools","QA","qa-project.json");
  foreach(string path in new[]{root,Path.Combine(root,"Assets"),Path.Combine(root,"ProjectSettings"),Path.Combine(root,"ProjectSettings","ProjectVersion.txt"),marker}){
   if(!Directory.Exists(path)&&!File.Exists(path))throw new InvalidOperationException("Integrated QA project identity missing");
   string at=path;while(!String.IsNullOrEmpty(at)){RejectReparse(at);at=Path.GetDirectoryName(at);}
  }
  if(File.ReadAllText(marker).Trim()!="{\"schemaVersion\":1,\"projectKind\":\"PANDA_RESTAURANT_QA_INTEGRATED\"}")throw new InvalidOperationException("Integrated QA project marker mismatch");
  return root;
 }
 IntPtr lease; bool disposed; OwnedChild current; readonly string lockPath; readonly bool syntheticAutoKill;
 string qaExe,qaExeHash,qaManifest,qaManifestHash; bool qaAutoKill;
 public QaNativeBatchOwner(string lockPath):this(lockPath,false){}
 public QaNativeBatchOwner(string lockPath,bool syntheticAutoKill){
  this.lockPath=Path.GetFullPath(lockPath);
  this.syntheticAutoKill=syntheticAutoKill;
  var sec=new Sec{size=Marshal.SizeOf(typeof(Sec)),inherit=1};
  lease=CreateFile(ExtendedPath(lockPath),0xc0000000,0,ref sec,4,0x00200080,IntPtr.Zero);
  if(lease==new IntPtr(-1)){lease=IntPtr.Zero;throw Err("exclusive QA launch lease");}
  try { if((File.GetAttributes(lockPath)&FileAttributes.ReparsePoint)!=0)throw new IOException("QA launch lease reparse rejected"); }
  catch {CloseHandle(lease);lease=IntPtr.Zero;throw;}
 }
 public bool IsLeaseFor(string path){return !disposed&&lease!=IntPtr.Zero&&String.Equals(lockPath,Path.GetFullPath(path),StringComparison.OrdinalIgnoreCase);}
 // The exact object returned/retained by Start, including when its caller throws
 // after Start returns. No PID lookup or new process handle is obtained here.
 public OwnedChild CurrentOwnedChild {get{return current;}}
 static bool SamePath(string a,string b){return String.Equals(Path.GetFullPath(a),Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase);}
 static string FileHash(string path){using(var sha=System.Security.Cryptography.SHA256.Create())using(var f=File.OpenRead(path))return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
 static void RejectReparse(string path){if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("QA build path reparse rejected");}
 static void VerifyQaBuild(string lockPath,string exe,string exeHash,string manifest,string manifestHash){
  string QaRoot=ValidatedQaRoot(lockPath);
  if(!SamePath(lockPath,Path.Combine(QaRoot,"QARuns","launch.lock")))throw new InvalidOperationException("QA common lock path mismatch");
  string build=Path.GetDirectoryName(Path.GetFullPath(exe));string buildId=Path.GetFileName(build);string builds=Path.Combine(QaRoot,"QABuilds");
  if(!System.Text.RegularExpressions.Regex.IsMatch(buildId,@"^(?!0{32}$)[0-9a-f]{32}$") || !SamePath(Path.GetDirectoryName(build),builds) || !SamePath(exe,Path.Combine(build,"PandaRestaurant-Autoplay-QA.exe")) || !SamePath(manifest,Path.Combine(build,"qa-build-evidence.json")))throw new InvalidOperationException("QA build path or identity mismatch");
  if(!System.Text.RegularExpressions.Regex.IsMatch(exeHash??"",@"^[0-9a-f]{64}$")||!System.Text.RegularExpressions.Regex.IsMatch(manifestHash??"",@"^[0-9a-f]{64}$"))throw new InvalidOperationException("QA build hashes invalid");
  foreach(string p in new[]{QaRoot,builds,build,exe,manifest})RejectReparse(p);
  if(FileHash(exe)!=exeHash||FileHash(manifest)!=manifestHash)throw new InvalidOperationException("QA build or manifest hash mismatch");
 }
 // This constructs the lock owner but does not start a Player. The caller must
 // complete full QA build/service preflight before Start. Path and hash checks
 // are repeated just before creation; the separate execution gate stays shut
 // until runtime isolation and the preflight are independently approved.
 public static QaNativeBatchOwner CreateForValidatedQaBuild(string lockPath,string exe,string exeHash,string manifest,string manifestHash){
  return CreateForValidatedQaBuild(lockPath,exe,exeHash,manifest,manifestHash,true);
 }
 public static QaNativeBatchOwner CreateForValidatedQaBuild(string lockPath,string exe,string exeHash,string manifest,string manifestHash,bool autoKill){
  VerifyQaBuild(lockPath,exe,exeHash,manifest,manifestHash);
  var owner=new QaNativeBatchOwner(lockPath);owner.qaExe=Path.GetFullPath(exe);owner.qaExeHash=exeHash;owner.qaManifest=Path.GetFullPath(manifest);owner.qaManifestHash=manifestHash;owner.qaAutoKill=autoKill;return owner;
 }
 public OwnedChild Start(string exe,string cwd,string[] args){
  if(disposed||lease==IntPtr.Zero)throw new ObjectDisposedException("QaNativeBatchOwner");
  if(current!=null&&!current.CompletedAndDisposed)throw new InvalidOperationException("prior child has not completed and released its Job");
  if(!Path.IsPathRooted(exe)||!Path.IsPathRooted(cwd))throw new ArgumentException("absolute paths required");
  if(qaExe!=null){if(!SamePath(exe,qaExe)||!SamePath(cwd,Path.GetDirectoryName(qaExe)))throw new InvalidOperationException("attempt to launch another executable or working directory");VerifyQaBuild(lockPath,qaExe,qaExeHash,qaManifest,qaManifestHash);}
  if(syntheticAutoKill){
   if(args==null||args.Length!=0||!String.Equals(Path.GetFileName(exe),"native-child.exe",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("automatic Job termination restricted to the fixed synthetic child");
   using(var hash=System.Security.Cryptography.SHA256.Create())using(var f=File.OpenRead(exe))if(BitConverter.ToString(hash.ComputeHash(f)).Replace("-","")!="B74E5AE01A821C02078C8E5A32FC6DF20D11CA85A637AAAC7D711EA49E7BC8EF")throw new InvalidOperationException("synthetic child hash mismatch");
  }
  var sec=new Sec{size=Marshal.SizeOf(typeof(Sec)),inherit=0}; IntPtr job=CreateJobObject(ref sec,null);if(job==IntPtr.Zero)throw Err("QA job create");
  IntPtr list=IntPtr.Zero,jobs=IntPtr.Zero,handles=IntPtr.Zero,port=IntPtr.Zero;bool initialized=false,resumed=false;Info p=new Info();
  try {
   port=CreateIoCompletionPort(new IntPtr(-1),IntPtr.Zero,UIntPtr.Zero,1);if(port==IntPtr.Zero)throw Err("QA Job notification port");
   var association=new CompletionAssociation{key=new IntPtr(1),port=port};if(!AssociateJobPort(job,7,ref association,(uint)Marshal.SizeOf(typeof(CompletionAssociation))))throw Err("QA Job notification association");
   // The QA variant is unreachable while the separate execution gate is shut.
   if(syntheticAutoKill||qaAutoKill){var l=new ExtendedLimits();l.basic.flags=0x2000;if(!SetInformationJobObject(job,9,ref l,(uint)Marshal.SizeOf(typeof(ExtendedLimits))))throw Err("QA Job automatic termination");}
   IntPtr bytes=IntPtr.Zero;InitializeProcThreadAttributeList(IntPtr.Zero,2,0,ref bytes);if(bytes==IntPtr.Zero)throw Err("attribute size");
   list=Marshal.AllocHGlobal(bytes);if(!InitializeProcThreadAttributeList(list,2,0,ref bytes))throw Err("attribute init");initialized=true;
   jobs=Marshal.AllocHGlobal(IntPtr.Size);Marshal.WriteIntPtr(jobs,job);handles=Marshal.AllocHGlobal(IntPtr.Size);Marshal.WriteIntPtr(handles,lease);
   if(!UpdateProcThreadAttribute(list,0,new IntPtr(0x2000d),jobs,new IntPtr(IntPtr.Size),IntPtr.Zero,IntPtr.Zero))throw Err("job list");
   if(!UpdateProcThreadAttribute(list,0,new IntPtr(0x20002),handles,new IntPtr(IntPtr.Size),IntPtr.Zero,IntPtr.Zero))throw Err("lease handle list");
   var cmd=new StringBuilder(Quote(exe));foreach(string arg in args)cmd.Append(' ').Append(Quote(arg));
   var si=new StartupEx();si.startup.cb=Marshal.SizeOf(typeof(StartupEx));si.attributes=list;
   if(!CreateProcess(exe,cmd,IntPtr.Zero,IntPtr.Zero,true,0x08080004,IntPtr.Zero,cwd,ref si,out p))throw Err("QA child create");
   bool member;if(!IsProcessInJob(p.process,job,out member)||!member)throw Err("QA job membership");
   var child=new OwnedChild(p.process,p.pid,job,port);p.process=IntPtr.Zero;job=IntPtr.Zero;port=IntPtr.Zero;current=child;
   if(!String.Equals(Path.GetFullPath(exe),Path.GetFullPath(child.ImagePath),StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("created image mismatch");
   if(ResumeThread(p.thread)!=1)throw Err("resume QA child");resumed=true;return child;
  } finally {
   // Directly created suspended child only. Never terminate a job or another PID.
   if(!resumed&&current!=null&&!current.IsDisposed){if(!current.HasExited)current.RequestTermination();current.WaitForExit(10000);if(!current.WaitForJobEmpty(5000))throw new InvalidOperationException("suspended child cleanup unconfirmed");current.Dispose();}
   if(!resumed&&p.process!=IntPtr.Zero){TerminateProcess(p.process,254);WaitForSingleObject(p.process,10000);}
   if(p.thread!=IntPtr.Zero)CloseHandle(p.thread);if(p.process!=IntPtr.Zero)CloseHandle(p.process);
   if(initialized)DeleteProcThreadAttributeList(list);if(list!=IntPtr.Zero)Marshal.FreeHGlobal(list);if(jobs!=IntPtr.Zero)Marshal.FreeHGlobal(jobs);if(handles!=IntPtr.Zero)Marshal.FreeHGlobal(handles);if(job!=IntPtr.Zero)CloseHandle(job);if(port!=IntPtr.Zero)CloseHandle(port);
  }
 }
 public void Dispose(){if(disposed)return;if(current!=null&&!current.IsDisposed)throw new InvalidOperationException("child handle still held");disposed=true;if(lease!=IntPtr.Zero){CloseHandle(lease);lease=IntPtr.Zero;}}
 // Candidate observer handshake only. The caller must authenticate the request,
 // duplicate these from its exact directly-created manager before acknowledging
 // readiness, and retain that observer independently of the manager/UI lifetime.
 public ObservationHandles GetObservationHandles(){if(disposed||lease==IntPtr.Zero||current==null||current.IsDisposed)throw new InvalidOperationException("no live owner observation export");return new ObservationHandles{ownershipId=current.OwnershipId,pid=current.Id,imagePath=current.ImagePath,startUtcTicks=current.StartTime.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture),processHandleValue=current.Handle.ToInt64(),jobHandleValue=current.ObservationJobHandle.ToInt64(),leaseHandleValue=lease.ToInt64(),lockPath=lockPath};}
 public sealed class ObservationHandles {public string ownershipId,imagePath,startUtcTicks,lockPath;public int pid;public long processHandleValue,jobHandleValue,leaseHandleValue;}
 public sealed class JobMember {public long pid;public string image;public string startUtcTicks;public string status;}
 public sealed class JobObservation {public uint total,active,terminated;public bool complete;public JobMember[] members;}
 public sealed class JobNotification {public uint message;public long pid;public string observedUtc,image,startUtcTicks,status;public bool? exitObserved;public int? exitCode;internal IntPtr handle;}
 public sealed class DirectExitEvidence {public string ownershipId,imagePath,startUtcTicks,observedUtc;public int pid;public long creationHandleValue;public bool exitObserved,processHandleReleased;public int? exitCode;}
 public sealed class JobDrainEvidence {public string status,startedUtc,finishedUtc,terminationRequestedUtc,error;public bool terminationRequested;public uint? active;public long elapsedMs;public DirectExitEvidence directExit;}
 public sealed class OwnedChild : IDisposable {
  IntPtr process,job,port; readonly int pid; readonly string imagePath,ownershipId; readonly long creationHandleValue; readonly DateTime directStartTime; bool disposed,completedAndDisposed,directExitCached,jobTerminationRequested; int directExitCode; string directExitObservedUtc,jobTerminationRequestedUtc; volatile bool stopNotifications; readonly List<JobNotification> notifications=new List<JobNotification>(); readonly object notificationLock=new object(); Thread notificationThread; bool notificationOverflow; string notificationError;
  internal OwnedChild(IntPtr p,uint id,IntPtr j,IntPtr completionPort){process=p;pid=checked((int)id);job=j;port=completionPort;creationHandleValue=p.ToInt64();ownershipId=Guid.NewGuid().ToString("N");var b=new StringBuilder(32768);int n=b.Capacity;if(!QueryFullProcessImageName(process,0,b,ref n))throw Err("child image at creation");imagePath=b.ToString();if(String.IsNullOrEmpty(imagePath))throw new InvalidOperationException("child image unavailable at creation");FT c,e,k,u;if(!GetProcessTimes(process,out c,out e,out k,out u))throw Err("child times at creation");directStartTime=DateTime.FromFileTimeUtc(((long)c.hi<<32)|c.lo);notificationThread=new Thread(NotificationLoop);notificationThread.IsBackground=true;notificationThread.Start();}
  void NotificationLoop(){
   try{while(true){uint message;UIntPtr key;IntPtr value;bool ok=GetQueuedCompletionStatus(port,out message,out key,out value,100);
    if(!ok){int error=Marshal.GetLastWin32Error();if(error==258){if(stopNotifications)break;continue;}throw new Win32Exception(error,"QA Job notification read");}
    var item=new JobNotification{message=message,pid=value.ToInt64(),observedUtc=DateTime.UtcNow.ToString("o"),status="NOT_PROCESS_CREATION"};
    if(message==6){item.status="IDENTITY_UNAVAILABLE";if(item.pid>0&&item.pid<=UInt32.MaxValue){IntPtr h=OpenProcess(0x00101000,false,(uint)item.pid);if(h!=IntPtr.Zero){bool member;var b=new StringBuilder(32768);int n=b.Capacity;FT c,e,k,u;if(IsProcessInJob(h,job,out member)&&member&&QueryFullProcessImageName(h,0,b,ref n)&&b.Length>0&&GetProcessTimes(h,out c,out e,out k,out u)){item.image=b.ToString();item.startUtcTicks=DateTime.FromFileTimeUtc(((long)c.hi<<32)|c.lo).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);item.status="VERIFIED_AT_NOTIFICATION";item.handle=h;}else CloseHandle(h);}}}
    lock(notificationLock){if(notifications.Count<4096)notifications.Add(item);else{notificationOverflow=true;if(item.handle!=IntPtr.Zero)CloseHandle(item.handle);}}
   }}catch(Exception e){lock(notificationLock){notificationError=e.GetType().Name+": "+e.Message;}}
  }
  public object[] GetJobNotificationSnapshot(){Check();lock(notificationLock){return new object[]{notificationOverflow,notificationError,notifications.ToArray()};}}
  public object[] FinishJobNotifications(){Check();ReleaseExitedReferences();if(!HasExited||ActiveJobMembers!=0)throw new InvalidOperationException("Job still active; notifications cannot be finalized");stopNotifications=true;if(!notificationThread.Join(3000))throw new InvalidOperationException("Job notification worker did not stop");lock(notificationLock){foreach(var n in notifications){if(n.handle!=IntPtr.Zero){uint wait=WaitForSingleObject(n.handle,0),code;n.exitObserved=wait==0;if(wait==0&&GetExitCodeProcess(n.handle,out code))n.exitCode=unchecked((int)code);CloseHandle(n.handle);n.handle=IntPtr.Zero;}}return new object[]{notificationOverflow,notificationError,notifications.ToArray()};}}
  public bool IsDisposed {get{return disposed;}} public bool CompletedAndDisposed {get{return completedAndDisposed;}} public int Id {get{return pid;}} public string OwnershipId {get{return ownershipId;}} public IntPtr Handle {get{Check();if(process==IntPtr.Zero)throw new InvalidOperationException("direct process handle released; use cached DirectExitEvidence");return process;}}
  public IntPtr NotificationPortHandle {get{Check();return port;}}
  internal IntPtr ObservationJobHandle {get{Check();return job;}}
  void Check(){if(disposed||job==IntPtr.Zero)throw new ObjectDisposedException("OwnedChild");}
  public DateTime StartTime {get{return directStartTime;}}
  // Windows may return an empty image name after a process exits. This path
  // was obtained from the exact creation handle before the child was resumed.
  public string ImagePath {get{return imagePath;}}
  public bool WaitForExit(int ms){if(ms<0)throw new ArgumentOutOfRangeException("ms");if(directExitCached)return true;Check();uint r=WaitForSingleObject(process,(uint)ms);if(r==0){uint code;if(!GetExitCodeProcess(process,out code))throw Err("cache direct exit code");directExitCode=unchecked((int)code);directExitObservedUtc=DateTime.UtcNow.ToString("o");directExitCached=true;return true;}if(r==258)return false;throw Err("child wait");}
  public bool HasExited {get{return WaitForExit(0);}}
  public int ExitCode {get{if(!HasExited)throw new InvalidOperationException("exit not observed");return directExitCode;}}
  // Identity was captured before ResumeThread. This remains readable after the
  // original OS handle is closed; the numeric handle value is provenance only
  // and must never be reopened or passed back to an OS operation.
  public DirectExitEvidence GetDirectExitEvidence(){return new DirectExitEvidence{ownershipId=ownershipId,pid=pid,imagePath=imagePath,startUtcTicks=directStartTime.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture),creationHandleValue=creationHandleValue,exitObserved=directExitCached,exitCode=directExitCached?(int?)directExitCode:null,observedUtc=directExitObservedUtc,processHandleReleased=process==IntPtr.Zero};}
  public uint ActiveJobMembers {get{Check();Accounting a;uint n;if(!QueryInformationJobObject(job,1,out a,(uint)Marshal.SizeOf(typeof(Accounting)),out n))throw Err("QA job accounting");return a.active;}}
  // Only PIDs returned by this owned Job are opened, read-only, and rechecked
  // against this Job. A disappearing member produces incomplete observation.
  public JobObservation ObserveJob(){
   Check();Accounting a;uint used;if(!QueryInformationJobObject(job,1,out a,(uint)Marshal.SizeOf(typeof(Accounting)),out used))throw Err("QA job accounting");
   int capacity=1024;IntPtr mem=Marshal.AllocHGlobal(8+IntPtr.Size*capacity);
   try{
    if(!QueryJobList(job,3,mem,(uint)(8+IntPtr.Size*capacity),out used))throw Err("QA job member list");
    int assigned=Marshal.ReadInt32(mem,0),count=Marshal.ReadInt32(mem,4);if(count<0||count>capacity||assigned<count)throw new InvalidOperationException("QA job list invalid");
    var members=new JobMember[count];bool complete=assigned==count&&a.active==(uint)count;
    for(int i=0;i<count;i++){
     long memberId=Marshal.ReadIntPtr(mem,8+i*IntPtr.Size).ToInt64();var m=new JobMember{pid=memberId,status="UNVERIFIED"};members[i]=m;
     if(memberId<=0||memberId>UInt32.MaxValue){complete=false;continue;}
     IntPtr p=OpenProcess(0x00101000,false,(uint)memberId);if(p==IntPtr.Zero){complete=false;m.status="OPEN_UNAVAILABLE";continue;}
     try{
      bool inJob;if(!IsProcessInJob(p,job,out inJob)||!inJob){complete=false;m.status="JOB_MEMBERSHIP_CHANGED";continue;}
      var b=new StringBuilder(32768);int n=b.Capacity;FT c,e,k,u;
      if(!QueryFullProcessImageName(p,0,b,ref n)||b.Length==0||!GetProcessTimes(p,out c,out e,out k,out u)){complete=false;m.status="IDENTITY_UNAVAILABLE";continue;}
      m.image=b.ToString();m.startUtcTicks=DateTime.FromFileTimeUtc(((long)c.hi<<32)|c.lo).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);m.status="VERIFIED_AT_OBSERVATION";
     }finally{CloseHandle(p);}
    }
    return new JobObservation{total=a.total,active=a.active,terminated=a.terminated,complete=complete,members=members};
   }finally{Marshal.FreeHGlobal(mem);}
  }
  // Exited process object references can keep Job ActiveProcesses nonzero.
  // Cache the exact creation handle's exit evidence before releasing it; retain
  // live handles and the Job/lease while polling so no ownership is weakened.
  void ReleaseExitedReferences(){
   if(process!=IntPtr.Zero&&HasExited){if(!CloseHandle(process))throw Err("close exited direct process");process=IntPtr.Zero;}
   lock(notificationLock){foreach(var n in notifications){if(n.handle==IntPtr.Zero)continue;uint wait=WaitForSingleObject(n.handle,0);if(wait==258)continue;if(wait!=0)throw Err("notification exit wait");uint code;if(!GetExitCodeProcess(n.handle,out code))throw Err("notification exit code");n.exitObserved=true;n.exitCode=unchecked((int)code);if(!CloseHandle(n.handle))throw Err("close exited notification process");n.handle=IntPtr.Zero;}}
  }
  public bool WaitForJobEmpty(int ms){Check();if(ms<0)throw new ArgumentOutOfRangeException("ms");var sw=System.Diagnostics.Stopwatch.StartNew();while(true){ReleaseExitedReferences();if(ActiveJobMembers==0&&HasExited)return true;if(sw.ElapsedMilliseconds>=ms)return false;System.Threading.Thread.Sleep(10);}}
  public void RequestTermination(){Check();if(HasExited)return;if(!TerminateProcess(process,253)){int error=Marshal.GetLastWin32Error();if(HasExited)return;throw new Win32Exception(error,"direct termination request");}}
  // No PID lookup or process-name matching. Only the unnamed Job created by
  // this owner and assigned atomically at process creation can be terminated.
  public void RequestOwnedJobTermination(){Check();ReleaseExitedReferences();if(ActiveJobMembers==0||jobTerminationRequested)return;if(!TerminateJobObject(job,253))throw Err("exact owned QA Job termination request");jobTerminationRequested=true;jobTerminationRequestedUtc=DateTime.UtcNow.ToString("o");}
  public JobDrainEvidence DrainOwnedJob(int graceMs,int terminationWaitMs){Check();if(graceMs<0||terminationWaitMs<0)throw new ArgumentOutOfRangeException("drain deadline");var result=new JobDrainEvidence{status="OCCUPANCY_UNCONFIRMED",startedUtc=DateTime.UtcNow.ToString("o")};var sw=System.Diagnostics.Stopwatch.StartNew();try{if(!WaitForJobEmpty(graceMs)){RequestOwnedJobTermination();WaitForJobEmpty(terminationWaitMs);}result.active=ActiveJobMembers;if(HasExited&&result.active==0)result.status="RELEASE_CONFIRMED";}catch(Exception e){result.error=e.GetType().Name+": "+e.Message;}result.terminationRequested=jobTerminationRequested;result.terminationRequestedUtc=jobTerminationRequestedUtc;result.directExit=GetDirectExitEvidence();result.elapsedMs=sw.ElapsedMilliseconds;result.finishedUtc=DateTime.UtcNow.ToString("o");return result;}
  public void Dispose(){if(disposed)return;if(!HasExited)throw new InvalidOperationException("direct child exit not observed; retain owner and lease");ReleaseExitedReferences();if(ActiveJobMembers!=0)throw new InvalidOperationException("QA job still active; retain owner and lease");FinishJobNotifications();disposed=true;completedAndDisposed=true;if(process!=IntPtr.Zero){CloseHandle(process);process=IntPtr.Zero;}if(job!=IntPtr.Zero){CloseHandle(job);job=IntPtr.Zero;}if(port!=IntPtr.Zero){CloseHandle(port);port=IntPtr.Zero;}}
 }
}
