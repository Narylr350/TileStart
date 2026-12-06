<#
.SYNOPSIS
Observe one manual Start action on a dedicated, signed-in touch device.
.EXAMPLE
.\scripts\Trace-FullscreenStart.ps1 -Action Swipe -UseDesktop
.NOTES
Return to the fullscreen app during the five-second lead-in. Perform only the named
action. Output reports observations, not a pass. No input hook, screenshots or titles.
#>
param([Parameter(Mandatory)][ValidateSet('Tap','Swipe','WinKey','CoveredClick')][string]$Action,
      [ValidateRange(5,45)][int]$Seconds=12, [switch]$UseDesktop)
$ErrorActionPreference='Stop'
if (!$UseDesktop -or ![Environment]::UserInteractive -or [Diagnostics.Process]::GetCurrentProcess().SessionId -eq 0) {
    throw 'Requires -UseDesktop on the dedicated interactive test desktop.'
}
if (!('FullscreenStartObservation' -as [type])) {
    Add-Type @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
[ComImport, Guid("2246EA2D-CAEA-4444-A3C4-6DE827E44313"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IQaAppVisibility {
    [PreserveSig] int GetAppVisibilityOnMonitor(IntPtr monitor,out int visibility);
    [PreserveSig] int IsLauncherVisible([MarshalAs(UnmanagedType.Bool)] out bool visible);
}
public sealed class FullscreenStartObservation : IDisposable {
    IQaAppVisibility shell;
    public FullscreenStartObservation() {
        try { shell=(IQaAppVisibility)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("7E5FE3D9-985F-4908-91F9-EE19F9FD1514"))); }
        catch(COMException) {} catch(InvalidCastException) {}
    }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out int pid);
    public string Launcher() {
        bool v;
        try { if(shell!=null && shell.IsLauncherVisible(out v)==0) return v?"visible":"hidden"; }
        catch(COMException) {}
        return "unknown";
    }
    public string Foreground() {
        int pid;
        if(GetWindowThreadProcessId(GetForegroundWindow(),out pid)==0) return "unknown";
        try { using(var p=Process.GetProcessById(pid)) {
            switch(p.ProcessName.ToLowerInvariant()) {
                case "startmenuexperiencehost": return "native-start";
                case "tilestart.host": return "tilestart";
                case "explorer": return "explorer";
                default: return "other";
            }
        } } catch(ArgumentException) {return "unknown";} catch(InvalidOperationException) {return "unknown";}
    }
    public void Dispose() { if(shell!=null) Marshal.ReleaseComObject(shell); shell=null; }
}
'@
}
Write-Host "Return to the fullscreen app. After five seconds perform $Action once."
Start-Sleep -Seconds 5
$start=Get-Date
$timer=[Diagnostics.Stopwatch]::StartNew()
$probe=[FullscreenStartObservation]::new()
$events=@()
try {
    $last=''
    while ($timer.Elapsed.TotalSeconds -lt $Seconds) {
        $fg=$probe.Foreground(); $native=$probe.Launcher()
        if ("$fg/$native" -ne $last) {
            $events += [pscustomobject]@{ ms=$timer.ElapsedMilliseconds; foreground=$fg; launcher=$native }
            $last="$fg/$native"
        }
        Start-Sleep -Milliseconds 100
    }
} finally { $probe.Dispose() }
$end=Get-Date
# 只报告采样期间确实看到的标记；旧版本没有 IPC 标记，没看到不能解读为请求从未发出。
$seen=@()
foreach ($name in 'ShellHook.log','TileStart.log') {
    $path=Join-Path "$env:LOCALAPPDATA\TileStart" $name
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { continue }
    foreach ($line in (Get-Content -LiteralPath $path -Tail 500)) {
        if ($line -notmatch '^\[(?<ts>\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3})\]') {continue}
        $at=[datetime]::ParseExact($Matches.ts,'yyyy-MM-dd HH:mm:ss.fff',[cultureinfo]::InvariantCulture)
        if ($at -lt $start -or $at -gt $end) { continue }
        if ($line -match 'SC_TASKLIST observed:.*delivered=([01])\.') { $seen+="SC_TASKLIST delivered=$($Matches[1])" }
        elseif ($line -match 'IPC OPEN dispatched\.') { $seen+='IPC OPEN dispatched' }
    }
}
[pscustomobject]@{manualAction=$Action; seconds=$Seconds; transitions=$events; observedLogMarkers=$seen} | ConvertTo-Json -Depth 4
