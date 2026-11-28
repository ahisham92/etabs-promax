using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CsiProMax.Assistant.Field;

/// <summary>
/// Keeps the program an Engine run started, and every process it starts (its solver runs as a process of its own),
/// at full speed. Windows 11 slows a process whose window is not the one in front (EcoQoS, "efficiency mode"): its
/// threads go to the slower cores at lower clocks. Ahmed's real model on his PC, 2026-11-28: every stage of the
/// analysis took about twice as long in the Engine's minimised program as in his own one in front (P-delta case
/// 318 s against 183 s, stiffness solve 156 s against 77 s, 104 linear cases 10.6 minutes against 5.5), with the
/// same solver, threads and model, and the PC about 85% idle. Each process is told once, through
/// SetProcessInformation(ProcessPowerThrottling), that its speed is not to be throttled, and its priority is raised to
/// above normal. Nothing else about the process changes.
/// </summary>
public static class FullSpeed
{
    private static readonly HashSet<int> Told = [];
    private static readonly object Gate = new();

    private const int ProcessPowerThrottling = 4;
    private const uint ExecutionSpeed = 0x1;
    private const uint IgnoreTimerResolution = 0x4;

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerThrottlingState { public uint Version; public uint ControlMask; public uint StateMask; }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessInformation(IntPtr process, int infoClass, ref PowerThrottlingState info, uint size);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage, ProcessId; public IntPtr DefaultHeapId; public uint ModuleId, Threads, ParentProcessId;
        public int PriClassBase; public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32FirstW(IntPtr snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32NextW(IntPtr snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

    /// <summary>The priority the run's program and its solver get.</summary>
    internal const ProcessPriorityClass Priority = ProcessPriorityClass.AboveNormal;

    /// <summary>The settings a process is given: throttling of its speed and of its timers turned off (not left to Windows).</summary>
    internal static (uint Control, uint State) Settings => (ExecutionSpeed | IgnoreTimerResolution, 0);

    /// <summary>
    /// Tells <paramref name="rootId"/> and every process below it, each once, not to be slowed. The names of the
    /// processes told this time (empty when none was new). Never throws: a process that is gone or refuses keeps
    /// running as it was.
    /// </summary>
    public static List<string> Tree(int rootId)
    {
        var said = new List<string>();
        if (rootId <= 0 || !OperatingSystem.IsWindows()) return said;
        try
        {
            foreach (var id in Below(rootId).Prepend(rootId))
            {
                lock (Gate) if (!Told.Add(id)) continue;
                if (Give(id) is { } name) said.Add(name);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { /* the run goes on as it was */ }
        return said;
    }

    private static string? Give(int id)
    {
        try
        {
            using var p = Process.GetProcessById(id);
            var state = new PowerThrottlingState { Version = 1, ControlMask = Settings.Control, StateMask = Settings.State };
            var ok = SetProcessInformation(p.Handle, ProcessPowerThrottling, ref state, (uint)Marshal.SizeOf<PowerThrottlingState>());
            // Above normal (Ahmed 2026-11-28 23:34: "if there is way to assign more to the run to make it faster do so"):
            // the run comes before the PC's other work. Never High or Realtime, which would starve the PC's own window
            // and input. The solver and its options are never touched, so the results are the same.
            if (p.PriorityClass is ProcessPriorityClass.Idle or ProcessPriorityClass.BelowNormal or ProcessPriorityClass.Normal) p.PriorityClass = Priority;
            return ok ? p.ProcessName : null;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException or UnauthorizedAccessException) { return null; }
    }

    [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);
    private const uint Continuous = 0x80000000, SystemRequired = 0x1, DisplayRequired = 0x2;

    /// <summary>The flags a run holds: the PC stays on and its screen stays on, as a video player asks.</summary>
    internal static uint AwakeFlags => Continuous | SystemRequired | DisplayRequired;

    /// <summary>
    /// Keeps the PC and its screen awake while a run works, through the same power request a video player makes
    /// (SetThreadExecutionState), so the PC does not sleep or blank its screen during a long analysis and results read
    /// (Ahmed 2026-11-28 23:37: "make sure the computer does not lock"). No setting or policy of the PC is changed:
    /// the request ends when the run ends, or when its thread does. Dispose on the thread that asked.
    /// </summary>
    public static IDisposable Awake()
    {
        if (!OperatingSystem.IsWindows()) return new Release(false);
        try { return new Release(SetThreadExecutionState(AwakeFlags) != 0); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return new Release(false); }
    }

    private sealed class Release(bool held) : IDisposable
    {
        private bool _held = held;
        public void Dispose()
        {
            if (!_held) return;
            _held = false;
            try { SetThreadExecutionState(Continuous); } catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
        }
    }

    /// <summary>Every process below <paramref name="rootId"/> (its children, theirs, and so on).</summary>
    private static List<int> Below(int rootId)
    {
        var parentOf = new List<(int Id, int Parent)>();
        var snap = CreateToolhelp32Snapshot(0x2, 0);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return [];
        try
        {
            var e = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
            if (Process32FirstW(snap, ref e))
                do parentOf.Add(((int)e.ProcessId, (int)e.ParentProcessId)); while (Process32NextW(snap, ref e));
        }
        finally { CloseHandle(snap); }
        return Descendants(rootId, parentOf);
    }

    /// <summary>The processes below <paramref name="rootId"/> in a list of (process, parent) pairs; a loop in the list is never followed twice.</summary>
    internal static List<int> Descendants(int rootId, IReadOnlyList<(int Id, int Parent)> parentOf)
    {
        var found = new List<int>(); var seen = new HashSet<int> { rootId }; var next = new Queue<int>(); next.Enqueue(rootId);
        while (next.Count > 0)
        {
            var at = next.Dequeue();
            foreach (var (id, parent) in parentOf)
                if (parent == at && id != at && seen.Add(id)) { found.Add(id); next.Enqueue(id); }
        }
        return found;
    }
}
