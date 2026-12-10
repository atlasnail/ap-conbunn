using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
string project = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, ".test-work/runtime-test/game"));
string exe = Path.Combine(project, "ConbunnCardboard.exe");
string result = Path.Combine(project, Array.IndexOf(args, "--network") >= 0 ? "network-result.txt" : "content-result.txt");
string log = Path.Combine(project, "ui-native.log");
if (!File.Exists(exe)) throw new FileNotFoundException("Disposable player missing", exe);
if (File.Exists(result)) File.Delete(result);
Environment.SetEnvironmentVariable("SNAIL_TEST_GAME", project);
Environment.SetEnvironmentVariable("SNAIL_UI_ONLY", "1");
string desktopName = "ConbunnUiProbe_" + Guid.NewGuid().ToString("N");
IntPtr desktop = Native.CreateDesktop(desktopName, null, IntPtr.Zero, 0, 0x01ff, IntPtr.Zero);
if (desktop == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateDesktop");
try
{
    var si = new Native.StartupInfo { cb = Marshal.SizeOf<Native.StartupInfo>(), desktop = desktopName };
    var command = new StringBuilder("\"" + exe + "\" -screen-width 1280 -screen-height 720 -screen-fullscreen 0 -force-d3d11 -logFile \"" + log + "\"");
    if (!Native.CreateProcess(exe, command, IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, project, ref si, out var pi))
        throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateProcess");
    try
    {
        uint resultWait = 1;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (resultWait != 0 && timer.Elapsed.TotalSeconds < 90) resultWait = Native.WaitForSingleObject(pi.process, 1000);
        if (resultWait != 0) { Native.TerminateProcess(pi.process, 1); throw new Exception("Timeout: " + resultWait); }
        Native.GetExitCodeProcess(pi.process, out uint code);
        Console.WriteLine("Unity exit=" + code);
        if (!File.Exists(result)) throw new Exception("Probe did not produce a result");
        Console.Write(File.ReadAllText(result));
        if (code != 0 || !File.ReadAllText(result).StartsWith("PASS")) Environment.ExitCode = 1;
    }
    finally { Native.CloseHandle(pi.thread); Native.CloseHandle(pi.process); }
}
finally { Native.CloseDesktop(desktop); }

static class Native
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct StartupInfo { public int cb; public string reserved, desktop, title; public int x,y,xsize,ysize,xchars,ychars,fill,flags; public short show,reserved2; public IntPtr reservedPtr,stdin,stdout,stderr; }
    [StructLayout(LayoutKind.Sequential)] public struct ProcessInfo { public IntPtr process,thread; public int processId,threadId; }
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)] public static extern IntPtr CreateDesktop(string name, string device, IntPtr devmode, int flags, int access, IntPtr attributes);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] public static extern bool CreateProcess(string app, StringBuilder command, IntPtr p, IntPtr t, bool inherit, int flags, IntPtr environment, string cwd, ref StartupInfo si, out ProcessInfo pi);
    [DllImport("kernel32.dll")] public static extern uint WaitForSingleObject(IntPtr handle, uint ms);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool GetExitCodeProcess(IntPtr handle, out uint code);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool TerminateProcess(IntPtr handle, uint code);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr handle);
}
