using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace FromCam.Memory;

public enum AddressingMode
{
    Absolute,
    Relative
}

public sealed record AobPattern(
    byte[] Bytes,
    string Mask,
    int PatternOffset = 0,
    AddressingMode Mode = AddressingMode.Absolute,
    int RelativeOffsetPos = 0,
    int InstructionLength = 0);

public sealed class MemoryClient : IDisposable
{
    private const uint ProcessAllAccess = 0x001F0FFF;
    private const uint PageExecuteReadWrite = 0x40;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, IntPtr lpBuffer, int dwSize, out IntPtr lpNumberOfBytesRead);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, IntPtr lpBuffer, int dwSize, out IntPtr lpNumberOfBytesWritten);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualProtectEx(IntPtr hProcess, IntPtr lpAddress, UIntPtr dwSize, uint flNewProtect, out uint lpflOldProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualAllocEx(IntPtr hProcess, IntPtr lpAddress, UIntPtr dwSize, uint flAllocationType, uint flProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualFreeEx(IntPtr hProcess, IntPtr lpAddress, UIntPtr dwSize, uint dwFreeType);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateRemoteThread(IntPtr hProcess, IntPtr lpThreadAttributes, UIntPtr dwStackSize,
        IntPtr lpStartAddress, IntPtr lpParameter, uint dwCreationFlags, out uint lpThreadId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

    private const uint StillActive = 259;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string lpModuleName);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
    private static extern IntPtr GetProcAddress(IntPtr hModule, string lpProcName);

    private IntPtr _handle = IntPtr.Zero;
    private Process? _process;
    private volatile bool _attached;
    private bool _isFixedBase;
    private int _lastAttachFailPid;

    public bool IsAttached => _attached && _handle != IntPtr.Zero;
    public bool LastAttachAccessDenied { get; private set; }
    public int ProcessId => _process?.Id ?? 0;
    public string? AttachedProcessPath { get; private set; }
    public IntPtr MainWindowHandle
    {
        get
        {
            if (!_attached || _process == null) return IntPtr.Zero;
            try { return _process.MainWindowHandle; } catch { return IntPtr.Zero; }
        }
    }
    public nint BaseAddress { get; private set; }
    public int ModuleSize { get; private set; }

    public bool CheckAlive()
    {
        if (!_attached || _handle == IntPtr.Zero) return false;
        try
        {
            if (WaitForSingleObject(_handle, 0) == 0 ||
                !GetExitCodeProcess(_handle, out uint exitCode) || exitCode != StillActive ||
                BaseAddress == 0 || (!_isFixedBase && (!TryRead<ushort>(BaseAddress, out ushort mz) || mz != 0x5A4D)) ||
                (_isFixedBase && !TryReadBytes(BaseAddress, 4, out _)))
            {
                Detach();
                return false;
            }
            return true;
        }
        catch
        {
            Detach();
            return false;
        }
    }

    public bool Attach(string processName, string[]? extraProcessNames = null, nint fixedBase = 0, int fixedSize = 0)
    {
        Detach();
        LastAttachAccessDenied = false;

        var procs = new List<Process>();
        procs.AddRange(Process.GetProcessesByName(processName));
        if (extraProcessNames != null)
        {
            foreach (var extra in extraProcessNames)
                procs.AddRange(Process.GetProcessesByName(extra));
        }
        if (procs.Count == 0) return false;

        // Prefer processes that own a visible main window (e.g. Regaliant spawns a headless helper + main game window)
        procs.Sort((a, b) =>
        {
            bool ha = false, hb = false;
            try { ha = a.MainWindowHandle != IntPtr.Zero; } catch { }
            try { hb = b.MainWindowHandle != IntPtr.Zero; } catch { }
            return hb.CompareTo(ha);
        });

        Process? kept = null;
        try
        {
            foreach (var proc in procs)
            {
                IntPtr handle = IntPtr.Zero;
                try
                {
                    handle = OpenProcess(ProcessAllAccess, false, proc.Id);
                    if (handle == IntPtr.Zero)
                        handle = OpenProcess(0x0010043A, false, proc.Id); // VM_READ|VM_WRITE|VM_OPERATION|QUERY_INFO|CREATE_THREAD|SYNCHRONIZE
                    if (handle == IntPtr.Zero)
                    {
                        int err = Marshal.GetLastWin32Error();
                        if (err == 5) LastAttachAccessDenied = true;
                        if (_lastAttachFailPid != proc.Id)
                        {
                            _lastAttachFailPid = proc.Id;
                            App.LogError("MemoryClient.Attach", new Exception($"OpenProcess failed for {proc.ProcessName} (PID={proc.Id}, Win32Error={err})"));
                        }
                        continue;
                    }

                    if (WaitForSingleObject(handle, 0) == 0 ||
                        !GetExitCodeProcess(handle, out uint exitCode) || exitCode != StillActive)
                    {
                        if (_lastAttachFailPid != proc.Id)
                        {
                            _lastAttachFailPid = proc.Id;
                            App.LogInfo($"Attach skipped {proc.ProcessName} (PID={proc.Id}): process not active");
                        }
                        CloseHandle(handle);
                        handle = IntPtr.Zero;
                        continue;
                    }

                    var mainMod = proc.MainModule;
                    if (mainMod == null)
                    {
                        CloseHandle(handle);
                        handle = IntPtr.Zero;
                        continue;
                    }

                    if (fixedBase != 0)
                    {
                        // Verify the mapped ELF image (e.g. Bloodborne eboot.bin at 0x800000000) is readable
                        byte[] probe = new byte[4];
                        var gc = GCHandle.Alloc(probe, GCHandleType.Pinned);
                        bool ok;
                        try { ok = ReadProcessMemory(handle, (IntPtr)fixedBase, gc.AddrOfPinnedObject(), 4, out var rd) && rd.ToInt64() == 4; }
                        finally { gc.Free(); }
                        if (!ok)
                        {
                            CloseHandle(handle);
                            handle = IntPtr.Zero;
                            continue;
                        }
                    }

                    kept = proc;
                    _process = proc;
                    _handle = handle;
                    handle = IntPtr.Zero;
                    _isFixedBase = fixedBase != 0;
                    BaseAddress = fixedBase != 0 ? fixedBase : mainMod.BaseAddress;
                    ModuleSize = fixedBase != 0 ? fixedSize : mainMod.ModuleMemorySize;
                    AttachedProcessPath = mainMod.FileName;
                    LastAttachAccessDenied = false;
                    _attached = true;
                    return true;
                }
                catch (Exception ex)
                {
                    if (handle != IntPtr.Zero) CloseHandle(handle);
                    if (ex is System.ComponentModel.Win32Exception w32 && w32.NativeErrorCode == 5)
                        LastAttachAccessDenied = true;
                    if (_lastAttachFailPid != proc.Id)
                    {
                        _lastAttachFailPid = proc.Id;
                        App.LogError("MemoryClient.Attach.Exception", new Exception($"PID={proc.Id} Name={proc.ProcessName}: {ex.Message}", ex));
                    }
                }
            }
            return false;
        }
        catch
        {
            Detach();
            return false;
        }
        finally
        {
            foreach (var p in procs)
            {
                if (!ReferenceEquals(p, kept)) p.Dispose();
            }
        }
    }

    public void Detach()
    {
        _attached = false;
        _isFixedBase = false;
        if (_handle != IntPtr.Zero)
        {
            CloseHandle(_handle);
            _handle = IntPtr.Zero;
        }
        _process?.Dispose();
        _process = null;
        BaseAddress = 0;
        ModuleSize = 0;
        AttachedProcessPath = null;
    }

    public bool ReadBytesInto(nint address, byte[] buffer, int count)
    {
        if (!IsAttached || address == 0 || count <= 0 || count > buffer.Length) return false;
        unsafe
        {
            fixed (byte* ptr = buffer)
            {
                return ReadProcessMemory(_handle, address, (IntPtr)ptr, count, out _);
            }
        }
    }

    public byte[] ReadBytes(nint address, int count)
    {
        var buffer = new byte[count];
        ReadBytesInto(address, buffer, count);
        return buffer;
    }

    public bool TryReadBytes(nint address, int count, out byte[] data)
    {
        data = new byte[count];
        if (!ReadBytesInto(address, data, count))
        {
            data = [];
            return false;
        }
        return true;
    }

    public bool TryRead<T>(nint address, out T value) where T : unmanaged
    {
        value = default;
        if (!IsAttached || address == 0) return false;
        T result = default;
        unsafe
        {
            if (!ReadProcessMemory(_handle, address, (IntPtr)(&result), sizeof(T), out _))
                return false;
        }
        value = result;
        return true;
    }

    public T Read<T>(nint address) where T : unmanaged
    {
        if (!IsAttached || address == 0) return default;
        T result = default;
        unsafe
        {
            ReadProcessMemory(_handle, address, (IntPtr)(&result), sizeof(T), out _);
        }
        return result;
    }

    public bool Write<T>(nint address, T value) where T : unmanaged
    {
        if (!IsAttached || address == 0) return false;
        unsafe
        {
            return WriteProcessMemory(_handle, address, (IntPtr)(&value), sizeof(T), out _);
        }
    }

    public bool WriteBytes(nint address, byte[] data, bool protect = false)
    {
        if (!IsAttached || address == 0 || data.Length == 0) return false;
        unsafe
        {
            fixed (byte* ptr = data)
            {
                if (protect)
                {
                    VirtualProtectEx(_handle, address, (UIntPtr)data.Length, PageExecuteReadWrite, out uint oldProtect);
                    bool ok = WriteProcessMemory(_handle, address, (IntPtr)ptr, data.Length, out _);
                    VirtualProtectEx(_handle, address, (UIntPtr)data.Length, oldProtect, out _);
                    return ok;
                }
                return WriteProcessMemory(_handle, address, (IntPtr)ptr, data.Length, out _);
            }
        }
    }

    public nint FollowPointer(nint baseAddress, int off1, bool derefFinal = true)
    {
        nint ptr = Read<nint>(baseAddress);
        if (ptr == 0) return 0;
        ptr += off1;
        return derefFinal ? Read<nint>(ptr) : ptr;
    }

    public nint FollowPointers(nint baseAddress, int off1, int off2, bool derefFinal = true)
    {
        nint ptr = Read<nint>(baseAddress);
        if (ptr == 0) return 0;
        ptr = Read<nint>(ptr + off1);
        if (ptr == 0) return 0;
        ptr += off2;
        return derefFinal ? Read<nint>(ptr) : ptr;
    }

    public nint FollowPointers(nint baseAddress, int off1, int off2, int off3, bool derefFinal = true)
    {
        nint ptr = Read<nint>(baseAddress);
        if (ptr == 0) return 0;
        ptr = Read<nint>(ptr + off1);
        if (ptr == 0) return 0;
        ptr = Read<nint>(ptr + off2);
        if (ptr == 0) return 0;
        ptr += off3;
        return derefFinal ? Read<nint>(ptr) : ptr;
    }

    public nint FollowFromPointer(nint ptr, int off1, bool derefFinal = true)
    {
        if (ptr == 0) return 0;
        ptr += off1;
        return derefFinal ? Read<nint>(ptr) : ptr;
    }

    public nint FollowFromPointer(nint ptr, int off1, int off2, bool derefFinal = true)
    {
        if (ptr == 0) return 0;
        ptr = Read<nint>(ptr + off1);
        if (ptr == 0) return 0;
        ptr += off2;
        return derefFinal ? Read<nint>(ptr) : ptr;
    }

    public nint FollowPointers(nint baseAddress, int[] offsets, bool derefFinal = true)
    {
        nint ptr = Read<nint>(baseAddress);
        if (ptr == 0) return 0;
        return FollowFromPointer(ptr, offsets, derefFinal);
    }

    public nint FollowFromPointer(nint ptr, int[] offsets, bool derefFinal = true)
    {
        if (ptr == 0) return 0;
        for (int i = 0; i < offsets.Length; i++)
        {
            ptr += offsets[i];
            if (i < offsets.Length - 1 || derefFinal)
            {
                ptr = Read<nint>(ptr);
                if (ptr == 0) return 0;
            }
        }
        return ptr;
    }

    public void SetBit(nint address, int bitMask, bool state)
    {
        if (!IsAttached || address == 0) return;
        byte val = Read<byte>(address);
        val = state ? (byte)(val | bitMask) : (byte)(val & ~bitMask);
        Write(address, val);
    }

    public byte[] DumpModule()
    {
        if (!IsAttached || ModuleSize <= 0) return [];
        const int chunkSize = 0x200000; // 2 MB chunks directly into pinned target array
        var data = new byte[ModuleSize];
        var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            IntPtr basePtr = pin.AddrOfPinnedObject();
            for (int offset = 0; offset < ModuleSize; offset += chunkSize)
            {
                int len = Math.Min(chunkSize, ModuleSize - offset);
                ReadProcessMemory(_handle, BaseAddress + offset, basePtr + offset, len, out _);
            }
        }
        finally
        {
            pin.Free();
        }
        return data;
    }

    public nint FindPattern(byte[] moduleBytes, AobPattern pattern)
    {
        var pat = pattern.Bytes;
        var mask = pattern.Mask;
        int patLen = pat.Length;
        if (moduleBytes.Length < patLen || patLen == 0) return 0;

        // Pick the first non-wildcard byte as SIMD anchor for Array.IndexOf
        int anchorIdx = -1;
        for (int i = 0; i < patLen; i++)
        {
            if (mask[i] != '?') { anchorIdx = i; break; }
        }

        int limit = moduleBytes.Length - patLen;
        int pos = 0;

        while (pos <= limit)
        {
            if (anchorIdx >= 0)
            {
                int searchStart = pos + anchorIdx;
                int searchLen = limit - pos + 1;
                int found = Array.IndexOf(moduleBytes, pat[anchorIdx], searchStart, searchLen);
                if (found < 0) return 0;
                pos = found - anchorIdx;
            }

            bool matched = true;
            for (int j = 0; j < patLen; j++)
            {
                if (j != anchorIdx && mask[j] != '?' && moduleBytes[pos + j] != pat[j])
                {
                    matched = false;
                    break;
                }
            }

            if (matched)
            {
                int matchPos = pos + pattern.PatternOffset;
                if (matchPos < 0 || matchPos >= moduleBytes.Length) return 0;

                nint addr = BaseAddress + matchPos;
                if (pattern.Mode == AddressingMode.Relative)
                {
                    int rel = BitConverter.ToInt32(moduleBytes, matchPos + pattern.RelativeOffsetPos);
                    return addr + pattern.InstructionLength + rel;
                }
                return addr;
            }

            pos++;
        }

        return 0;
    }

    public nint AllocateNear(nint nearAddress, int size)
    {
        if (!IsAttached) return 0;
        const uint memCommitReserve = 0x3000;
        long baseAddr = (long)nearAddress & ~0xFFFFL;
        for (long delta = 0x10000; delta < 0x78000000L; delta += 0x10000)
        {
            long hi = baseAddr + delta;
            if (hi > 0x10000)
            {
                var mem = VirtualAllocEx(_handle, (IntPtr)hi, (UIntPtr)size, memCommitReserve, PageExecuteReadWrite);
                if (mem != IntPtr.Zero) return mem;
            }
            long lo = baseAddr - delta;
            if (lo > 0x10000)
            {
                var mem = VirtualAllocEx(_handle, (IntPtr)lo, (UIntPtr)size, memCommitReserve, PageExecuteReadWrite);
                if (mem != IntPtr.Zero) return mem;
            }
        }
        return 0;
    }

    public void FreeMemory(nint address)
    {
        if (!IsAttached || address == 0) return;
        VirtualFreeEx(_handle, address, UIntPtr.Zero, 0x8000);
    }

    public nint Allocate(int size)
    {
        if (!IsAttached) return 0;
        return VirtualAllocEx(_handle, IntPtr.Zero, (UIntPtr)size, 0x3000, PageExecuteReadWrite);
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetExitCodeThread(IntPtr hThread, out uint lpExitCode);

    public bool AllocateAndExecute(byte[] code)
    {
        if (!IsAttached || code.Length == 0) return false;
        nint mem = Allocate(code.Length);
        if (mem == 0) return false;
        bool finished = false;
        try
        {
            if (!WriteBytes(mem, code)) return false;
            IntPtr thread = CreateRemoteThread(_handle, IntPtr.Zero, UIntPtr.Zero, mem, IntPtr.Zero, 0, out _);
            if (thread == IntPtr.Zero) return false;
            uint wait = WaitForSingleObject(thread, 5000);
            CloseHandle(thread);
            finished = wait == 0; // WAIT_OBJECT_0
            return finished;
        }
        finally
        {
            if (finished) FreeMemory(mem);
        }
    }

    public bool InjectDll(string dllPath)
    {
        if (!IsAttached || string.IsNullOrEmpty(dllPath)) return false;
        IntPtr k32 = GetModuleHandle("kernel32.dll");
        if (k32 == IntPtr.Zero) return false;
        IntPtr loadLib = GetProcAddress(k32, "LoadLibraryW");
        if (loadLib == IntPtr.Zero) return false;

        byte[] pathBytes = System.Text.Encoding.Unicode.GetBytes(dllPath + "\0");
        nint remoteMem = Allocate(pathBytes.Length);
        if (remoteMem == 0) return false;
        bool finished = false;
        try
        {
            if (!WriteBytes(remoteMem, pathBytes)) return false;
            IntPtr thread = CreateRemoteThread(_handle, IntPtr.Zero, UIntPtr.Zero, loadLib, remoteMem, 0, out _);
            if (thread == IntPtr.Zero) return false;
            uint wait = WaitForSingleObject(thread, 5000);
            finished = wait == 0; // WAIT_OBJECT_0
            uint exitCode = 0;
            if (finished) GetExitCodeThread(thread, out exitCode);
            CloseHandle(thread);
            return finished && exitCode != 0;
        }
        finally
        {
            if (finished) FreeMemory(remoteMem);
        }
    }

    public void Dispose() => Detach();
}
