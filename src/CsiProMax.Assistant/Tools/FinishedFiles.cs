using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// Tells when ETABS has done with its result files while it still saves its model, and takes a copy of them that gives way to it. // ETABS itself
///
/// Why (Ahmed 2027-01-01, gap 77: "Keep trying"): on the large building the results are whole in the files 86 to 173 s before ETABS // ETABS itself
/// answers. In all seven large Runs (2026-12-30 to 2027-01-01) the order was the same: the .LOG says complete; then .Y, .Y$$ and .Y_1
/// are written, and .Y_ last, 16 to 44 s after the .LOG; none of them changes again; then the .EDB (70 to 145 s later) and the .msh.
/// The one Run that lost its model was read while .Y_ was still held and growing, so the .LOG alone is no sign.
/// </summary>
internal static class FinishedFiles
{
    /// <summary>How long nothing may change or be held before the files are taken as done with.</summary>
    internal static TimeSpan Quiet { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Whether a process holds any of the files open; null when Windows cannot say. Windows' Restart Manager is asked, which opens none of them.
    /// </summary>
    internal static Func<IReadOnlyList<string>, bool?> Held { get; set; } = files => FileHolders.Asked(files) is { } who ? who.Count > 0 : null;

    /// <summary>
    /// Whether the times of the files are those of an analysis the program has finished writing: .Y from after the .LOG said complete
    /// (<paramref name="saidUtc"/>, seen up to 3 s late), and .Y_ the last of all.
    /// </summary>
    internal static bool InOrder(IReadOnlyDictionary<string, (long Size, DateTime Utc)> seen, DateTime saidUtc) =>
        seen.TryGetValue(".Y", out var y) && seen.TryGetValue(".Y_", out var last) && y.Size > 0 && last.Size > 0
        && y.Utc >= saidUtc.AddSeconds(-3) && last.Utc > y.Utc && seen.Values.All(f => f.Utc <= last.Utc);

    /// <summary>Room for copies on that disk beside what the program itself still writes, and memory to work in: without both, the program is waited for.</summary>
    internal static bool Room(string folder, long bytes) =>
        NumericResults.FreeBytes(folder) is { } free && free > bytes * 2 + NumericResults.DiskReserve && FreeMemory() > 6L << 30;

    /// <summary>
    /// Copies a file that another program may want back at any moment. Windows tells us before it lets that program open the file in a way
    /// our reading would be in (an opportunistic lock, as the search index and backup programs use): ours is closed first and the other's
    /// open then goes on as if we had never been there. False when that happened, or when such a lock is not to be had: then nothing is copied.
    /// </summary>
    internal static bool Copy(string from, string to, CancellationToken stop)
    {
        if (!OperatingSystem.IsWindows() || IntPtr.Size != 8) return false;
        // shared with everything, overlapped, and opened only together with the lock that is asked for next
        using var file = CreateFile(from, 0x80000000, 7, IntPtr.Zero, 3, 0x40000000 | 0x00040000 | 0x08000000, IntPtr.Zero);
        if (file.IsInvalid) return false;
        using ManualResetEvent wanted = new(false), read = new(false);
        const int part = 1 << 22, room = 64;
        // the lock's own input (12 bytes), its answer (24) and the two requests Windows keeps writing to until they end
        var all = Marshal.AllocHGlobal(part + 4 * room);
        IntPtr ask = all + part, answer = ask + room, waiting = answer + room, reading = waiting + room;
        var pending = false;
        try
        {
            Marshal.Copy(new byte[4 * room], 0, ask, 4 * room);
            Marshal.WriteInt16(ask, 0, 1); Marshal.WriteInt16(ask, 2, 12);
            Marshal.WriteInt32(ask, 4, 3); // kept for reading, and for the handle: told of any open that ours would refuse
            Marshal.WriteInt32(ask, 8, 1); // a request
            Marshal.WriteIntPtr(waiting, 16 + 8, wanted.SafeWaitHandle.DangerousGetHandle());
            if (DeviceIoControl(file, 0x00090240, ask, 12, answer, 24, out _, waiting) || Marshal.GetLastPInvokeError() != 997) return false;
            pending = true;
            using var copy = new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.Read, 1);
            var buffer = new byte[part];
            for (long at = 0; ;)
            {
                if (stop.IsCancellationRequested || wanted.WaitOne(0)) return false;
                Marshal.WriteInt32(reading, 16, (int)(at & 0xFFFFFFFF)); Marshal.WriteInt32(reading, 20, (int)(at >> 32));
                read.Reset();
                Marshal.WriteIntPtr(reading, 16 + 8, read.SafeWaitHandle.DangerousGetHandle());
                if (!ReadFile(file, all, part, IntPtr.Zero, reading) && Marshal.GetLastPInvokeError() is var error && error != 997) return error == 38;
                if (!GetOverlappedResult(file, reading, out var got, true)) return Marshal.GetLastPInvokeError() == 38; // the end of the file
                if (got == 0) return true;
                Marshal.Copy(all, buffer, 0, (int)got);
                copy.Write(buffer, 0, (int)got);
                at += got;
            }
        }
        finally
        {
            file.Dispose(); // ends the lock: whoever waits for the file goes on now
            // Windows still writes to that memory until the request has ended; it is left to it in the case that it doesn't.
            if (!pending || wanted.WaitOne(10_000)) Marshal.FreeHGlobal(all);
        }
    }

    /// <summary>What takes the copies (<see cref="Copy"/>); the tests put a stand-in here.</summary>
    internal static Func<string, string, CancellationToken, bool> Take { get; set; } = Copy;

    /// <summary>Does work at Windows' background level, where the disk serves every other program first.</summary>
    internal static T Behind<T>(Func<T> work)
    {
        var on = OperatingSystem.IsWindows() && SetThreadPriority(GetCurrentThread(), 0x00010000);
        try { return work(); }
        finally { if (on) SetThreadPriority(GetCurrentThread(), 0x00020000); }
    }

    private static long FreeMemory()
    {
        if (!OperatingSystem.IsWindows()) return long.MaxValue;
        var s = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref s) ? (long)s.Free : 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus { public uint Length, Load; public ulong Total, Free, TotalPage, FreePage, TotalVirtual, FreeVirtual, Extended; }

    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetThreadPriority(IntPtr thread, int priority);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle file, uint code, IntPtr input, int inputSize, IntPtr output, int outputSize, out int returned, IntPtr overlapped);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadFile(SafeFileHandle file, IntPtr buffer, int size, IntPtr read, IntPtr overlapped);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetOverlappedResult(SafeFileHandle file, IntPtr overlapped, out uint read, [MarshalAs(UnmanagedType.Bool)] bool wait);
}
