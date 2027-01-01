using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using FromCam.Memory;
using Microsoft.Win32;

namespace FromCam.Core;

public static class GameLauncher
{
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint TokenDuplicate = 0x0002;
    private const uint TokenQuery = 0x0008;
    private const uint TokenAssignPrimary = 0x0001;
    private const uint TokenAdjustDefault = 0x0080;
    private const uint TokenAdjustSessionId = 0x0100;
    private const uint MaximumAllowed = 0x02000000;
    private const uint CreateUnicodeEnvironment = 0x00000400;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Cb;
        public string? Reserved;
        public string? Desktop;
        public string? Title;
        public int X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
        public short ShowWindow, CbReserved2;
        public IntPtr LpReserved2, StdInput, StdOutput, StdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr Process;
        public IntPtr Thread;
        public int ProcessId;
        public int ThreadId;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr h);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr proc, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool DuplicateTokenEx(IntPtr existing, uint desiredAccess, IntPtr attr, int impersonationLevel, int tokenType, out IntPtr newToken);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessWithTokenW(IntPtr token, uint logonFlags, string? appName, string? cmdLine, uint creationFlags, IntPtr env, string? curDir, ref StartupInfo si, out ProcessInformation pi);

    /// <summary>
    /// Launches a game at Medium Integrity Level (via explorer.exe's shell token) so non-elevated
    /// overlays (Steam Overlay, NVIDIA App, MSI Afterburner / RTSS) can inject and hook normally.
    /// </summary>
    private static bool TryStartUnelevated(string exePath, string workingDir, Dictionary<string, string>? extraEnv = null)
    {
        IntPtr shellProc = IntPtr.Zero;
        IntPtr shellToken = IntPtr.Zero;
        IntPtr primaryToken = IntPtr.Zero;
        IntPtr envPtr = IntPtr.Zero;
        try
        {
            IntPtr shellWnd = GetShellWindow();
            if (shellWnd == IntPtr.Zero) return false;
            GetWindowThreadProcessId(shellWnd, out uint shellPid);
            if (shellPid == 0) return false;

            shellProc = OpenProcess(ProcessQueryLimitedInformation, false, shellPid);
            if (shellProc == IntPtr.Zero) return false;

            if (!OpenProcessToken(shellProc, TokenDuplicate | TokenQuery, out shellToken))
                return false;

            uint dupAccess = TokenQuery | TokenDuplicate | TokenAssignPrimary | TokenAdjustDefault | TokenAdjustSessionId;
            if (!DuplicateTokenEx(shellToken, dupAccess, IntPtr.Zero, 2 /*SecurityImpersonation*/, 1 /*TokenPrimary*/, out primaryToken))
            {
                if (!DuplicateTokenEx(shellToken, MaximumAllowed, IntPtr.Zero, 2, 1, out primaryToken))
                    return false;
            }

            if (extraEnv != null && extraEnv.Count > 0)
            {
                var merged = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (System.Collections.DictionaryEntry de in Environment.GetEnvironmentVariables())
                {
                    if (de.Key is string k && de.Value is string v) merged[k] = v;
                }
                foreach (var kv in extraEnv) merged[kv.Key] = kv.Value;

                var sb = new StringBuilder();
                foreach (var kv in merged)
                {
                    sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\0');
                }
                sb.Append('\0');
                byte[] envBytes = Encoding.Unicode.GetBytes(sb.ToString());
                envPtr = Marshal.AllocHGlobal(envBytes.Length);
                Marshal.Copy(envBytes, 0, envPtr, envBytes.Length);
            }

            var si = new StartupInfo { Cb = Marshal.SizeOf<StartupInfo>() };
            string cmdLine = $"\"{exePath}\"";
            uint flags = envPtr != IntPtr.Zero ? CreateUnicodeEnvironment : 0u;
            if (!CreateProcessWithTokenW(primaryToken, 0, exePath, cmdLine, flags, envPtr, workingDir, ref si, out var pi))
                return false;

            if (pi.Thread != IntPtr.Zero) CloseHandle(pi.Thread);
            if (pi.Process != IntPtr.Zero) CloseHandle(pi.Process);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (envPtr != IntPtr.Zero) Marshal.FreeHGlobal(envPtr);
            if (primaryToken != IntPtr.Zero) CloseHandle(primaryToken);
            if (shellToken != IntPtr.Zero) CloseHandle(shellToken);
            if (shellProc != IntPtr.Zero) CloseHandle(shellProc);
        }
    }

    public static (bool Success, string Message) LaunchOffline(GameProfile profile)
    {
        try
        {
            if (profile.IsBbPortEngine)
                return LaunchBloodborne(openLauncherOnly: false);

            if (profile.IsDesPortEngine)
                return LaunchDemonsSouls(openLauncherOnly: false);

            if (profile.Id == "dsr" || profile.Id == "ds2_sotfs")
            {
                // DSR and DS2: SotFS have no EAC; launching via Steam avoids SteamStub / modded-DLL immediate exits.
                Process.Start(new ProcessStartInfo
                {
                    FileName = $"steam://rungameid/{profile.SteamAppId}",
                    UseShellExecute = true
                });
                return (true, $"Launching {profile.DisplayName} via Steam...");
            }

            var exePath = FindSteamExePath(profile.SteamRelativeExePath);
            if (string.IsNullOrEmpty(exePath))
                return (false, $"Could not find {profile.DisplayName} in Steam libraries.\nExpected: {profile.SteamRelativeExePath}");

            // Launch game executable directly with SteamAppId set (offline mode, bypasses start_protected_game.exe / EAC).
            // Start unelevated (Medium IL) so Steam Overlay, NVIDIA App, and Afterburner/RTSS work normally.
            string workDir = Path.GetDirectoryName(exePath)!;
            var env = new Dictionary<string, string>
            {
                ["SteamAppId"] = profile.SteamAppId,
                ["SteamGameId"] = profile.SteamAppId
            };
            if (!TryStartUnelevated(exePath!, workDir, env))
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    WorkingDirectory = workDir,
                    UseShellExecute = false
                };
                psi.Environment["SteamAppId"] = profile.SteamAppId;
                psi.Environment["SteamGameId"] = profile.SteamAppId;
                Process.Start(psi);
            }
            return (true, profile.Id == GameProfile.Sekiro.Id
                ? $"Launching {profile.DisplayName}..."
                : $"Launching {profile.DisplayName} (offline)...");
        }
        catch (Exception ex)
        {
            return (false, $"Launch failed: {ex.Message}");
        }
    }

    public static string? ResolveBloodborneDir()
    {
        string saved = AppConfig.Current.BloodborneLauncherDir;
        if (!string.IsNullOrWhiteSpace(saved) && Directory.Exists(saved) &&
            (File.Exists(Path.Combine(saved, "Play Bloodborne.exe")) || File.Exists(Path.Combine(saved, "Bloodborne.exe"))))
            return saved;

        // Auto-detect from running bb-probe.exe or Bloodborne.exe
        foreach (var procName in new[] { "bb-probe", "bb-probe-seamless", "Bloodborne" })
        {
            foreach (var p in Process.GetProcessesByName(procName))
            {
                try
                {
                    string? exe = p.MainModule?.FileName;
                    if (string.IsNullOrEmpty(exe)) continue;
                    string? dir = Path.GetDirectoryName(exe);
                    if (dir != null && dir.EndsWith(@"\bin", StringComparison.OrdinalIgnoreCase))
                        dir = Path.GetDirectoryName(dir);
                    if (!string.IsNullOrEmpty(dir) &&
                        (File.Exists(Path.Combine(dir, "Play Bloodborne.exe")) || File.Exists(Path.Combine(dir, "Bloodborne.exe"))))
                    {
                        AppConfig.Current.BloodborneLauncherDir = dir!;
                        AppConfig.Current.Save();
                        return dir;
                    }
                }
                catch { }
                finally { p.Dispose(); }
            }
        }

        const string defaultDir = @"C:\Bloodborne\bbport-windows";
        if (Directory.Exists(defaultDir) &&
            (File.Exists(Path.Combine(defaultDir, "Play Bloodborne.exe")) || File.Exists(Path.Combine(defaultDir, "Bloodborne.exe"))))
            return defaultDir;

        return null;
    }

    public static (bool Success, string Message) LaunchBloodborne(bool openLauncherOnly)
    {
        try
        {
            string? dir = ResolveBloodborneDir();
            if (string.IsNullOrEmpty(dir))
            {
                return (false, Loc.IsRu
                    ? "Не указана папка лаунчера SuperMedo (bbport-windows).\nНажмите кнопку с папкой рядом и выберите папку с Bloodborne.exe."
                    : Loc.IsUk
                        ? "Не вказано папку лаунчера SuperMedo (bbport-windows).\nНатисніть кнопку з папкою поруч і виберіть папку з Bloodborne.exe."
                        : "SuperMedo launcher folder (bbport-windows) is not set.\nClick the folder button next to Launch and select the folder containing Bloodborne.exe.");
            }

            string targetExe = openLauncherOnly
                ? Path.Combine(dir, "Bloodborne.exe")
                : (File.Exists(Path.Combine(dir, "Play Bloodborne.exe"))
                    ? Path.Combine(dir, "Play Bloodborne.exe")
                    : Path.Combine(dir, "Bloodborne.exe"));

            if (!File.Exists(targetExe))
                return (false, $"File not found: {targetExe}");

            if (!TryStartUnelevated(targetExe, dir!))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = targetExe,
                    WorkingDirectory = dir,
                    UseShellExecute = true
                });
            }

            return (true, openLauncherOnly ? "Opening SuperMedo Launcher..." : "Launching Bloodborne...");
        }
        catch (Exception ex)
        {
            return (false, $"Launch failed: {ex.Message}");
        }
    }

    public static string? ResolveDemonsSoulsDir()
    {
        string saved = AppConfig.Current.DemonsSoulsLauncherDir;
        if (!string.IsNullOrWhiteSpace(saved) && Directory.Exists(saved) &&
            (File.Exists(Path.Combine(saved, "regaliant.exe")) || File.Exists(Path.Combine(saved, "regaliant-launcher.exe"))))
            return saved;

        foreach (var procName in new[] { "regaliant", "regaliant-launcher" })
        {
            foreach (var p in Process.GetProcessesByName(procName))
            {
                try
                {
                    string? exe = p.MainModule?.FileName;
                    if (string.IsNullOrEmpty(exe)) continue;
                    string? dir = Path.GetDirectoryName(exe);
                    if (!string.IsNullOrEmpty(dir) &&
                        (File.Exists(Path.Combine(dir, "regaliant.exe")) || File.Exists(Path.Combine(dir, "regaliant-launcher.exe"))))
                    {
                        AppConfig.Current.DemonsSoulsLauncherDir = dir!;
                        AppConfig.Current.Save();
                        return dir;
                    }
                }
                catch { }
                finally { p.Dispose(); }
            }
        }

        const string defaultDir = @"C:\DeS REMAKE";
        if (Directory.Exists(defaultDir) &&
            (File.Exists(Path.Combine(defaultDir, "regaliant.exe")) || File.Exists(Path.Combine(defaultDir, "regaliant-launcher.exe"))))
            return defaultDir;

        return null;
    }

    public static (bool Success, string Message) LaunchDemonsSouls(bool openLauncherOnly)
    {
        try
        {
            string? dir = ResolveDemonsSoulsDir();
            if (string.IsNullOrEmpty(dir))
            {
                return (false, Loc.IsRu
                    ? "Не указана папка Regaliant (Demon's Souls).\nНажмите кнопку «Папка» и выберите папку с regaliant.exe."
                    : Loc.IsUk
                        ? "Не вказано папку Regaliant (Demon's Souls).\nНатисніть кнопку «Папка» та оберіть папку з regaliant.exe."
                        : "Regaliant (Demon's Souls) folder is not set.\nClick 'Folder' and select the folder containing regaliant.exe.");
            }

            string targetExe = openLauncherOnly
                ? Path.Combine(dir, "regaliant-launcher.exe")
                : (File.Exists(Path.Combine(dir, "regaliant.exe"))
                    ? Path.Combine(dir, "regaliant.exe")
                    : Path.Combine(dir, "regaliant-launcher.exe"));

            if (!File.Exists(targetExe))
                return (false, $"File not found: {targetExe}");

            if (!TryStartUnelevated(targetExe, dir!))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = targetExe,
                    WorkingDirectory = dir,
                    UseShellExecute = true
                });
            }

            return (true, openLauncherOnly ? "Opening Regaliant Launcher..." : "Launching Demon's Souls...");
        }
        catch (Exception ex)
        {
            return (false, $"Launch failed: {ex.Message}");
        }
    }

    public static string? FindSteamExePath(string relativeExePath)
    {
        string? steamPath =
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string
            ?? Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;

        if (string.IsNullOrEmpty(steamPath))
            return null;

        steamPath = steamPath!.Replace('/', '\\');
        var libraryPaths = new List<string> { steamPath };

        string vdfPath = Path.Combine(steamPath, @"steamapps\libraryfolders.vdf");
        if (File.Exists(vdfPath))
        {
            var regex = new Regex(@"""path""\s*""(.+?)""");
            foreach (var line in File.ReadLines(vdfPath))
            {
                var match = regex.Match(line);
                if (match.Success)
                    libraryPaths.Add(match.Groups[1].Value.Replace(@"\\", @"\"));
            }
        }

        foreach (var root in libraryPaths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string fullPath = Path.Combine(root, relativeExePath);
            if (File.Exists(fullPath))
                return fullPath;
        }

        return null;
    }
}
