using System;
using System.Collections.Generic;
using System.Linq;

namespace CommandVerifier
{
    internal enum ProofKind
    {
        /// <summary>Non-empty, non-stub text.</summary>
        Text,
        /// <summary>Text must contain <see cref="CommandSpec.ExpectContains"/>.</summary>
        Contains,
        /// <summary>At least one attachment, verified server-side by size only.</summary>
        Attachment,
        /// <summary>Attachment whose leading bytes are a PNG signature.</summary>
        PngAttachment,
        /// <summary>Attachment whose leading bytes are a JPEG signature.</summary>
        JpegAttachment,
        /// <summary>Attachment whose leading bytes are a RIFF/WAVE header.</summary>
        WavAttachment,
        /// <summary>Attachment must be a ZIP archive.</summary>
        ZipAttachment,
        /// <summary>!sysinfo fields are cross-checked against the local machine.</summary>
        SysInfo,
        /// <summary>!startup wrote the HKCU Run value.</summary>
        StartupRegistry,
        /// <summary>!volume scalar is read back locally and compared.</summary>
        VolumeScalar,
        /// <summary>!prockill reported no match.</summary>
        NoProcessKilled,
        /// <summary>Sent only for its side effect; the response text is not proof.</summary>
        SideEffectOnly
    }

    internal sealed class CommandSpec
    {
        public string Name;
        public string Payload;
        public int TimeoutMs = 60000;
        public bool AdminOnly;
        public bool Interactive;
        /// <summary>Local file posted with the command as files[0], for the upload-shaped handlers.</summary>
        public string AttachmentPath;
        public ProofKind Proof = ProofKind.Text;
        public string ExpectContains;


        public string Note;

        public string FirstWord
        {
            get
            {
                if (string.IsNullOrEmpty(Payload)) return string.Empty;
                int space = Payload.IndexOf(' ');
                return space < 0 ? Payload : Payload.Substring(0, space);
            }
        }
    }

    internal static class Commands
    {
        /// <summary>
        /// Commands that end the session or the process. Never run in the main pass: the
        /// verifier is talking to the same process the command kills. Each gets its own
        /// invocation via --only.
        /// </summary>
        public static readonly HashSet<string> Terminal = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "!kill", "!exit", "!shutdown", "!restart", "!logoff", "!bluescreen"
        };

        /// <summary>
        /// Commands that take over the input stack (lock the workstation, block the keyboard).
        /// These also run only via --only, because they would interrupt the operator or the pass.
        /// </summary>
        public static readonly HashSet<string> Interactive = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "!lock", "!block", "!unblock"
        };

        /// <summary>
        /// The 137 dispatch cases in Program.cs, in dispatch order. Payloads carry the arguments
        /// the handler needs; fixtures are created by Program before the pass.
        ///
        /// The v1.5.0 additions that only read state run in the main pass. Everything that
        /// changes state, drives the desktop or moves the pointer is marked Interactive so it
        /// runs one at a time through --only; a full pass would otherwise fight itself.
        /// </summary>
        public static List<CommandSpec> All()
        {
            return new List<CommandSpec>
            {
                new CommandSpec { Name = "!grabtokens", Payload = "!grabtokens" },
                new CommandSpec { Name = "!getcams", Payload = "!getcams" },
                new CommandSpec { Name = "!selectcam", Payload = "!selectcam 0" },
                new CommandSpec { Name = "!webcampic", Payload = "!webcampic", Proof = ProofKind.JpegAttachment, TimeoutMs = 90000 },
                new CommandSpec { Name = "!message", Payload = "!message verify {runid}", Proof = ProofKind.Contains, ExpectContains = "verify {runid}" },
                new CommandSpec { Name = "!shell", Payload = "!shell whoami", Proof = ProofKind.Contains, TimeoutMs = 120000, ExpectContains = "{username}" },
                new CommandSpec { Name = "!exec", Payload = "!exec {exeurl}", Proof = ProofKind.Contains, TimeoutMs = 120000, ExpectContains = "Command executed!" },
                new CommandSpec { Name = "!ports", Payload = "!ports 127.0.0.1 445,80,443" },
                new CommandSpec { Name = "!ping", Payload = "!ping 127.0.0.1", Proof = ProofKind.Attachment, TimeoutMs = 60000 },
                new CommandSpec { Name = "!voice", Payload = "!voice verification tone" },
                new CommandSpec { Name = "!admincheck", Payload = "!admincheck", Proof = ProofKind.Contains, ExpectContains = "False" },
                new CommandSpec { Name = "!cd", Payload = "!cd {fixtures}", Proof = ProofKind.SideEffectOnly },
                new CommandSpec { Name = "!dir", Payload = "!dir", Proof = ProofKind.Contains, ExpectContains = "verify.txt" },
                new CommandSpec { Name = "!tail", Payload = "!tail {fixtures}\\verify.txt 5", Proof = ProofKind.Contains, ExpectContains = "{runid}" },
                new CommandSpec { Name = "!txtread", Payload = "!txtread {fixtures}\\verify.txt", Proof = ProofKind.Contains, ExpectContains = "{runid}" },
                new CommandSpec { Name = "!imgread", Payload = "!imgread {fixtures}\\verify.png", Proof = ProofKind.PngAttachment },
                new CommandSpec { Name = "!png", Payload = "!png", Proof = ProofKind.ZipAttachment, TimeoutMs = 120000 },
                new CommandSpec { Name = "!backup", Payload = "!backup {fixtures}", Proof = ProofKind.ZipAttachment, TimeoutMs = 120000 },
                new CommandSpec { Name = "!cleantemp", Payload = "!cleantemp", TimeoutMs = 90000 },
                new CommandSpec { Name = "!dbcheck", Payload = "!dbcheck {fixtures}\\verify.db" },
                new CommandSpec { Name = "!download", Payload = "!download {fixtures}\\verify.txt", Proof = ProofKind.Contains, ExpectContains = "{runid}" },
                new CommandSpec { Name = "!upload", Payload = "!upload {fixtures}\\uploaded.txt", AttachmentPath = "{fixtures}\\verify.png", Proof = ProofKind.SideEffectOnly },
                new CommandSpec { Name = "!uploadlink", Payload = "!uploadlink {fixtures}\\linked.txt {fileurl}", Proof = ProofKind.SideEffectOnly },
                new CommandSpec { Name = "!delete", Payload = "!delete {fixtures}\\todelete.txt", Proof = ProofKind.SideEffectOnly },
                new CommandSpec { Name = "!write", Payload = "!write verifier" },
                new CommandSpec { Name = "!wallpaper", Payload = "!wallpaper", AttachmentPath = "{fixtures}\\verify.png", Proof = ProofKind.SideEffectOnly },
                new CommandSpec { Name = "!clipboard", Payload = "!clipboard", Proof = ProofKind.Contains, ExpectContains = "{runid}" },
                new CommandSpec { Name = "!volume", Payload = "!volume 50", Proof = ProofKind.VolumeScalar },
                new CommandSpec { Name = "!activewin", Payload = "!activewin" },
                new CommandSpec { Name = "!idletime", Payload = "!idletime" },
                new CommandSpec { Name = "!currentdir", Payload = "!currentdir", Proof = ProofKind.Contains, ExpectContains = "{fixtures}" },
                new CommandSpec { Name = "!lock", Payload = "!lock", Interactive = true, Proof = ProofKind.SideEffectOnly, Note = "locks the console; own run" },
                new CommandSpec { Name = "!block", Payload = "!block", Interactive = true, AdminOnly = true },
                new CommandSpec { Name = "!unblock", Payload = "!unblock", Interactive = true, AdminOnly = true },
                new CommandSpec { Name = "!screenshot", Payload = "!screenshot", Proof = ProofKind.PngAttachment, TimeoutMs = 120000 },
                new CommandSpec { Name = "!ghost", Payload = "!ghost start", Proof = ProofKind.SideEffectOnly, TimeoutMs = 15000, Note = "followed by !ghost stop" },
                new CommandSpec { Name = "!frblo", Payload = "!frblo start", Proof = ProofKind.SideEffectOnly, TimeoutMs = 15000, Note = "followed by !frblo stop" },
                new CommandSpec { Name = "!keylog_start", Payload = "!keylog_start" },
                new CommandSpec { Name = "!keylog_dump", Payload = "!keylog_dump" },
                new CommandSpec { Name = "!keylog_stop", Payload = "!keylog_stop" },
                new CommandSpec { Name = "!exit", Payload = "!exit", TimeoutMs = 15000, Interactive = true, Proof = ProofKind.SideEffectOnly, Note = "terminal: own run" },
                new CommandSpec { Name = "!kill", Payload = "!kill {session}", TimeoutMs = 20000, Interactive = true, Proof = ProofKind.SideEffectOnly, Note = "terminal: own run" },
                new CommandSpec { Name = "!uacbypass", Payload = "!uacbypass", AdminOnly = true, Proof = ProofKind.SideEffectOnly },
                new CommandSpec { Name = "!shutdown", Payload = "!shutdown", TimeoutMs = 15000, Interactive = true, Proof = ProofKind.SideEffectOnly, Note = "terminal: own run" },
                new CommandSpec { Name = "!restart", Payload = "!restart", TimeoutMs = 15000, Interactive = true, Proof = ProofKind.SideEffectOnly, Note = "terminal: own run" },
                new CommandSpec { Name = "!logoff", Payload = "!logoff", TimeoutMs = 15000, Interactive = true, Proof = ProofKind.SideEffectOnly, Note = "terminal: own run" },
                new CommandSpec { Name = "!bluescreen", Payload = "!bluescreen", TimeoutMs = 15000, Interactive = true, Proof = ProofKind.SideEffectOnly, Note = "terminal: own run" },
                new CommandSpec { Name = "!datetime", Payload = "!datetime", Proof = ProofKind.Contains, ExpectContains = "{datemonth}" },
                new CommandSpec { Name = "!prockill", Payload = "!prockill notepad.exe", Proof = ProofKind.SideEffectOnly, Note = "verifier starts notepad first" },
                new CommandSpec { Name = "!disabledefender", Payload = "!disabledefender", AdminOnly = true, TimeoutMs = 120000 },
                new CommandSpec { Name = "!disablefirewall", Payload = "!disablefirewall", AdminOnly = true, TimeoutMs = 90000 },
                new CommandSpec { Name = "!audio", Payload = "!audio", AttachmentPath = "{fixtures}\\verify.wav", Proof = ProofKind.SideEffectOnly },
                new CommandSpec { Name = "!critproc", Payload = "!critproc" },
                new CommandSpec { Name = "!uncritproc", Payload = "!uncritproc" },
                new CommandSpec { Name = "!website", Payload = "!website https://example.com" },
                new CommandSpec { Name = "!disabletaskmgr", Payload = "!disabletaskmgr", AdminOnly = true },
                new CommandSpec { Name = "!enabletaskmgr", Payload = "!enabletaskmgr", AdminOnly = true },
                new CommandSpec { Name = "!startup", Payload = "!startup", Proof = ProofKind.StartupRegistry },
                new CommandSpec { Name = "!geolocate", Payload = "!geolocate" },
                new CommandSpec { Name = "!listprocess", Payload = "!listprocess" },
                new CommandSpec { Name = "!sysinfo", Payload = "!sysinfo", Proof = ProofKind.SysInfo },
                new CommandSpec { Name = "!services", Payload = "!services" },
                new CommandSpec { Name = "!disks", Payload = "!disks" },
                new CommandSpec { Name = "!netstat", Payload = "!netstat" },
                new CommandSpec { Name = "!env", Payload = "!env" },
                new CommandSpec { Name = "!wifi", Payload = "!wifi" },
                new CommandSpec { Name = "!battery", Payload = "!battery" },
                new CommandSpec { Name = "!ipconfig", Payload = "!ipconfig" },
                new CommandSpec { Name = "!uptime", Payload = "!uptime" },
                new CommandSpec { Name = "!docker", Payload = "!docker" },
                new CommandSpec { Name = "!password", Payload = "!password" },
                new CommandSpec { Name = "!rootkit", Payload = "!rootkit", AdminOnly = true, TimeoutMs = 90000 },
                new CommandSpec { Name = "!unrootkit", Payload = "!unrootkit", AdminOnly = true, TimeoutMs = 90000 },
                new CommandSpec { Name = "!help", Payload = "!help", Proof = ProofKind.Text },

                // ---------------------------------------------------------------- v1.5.0
                // Read-only: these run in the main pass.
                new CommandSpec { Name = "!whoami", Payload = "!whoami" },
                new CommandSpec { Name = "!installed", Payload = "!installed", TimeoutMs = 90000 },
                new CommandSpec { Name = "!startupstatus", Payload = "!startupstatus" },
                new CommandSpec { Name = "!startuplist", Payload = "!startuplist" },
                new CommandSpec { Name = "!recentfiles", Payload = "!recentfiles" },
                new CommandSpec { Name = "!usb", Payload = "!usb" },
                new CommandSpec { Name = "!browsers", Payload = "!browsers" },
                new CommandSpec { Name = "!search", Payload = "!search verify.txt", TimeoutMs = 90000 },
                new CommandSpec { Name = "!wifilist", Payload = "!wifilist", TimeoutMs = 90000 },
                new CommandSpec { Name = "!wifipasswords", Payload = "!wifipasswords", TimeoutMs = 120000 },
                new CommandSpec { Name = "!arp", Payload = "!arp" },
                new CommandSpec { Name = "!dns", Payload = "!dns" },

                // State-changing or desktop-driving: own run through --only.
                new CommandSpec { Name = "!killall", Payload = "!killall definitely-not-running", Interactive = true },
                new CommandSpec { Name = "!sleep", Payload = "!sleep", Interactive = true, Note = "suspends the host" },
                new CommandSpec { Name = "!rmstartup", Payload = "!rmstartup", Interactive = true, Note = "removes persistence; re-run !startup after" },
                new CommandSpec { Name = "!disablereg", Payload = "!disablereg", Interactive = true },
                new CommandSpec { Name = "!enablereg", Payload = "!enablereg", Interactive = true },
                new CommandSpec { Name = "!open", Payload = "!open {fixtures}\\verify.txt", Interactive = true },
                new CommandSpec { Name = "!rdp", Payload = "!rdp status", Interactive = true },
                new CommandSpec { Name = "!watchdog", Payload = "!watchdog", Interactive = true, Note = "leaves a relaunch process behind" },
                new CommandSpec { Name = "!hideprocess", Payload = "!hideprocess", Interactive = true, AdminOnly = true },
                new CommandSpec { Name = "!cleanlogs", Payload = "!cleanlogs", Interactive = true, AdminOnly = true, TimeoutMs = 120000 },
                new CommandSpec { Name = "!protect", Payload = "!protect", Interactive = true, Note = "locks task manager and regedit; undo with !enabletaskmgr / !enablereg" },
                new CommandSpec { Name = "!copy", Payload = "!copy {fixtures}\\verify.txt {fixtures}\\copied.txt", Interactive = true, Proof = ProofKind.SideEffectOnly },
                new CommandSpec { Name = "!move", Payload = "!move {fixtures}\\tomove.txt {fixtures}\\moved.txt", Interactive = true, Proof = ProofKind.SideEffectOnly },
                new CommandSpec { Name = "!rename", Payload = "!rename {fixtures}\\torename.txt {fixtures}\\renamed.txt", Interactive = true, Proof = ProofKind.SideEffectOnly },
                new CommandSpec { Name = "!mkdir", Payload = "!mkdir {fixtures}\\newdir", Interactive = true, Proof = ProofKind.SideEffectOnly },
                new CommandSpec { Name = "!openfile", Payload = "!openfile {fixtures}\\verify.txt", Interactive = true },
                new CommandSpec { Name = "!hidefile", Payload = "!hidefile {fixtures}\\hide-me.txt", Interactive = true, Proof = ProofKind.SideEffectOnly },
                new CommandSpec { Name = "!unhidefile", Payload = "!unhidefile {fixtures}\\hide-me.txt", Interactive = true, Proof = ProofKind.SideEffectOnly },
                new CommandSpec { Name = "!attrib", Payload = "!attrib +r {fixtures}\\attr-me.txt", Interactive = true, Proof = ProofKind.SideEffectOnly },
                new CommandSpec { Name = "!screenshare", Payload = "!screenshare 3", Interactive = true, Proof = ProofKind.JpegAttachment, TimeoutMs = 120000 },
                new CommandSpec { Name = "!setclipboard", Payload = "!setclipboard verify {runid}", Interactive = true, Proof = ProofKind.SideEffectOnly },
                new CommandSpec { Name = "!clipboardmon", Payload = "!clipboardmon 5", Interactive = true, TimeoutMs = 90000 },
                new CommandSpec { Name = "!record", Payload = "!record 3", Interactive = true, Proof = ProofKind.WavAttachment, TimeoutMs = 90000 },
                new CommandSpec { Name = "!fakeerror", Payload = "!fakeerror verifier", Interactive = true, Note = "modal box blocks the desktop until dismissed" },
                new CommandSpec { Name = "!popup", Payload = "!popup 2 verifier", Interactive = true },
                new CommandSpec { Name = "!volumeup", Payload = "!volumeup", Interactive = true, Proof = ProofKind.SideEffectOnly },
                new CommandSpec { Name = "!volumedown", Payload = "!volumedown", Interactive = true, Proof = ProofKind.SideEffectOnly },
                new CommandSpec { Name = "!mute", Payload = "!mute", Interactive = true, Proof = ProofKind.SideEffectOnly },
                new CommandSpec { Name = "!monitors_off", Payload = "!monitors_off", Interactive = true, Note = "blanks the display; wake it before the next run" },
                new CommandSpec { Name = "!showimage", Payload = "!showimage {imageurl}", Interactive = true },
                new CommandSpec { Name = "!jumpscare", Payload = "!jumpscare", Interactive = true, Note = "full-screen window for three seconds" },
                new CommandSpec { Name = "!rickroll", Payload = "!rickroll", Interactive = true },
                new CommandSpec { Name = "!minimiseall", Payload = "!minimiseall", Interactive = true },
                new CommandSpec { Name = "!desktoptext", Payload = "!desktoptext verifier", Interactive = true, Note = "overlay clears itself after ten seconds" },
                new CommandSpec { Name = "!shake", Payload = "!shake", Interactive = true },
                new CommandSpec { Name = "!spamkeys", Payload = "!spamkeys", Interactive = true, Note = "types into whatever holds focus" },
                new CommandSpec { Name = "!blackscreen", Payload = "!blackscreen", Interactive = true, Note = "five second overlay" },
                new CommandSpec { Name = "!msgspam", Payload = "!msgspam 2 verifier", Interactive = true },
                new CommandSpec { Name = "!blocksite", Payload = "!blocksite verify.invalid", Interactive = true, AdminOnly = true },
                new CommandSpec { Name = "!unblocksite", Payload = "!unblocksite verify.invalid", Interactive = true, AdminOnly = true },
                new CommandSpec { Name = "!hidetaskbar", Payload = "!hidetaskbar", Interactive = true },
                new CommandSpec { Name = "!showtaskbar", Payload = "!showtaskbar", Interactive = true },
                new CommandSpec { Name = "!hidedesktop", Payload = "!hidedesktop", Interactive = true },
                new CommandSpec { Name = "!showdesktop", Payload = "!showdesktop", Interactive = true },
                new CommandSpec { Name = "!swap_mouse", Payload = "!swap_mouse", Interactive = true },
                new CommandSpec { Name = "!unswap_mouse", Payload = "!unswap_mouse", Interactive = true },
                new CommandSpec { Name = "!cdrom", Payload = "!cdrom open", Interactive = true, Note = "needs a physical drive" },
                new CommandSpec { Name = "!beep", Payload = "!beep", Interactive = true },
                new CommandSpec { Name = "!cursor", Payload = "!cursor hide", Interactive = true },
                new CommandSpec { Name = "!freeze", Payload = "!freeze 2", Interactive = true, AdminOnly = true, Note = "blocks input for two seconds" },
                new CommandSpec { Name = "!invert", Payload = "!invert", Interactive = true, Note = "run twice to restore" }
            };
        }

        public static CommandSpec Find(string name)
        {
            return All().FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
        }
    }
}
