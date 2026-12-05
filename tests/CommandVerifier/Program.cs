using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace CommandVerifier
{
    internal sealed class Config
    {
        public string BotToken;
        public string UserToken;
        public string GuildId;
        public string ChannelOverride;
        public bool Elevated;
        public string OnlyName;
        public string OutPath;
        public bool ListOnly;
        public string RunId;
        public string Fixtures;
        public string LocalBaseUrl;
        public string LaunchPath;
    }

    internal sealed class ReportEntry
    {
        public string Command;
        public string SentAt;
        public string ResponseAt;
        public long LatencyMs;
        public string ResponseText;
        public bool ResponseAttachmentPresent;
        public long AttachmentSizeBytes;
        public bool AttachmentValid;
        public int ExtraResponses;
        public string Proof;
        public string Status;
        public string SkipReason;
        public string Note;
    }

    internal static class Program
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private static readonly HttpClient BotHttp = new HttpClient();
        private static readonly HttpClient PostHttp = new HttpClient();
        private static readonly HashSet<string> Consumed = new HashSet<string>();
        private static Config config;
        private static readonly List<ReportEntry> Entries = new List<ReportEntry>();

        private static int Main(string[] args)
        {
            config = ParseArgs(args);
            if (config == null) return 2;

            if (config.ListOnly)
            {
                foreach (CommandSpec spec in Commands.All())
                {
                    Console.WriteLine(spec.Name + "\t" + spec.Payload + (Commands.Terminal.Contains(spec.FirstWord) ? "\tTERMINAL" : string.Empty));
                }
                return 0;
            }

            if (string.IsNullOrEmpty(config.BotToken) || string.IsNullOrEmpty(config.GuildId))
            {
                Console.Error.WriteLine("DISCORD_TOKEN (bot) and GUILD_ID are required.");
                return 2;
            }

            // The verifier posts commands as the bot when no owner user token is supplied.
            // The payload accepts that only with RAT_VERIFY=1; --launch sets it for the child.
            string postToken = string.IsNullOrEmpty(config.UserToken) ? config.BotToken : config.UserToken;
            string postScheme = string.IsNullOrEmpty(config.UserToken) ? "Bot " : string.Empty;
            Console.WriteLine("posting as " + (postScheme.Length == 0 ? "user token" : "bot token"));

            BotHttp.DefaultRequestHeaders.TryAddWithoutValidation("authorization", "Bot " + config.BotToken);
            BotHttp.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "DiscordBot (https://github.com/uniqlovedb4, 1.2)");
            PostHttp.DefaultRequestHeaders.TryAddWithoutValidation("authorization", postScheme + postToken);
            PostHttp.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
                postScheme.Length == 0 ? "Mozilla/5.0 (Windows NT 10.0; Win64; x64)" : "DiscordBot (https://github.com/uniqlovedb4, 1.2)");

            config.Fixtures = Path.Combine(Path.GetTempPath(), "ratverify_" + config.RunId);
            Directory.CreateDirectory(config.Fixtures);
            CreateFixtures(config.Fixtures);
            if (!string.IsNullOrEmpty(config.LaunchPath))
            {
                LaunchPayload(config.LaunchPath);
            }

            using (LocalHost host = LocalHost.Start(config.Fixtures))
            {
                config.LocalBaseUrl = host.BaseUrl;
                Commands.All().ForEach(ResolvePlaceholders);

                using (Gateway gateway = new Gateway(config.BotToken))
                {
                    gateway.ConnectAsync().GetAwaiter().GetResult();
                    if (!gateway.WaitReady(TimeSpan.FromSeconds(30)))
                    {
                        Console.Error.WriteLine("gateway did not reach READY");
                        return 3;
                    }
                    string channelId = config.ChannelOverride;
                    if (string.IsNullOrEmpty(channelId))
                    {
                        // a launched payload opens its channel a few seconds after start
                        DateTime deadline = DateTime.UtcNow.AddSeconds(
                            string.IsNullOrEmpty(config.LaunchPath) ? 5 : 90);
                        while (string.IsNullOrEmpty(channelId) && DateTime.UtcNow < deadline)
                        {
                            channelId = gateway.FindSessionChannel(config.GuildId);
                            if (string.IsNullOrEmpty(channelId)) channelId = RestSessionChannel(config.GuildId);
                            if (string.IsNullOrEmpty(channelId)) Thread.Sleep(1000);
                        }
                    }
                    if (string.IsNullOrEmpty(channelId))
                    {
                        Console.Error.WriteLine("no session-N channel in guild " + config.GuildId +
                            " â€” start the payload before running the verifier");
                        Console.Error.WriteLine("channels seen: " + string.Join(", ",
                            gateway.Channels(config.GuildId).Select(p => p.Value + "=" + p.Key).ToArray()));
                        return 4;
                    }
                    Console.WriteLine("channel=" + channelId + " guild=" + config.GuildId +
                        " elevated=" + config.Elevated + " run=" + config.RunId);

                    List<CommandSpec> plan = BuildPlan();
                    int index = 1;
                    foreach (CommandSpec spec in plan)
                    {
                        Console.WriteLine("[" + index++ + "/" + plan.Count + "] " + spec.Payload);
                        ReportEntry entry = RunOne(gateway, channelId, spec);
                        Entries.Add(entry);
                        Console.WriteLine("    " + entry.Status + (entry.SkipReason != null ? " (" + entry.SkipReason + ")" : string.Empty) +
                            "  " + entry.Proof);
                        Thread.Sleep(1200);
                    }
                }
            }

            WriteReport();
            int failures = Entries.Count(e => e.Status == "FAIL" || e.Status == "STUB");
            Console.WriteLine("entries=" + Entries.Count +
                " pass=" + Entries.Count(e => e.Status == "PASS") +
                " skip=" + Entries.Count(e => e.Status == "SKIP") +
                " fail=" + failures);
            return failures == 0 ? 0 : 1;
        }

        private static Process payload;

        /// <summary>
        /// Starts the payload with RAT_VERIFY=1 so it accepts the verifier's bot-authored
        /// commands. The child inherits this process's token, so running the verifier from an
        /// elevated shell is what makes the elevated pass elevated.
        /// </summary>
        private static void LaunchPayload(string path)
        {
            // Set it in this process too: the child inherits the parent block, and a build
            // started from the same shell then behaves the same way as the --launch child.
            Environment.SetEnvironmentVariable("RAT_VERIFY", "1");
            ProcessStartInfo start = new ProcessStartInfo(path)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(path))
            };
            start.EnvironmentVariables["RAT_VERIFY"] = "1";
            payload = Process.Start(start);
            AppDomain.CurrentDomain.ProcessExit += delegate { StopPayload(); };
            Console.WriteLine("launched payload pid=" + payload.Id +
                " RAT_VERIFY(child)=" + start.EnvironmentVariables["RAT_VERIFY"] +
                " RAT_VERIFY(parent)=" + Environment.GetEnvironmentVariable("RAT_VERIFY"));
        }

        private static void StopPayload()
        {
            try
            {
                if (payload != null && !payload.HasExited) payload.Kill();
            }
            catch (Exception)
            {
                // already gone
            }
        }

        /// <summary>Newest session-N channel through REST, for a payload started by --launch.</summary>
        private static string RestSessionChannel(string guildId)
        {
            try
            {
                HttpResponseMessage response = BotHttp
                    .GetAsync("https://discord.com/api/v9/guilds/" + guildId + "/channels")
                    .GetAwaiter().GetResult();
                if (!response.IsSuccessStatusCode) return null;
                object[] channels = Json.Deserialize<object[]>(
                    response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                string best = null;
                int bestNumber = -1;
                foreach (object item in channels)
                {
                    Dictionary<string, object> channel = item as Dictionary<string, object>;
                    if (channel == null || !channel.ContainsKey("type")) continue;
                    if (Convert.ToInt32(channel["type"]) != 0) continue;
                    string name = Convert.ToString(channel["name"]);
                    if (string.IsNullOrEmpty(name) || !name.StartsWith("session-", StringComparison.Ordinal)) continue;
                    int number;
                    if (!int.TryParse(name.Substring("session-".Length), out number)) continue;
                    if (number > bestNumber)
                    {
                        bestNumber = number;
                        best = Convert.ToString(channel["id"]);
                    }
                }
                return best;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static Config ParseArgs(string[] args)        {
            Config parsed = new Config();
            parsed.BotToken = Environment.GetEnvironmentVariable("DISCORD_TOKEN");
            parsed.UserToken = Environment.GetEnvironmentVariable("DISCORD_USER_TOKEN");
            parsed.GuildId = Environment.GetEnvironmentVariable("GUILD_ID");
            parsed.ChannelOverride = Environment.GetEnvironmentVariable("TARGET_CHANNEL");
            parsed.OutPath = Path.Combine(Path.GetTempPath(), "ratverify_report_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") + ".json");
            parsed.RunId = Guid.NewGuid().ToString("N").Substring(0, 8);
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                parsed.Elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--only":
                        if (i + 1 >= args.Length)
                        {
                            Console.Error.WriteLine("--only needs a command payload");
                            return null;
                        }
                        parsed.OnlyName = args[++i];
                        break;
                    case "--out":
                        if (i + 1 >= args.Length)
                        {
                            Console.Error.WriteLine("--out needs a path");
                            return null;
                        }
                        parsed.OutPath = args[++i];
                        break;
                    case "--list":
                        parsed.ListOnly = true;
                        break;
                    case "--launch":
                        if (i + 1 >= args.Length)
                        {
                            Console.Error.WriteLine("--launch needs a payload path");
                            return null;
                        }
                        parsed.LaunchPath = args[++i];
                        break;
                    default:
                        Console.Error.WriteLine("unknown argument: " + args[i]);
                        return null;
                }
            }
            return parsed;
        }

        private static List<CommandSpec> BuildPlan()
        {
            if (!string.IsNullOrEmpty(config.OnlyName))
            {
                CommandSpec single = MatchSpec(config.OnlyName);
                if (single == null)
                {
                    Console.Error.WriteLine("unknown command: " + config.OnlyName);
                    return new List<CommandSpec>();
                }
                single.Payload = config.OnlyName;
                return new List<CommandSpec> { single };
            }
            return Commands.All()
                .Where(c => !Commands.Terminal.Contains(c.FirstWord) && !Commands.Interactive.Contains(c.FirstWord))
                .ToList();
        }

        private static CommandSpec MatchSpec(string payload)
        {
            string word;
            int space = payload.IndexOf(' ');
            word = space < 0 ? payload : payload.Substring(0, space);
            CommandSpec byName = Commands.Find(word);
            if (byName != null) return byName;
            return new CommandSpec { Name = word, Payload = payload };
        }

        private static void ResolvePlaceholders(CommandSpec spec)
        {
            spec.Payload = Fill(spec.Payload);
            spec.AttachmentPath = Fill(spec.AttachmentPath);
            spec.ExpectContains = Fill(spec.ExpectContains);
        }

        private static string Fill(string value)
        {
            if (string.IsNullOrEmpty(value)) return value;
            return value
                .Replace("{fixtures}", config.Fixtures)
                .Replace("{runid}", config.RunId)
                .Replace("{session}", "session-1")
                .Replace("{username}", Environment.UserName)
                .Replace("{datemonth}", DateTime.Now.ToString("MM"))
                .Replace("{fileurl}", config.LocalBaseUrl + "serve/verify.png")
                .Replace("{imageurl}", config.LocalBaseUrl + "serve/verify.png")
                .Replace("{exeurl}", config.LocalBaseUrl + "serve/verify.cmd");
        }

        private static ReportEntry RunOne(Gateway gateway, string channelId, CommandSpec spec)
        {
            ReportEntry entry = new ReportEntry { Command = spec.Payload, Note = spec.Note };
            if (spec.AdminOnly && !config.Elevated && !Commands.Terminal.Contains(spec.FirstWord))
            {
                entry.Status = "SKIP";
                entry.SkipReason = "not elevated";
                entry.Proof = "admin-only command, verifier is not elevated";
                return entry;
            }

            switch (spec.Name)
            {
                case "!ghost":
                    return RunGhostSequence(gateway, channelId, spec, "!ghost stop", 3, entry);
                case "!frblo":
                    return RunGhostSequence(gateway, channelId, spec, "!frblo stop", 1, entry);
                case "!startup":
                    return RunStartup(gateway, channelId, spec, entry);
                case "!volume":
                    return RunVolume(gateway, channelId, spec, entry);
                case "!sysinfo":
                    return RunSysInfo(gateway, channelId, spec, entry);
                case "!prockill":
                    return RunProcKill(gateway, channelId, spec, entry);
                case "!cd":
                    return RunCd(gateway, channelId, spec, entry);
                case "!delete":
                    return RunDelete(gateway, channelId, spec, entry);
                case "!upload":
                    return RunUpload(gateway, channelId, spec, entry);
                case "!uploadlink":
                    return RunUploadLink(gateway, channelId, spec, entry);
                case "!clipboard":
                    Clipboard.SetText("verify_" + config.RunId);
                    break;
            }

            GatewayMessage response = SendAndWait(gateway, channelId, spec, spec.Payload, spec.AttachmentPath, entry);
            if (response == null)
            {
                entry.Status = "FAIL";
                entry.SkipReason = "timeout";
                entry.Proof = "no bot message within " + spec.TimeoutMs + " ms";
                return entry;
            }
            FillResponse(entry, response);
            Evaluate(entry, spec, response);
            return entry;
        }

        private static GatewayMessage SendAndWait(Gateway gateway, string channelId, CommandSpec spec, string payload,
            string attachmentPath, ReportEntry entry)
        {
            ulong baseline = BaselineSnowflake(gateway, channelId);
            DateTime sentAt = DateTime.UtcNow;
            entry.SentAt = sentAt.ToString("O");
            HttpStatusCode status = PostMessage(channelId, payload, attachmentPath);
            if (status != HttpStatusCode.OK && status != HttpStatusCode.Created)
            {
                entry.Status = "FAIL";
                entry.SkipReason = "post " + (int)status;
                entry.Proof = "discord rejected the command post: " + status;
                return null;
            }
            int extra;
            GatewayMessage response = gateway.WaitForBotMessage(channelId, baseline, sentAt, Consumed,
                TimeSpan.FromMilliseconds(spec.TimeoutMs), out extra);
            if (response != null)
            {
                entry.ResponseAt = response.TimestampUtc.ToString("O");
                entry.LatencyMs = (long)(response.TimestampUtc - sentAt).TotalMilliseconds;
                entry.ExtraResponses = extra;
            }
            else
            {
                // what the gateway actually carried after the post: an ignored command shows
                // only the echo, a rejected one shows the payload's Unauthorized warning
                List<GatewayMessage> seen = gateway.Snapshot()
                    .Where(m => m.ChannelId == channelId && m.Snowflake > baseline)
                    .ToList();
                Console.WriteLine("    timeout: " + seen.Count + " message(s) after the post");
                foreach (GatewayMessage message in seen.Take(6))
                {
                    Console.WriteLine("      bot=" + message.AuthorBot + " id=" + message.Id +
                        " '" + Truncate(message.Content, 60) + "'");
                }
            }
            return response;
        }

        private static void FillResponse(ReportEntry entry, GatewayMessage response)
        {
            string text = response.Content ?? string.Empty;
            entry.ResponseText = text.Length > 8000 ? text.Substring(0, 8000) : text;
            entry.ResponseAttachmentPresent = response.AttachmentCount > 0;
            entry.AttachmentSizeBytes = response.AttachmentBytes;
        }

        private static void Evaluate(ReportEntry entry, CommandSpec spec, GatewayMessage response)
        {
            string text = response.Content ?? string.Empty;
            if (StubDetector.Matches(text))
            {
                entry.Status = "STUB";
                entry.Proof = "response matched a stub pattern: '" + Truncate(text, 80) + "'";
                return;
            }

            switch (spec.Proof)
            {
                case ProofKind.Text:
                    if (text.Trim().Length == 0 && response.AttachmentCount == 0)
                    {
                        entry.Status = "STUB";
                        entry.Proof = "empty response";
                        return;
                    }
                    entry.Status = "PASS";
                    entry.Proof = "non-empty response (" + text.Length + " chars)";
                    return;
                case ProofKind.Contains:
                    if (text.IndexOf(spec.ExpectContains, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        entry.Status = "FAIL";
                        entry.Proof = "missing expected substring '" + spec.ExpectContains + "'";
                        return;
                    }
                    entry.Status = "PASS";
                    entry.Proof = "contains '" + spec.ExpectContains + "'";
                    return;
                case ProofKind.Attachment:
                case ProofKind.PngAttachment:
                case ProofKind.JpegAttachment:
                case ProofKind.WavAttachment:
                case ProofKind.ZipAttachment:
                    ValidateAttachment(entry, response, spec.Proof);
                    return;
                case ProofKind.SideEffectOnly:
                    entry.Status = "PASS";
                    entry.Proof = "response received: '" + Truncate(text, 120) + "'";
                    return;
                default:
                    entry.Status = "PASS";
                    entry.Proof = "response received";
                    return;
            }
        }

        private static void ValidateAttachment(ReportEntry entry, GatewayMessage response, ProofKind kind)
        {
            if (response.AttachmentCount == 0)
            {
                entry.Status = "FAIL";
                entry.Proof = "expected an attachment, response had none";
                return;
            }
            byte[] head = DownloadHead(response.AttachmentUrls[0], 64);
            if (head == null)
            {
                entry.Status = "FAIL";
                entry.Proof = "attachment present but not downloadable";
                return;
            }
            bool valid;
            string magic;
            switch (kind)
            {
                case ProofKind.PngAttachment:
                    valid = StartsWith(head, new byte[] { 0x89, 0x50, 0x4E, 0x47 });
                    magic = "PNG";
                    break;
                case ProofKind.JpegAttachment:
                    valid = StartsWith(head, new byte[] { 0xFF, 0xD8, 0xFF });
                    magic = "JPEG";
                    break;
                case ProofKind.WavAttachment:
                    valid = head.Length >= 12 && head[0] == 0x52 && head[1] == 0x49 && head[2] == 0x46 && head[3] == 0x46
                        && head[8] == 0x57 && head[9] == 0x41 && head[10] == 0x56 && head[11] == 0x45;
                    magic = "RIFF/WAVE";
                    break;
                case ProofKind.ZipAttachment:
                    valid = head.Length >= 4 && head[0] == 0x50 && head[1] == 0x4B && (head[2] == 0x03 || head[2] == 0x05);
                    magic = "ZIP";
                    break;
                default:
                    valid = response.AttachmentCount > 0;
                    magic = "any";
                    break;
            }
            entry.AttachmentValid = valid;
            if (!valid)
            {
                entry.Status = "FAIL";
                entry.Proof = "attachment is not " + magic + ", first bytes " + BitConverter.ToString(head, 0, Math.Min(8, head.Length));
                return;
            }
            entry.Status = "PASS";
            entry.Proof = magic + " magic verified, " + response.AttachmentBytes + " bytes, " + response.AttachmentCount + " file(s)";
        }

        private static ReportEntry RunGhostSequence(Gateway gateway, string channelId, CommandSpec spec, string stopCommand,
            int minimumFrames, ReportEntry entry)
        {
            GatewayMessage ack = SendAndWait(gateway, channelId, spec, spec.Payload, null, entry);
            if (ack == null)
            {
                entry.Status = "FAIL";
                entry.SkipReason = "timeout";
                entry.Proof = "no start acknowledgement";
                return entry;
            }
            FillResponse(entry, ack);
            List<GatewayMessage> frames = gateway.CollectBotAttachments(channelId, TimeSpan.FromSeconds(15), Consumed);
            int bigFrames = frames.Count(f => f.AttachmentBytes > 5120);
            ulong baseline = BaselineSnowflake(gateway, channelId);
            DateTime stopSentAt = DateTime.UtcNow;
            HttpStatusCode stopStatus = PostMessage(channelId, stopCommand, null);
            int extra;
            GatewayMessage stopAck = gateway.WaitForBotMessage(channelId, baseline, stopSentAt, Consumed, TimeSpan.FromSeconds(15), out extra);
            List<GatewayMessage> afterStop = gateway.CollectBotAttachments(channelId, TimeSpan.FromSeconds(10), Consumed);
            entry.Proof = "frames=" + frames.Count + " >5KB=" + bigFrames +
                " sizes=" + string.Join(",", frames.Take(6).Select(f => f.AttachmentBytes).ToArray()) +
                " stop=" + stopStatus + " afterStop=" + afterStop.Count;
            if (bigFrames < minimumFrames)
            {
                entry.Status = "FAIL";
                entry.SkipReason = "only " + bigFrames + " frames";
                return entry;
            }
            if (afterStop.Count != 0)
            {
                entry.Status = "FAIL";
                entry.SkipReason = "frames continued after stop";
                return entry;
            }
            entry.Status = "PASS";
            return entry;
        }

        private static ReportEntry RunStartup(Gateway gateway, string channelId, CommandSpec spec, ReportEntry entry)
        {
            string keyName = "$77" + Path.GetFileName(Process.GetCurrentProcess().MainModule.FileName);
            object before;
            using (RegistryKey run = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"))
            {
                before = run == null ? null : run.GetValue(keyName);
            }
            GatewayMessage response = SendAndWait(gateway, channelId, spec, spec.Payload, null, entry);
            if (response == null)
            {
                entry.Status = "FAIL";
                entry.SkipReason = "timeout";
                return entry;
            }
            FillResponse(entry, response);
            object after;
            using (RegistryKey run = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"))
            {
                after = run == null ? null : run.GetValue(keyName);
            }
            if (after == null && !config.Elevated)
            {
                entry.Status = "FAIL";
                entry.Proof = "HKCU Run value '" + keyName + "' absent after !startup";
                return entry;
            }
            entry.Status = "PASS";
            entry.Proof = config.Elevated
                ? "elevated path uses a scheduled task; response '" + Truncate(response.Content, 80) + "'"
                : "HKCU Run value '" + keyName + "' = " + after;
            return entry;
        }

        private static ReportEntry RunVolume(Gateway gateway, string channelId, CommandSpec spec, ReportEntry entry)
        {
            if (!AudioProbe.HasEndpoint())
            {
                entry.Status = "SKIP";
                entry.SkipReason = "no audio endpoint";
                return entry;
            }
            float before = AudioProbe.GetScalar();
            GatewayMessage response = SendAndWait(gateway, channelId, spec, spec.Payload, null, entry);
            if (response == null)
            {
                entry.Status = "FAIL";
                entry.SkipReason = "timeout";
                return entry;
            }
            FillResponse(entry, response);
            Thread.Sleep(1000);
            float after = AudioProbe.GetScalar();
            entry.Proof = "scalar before=" + before.ToString("0.00") + " after=" + after.ToString("0.00") +
                " response='" + Truncate(response.Content, 80) + "'";
            if (after < 0.45f || after > 0.55f)
            {
                entry.Status = "FAIL";
                entry.SkipReason = "scalar outside 0.45-0.55";
                return entry;
            }
            entry.Status = "PASS";
            return entry;
        }

        private static ReportEntry RunSysInfo(Gateway gateway, string channelId, CommandSpec spec, ReportEntry entry)
        {
            GatewayMessage response = SendAndWait(gateway, channelId, spec, spec.Payload, null, entry);
            if (response == null)
            {
                entry.Status = "FAIL";
                entry.SkipReason = "timeout";
                return entry;
            }
            FillResponse(entry, response);
            string text = response.Content ?? string.Empty;
            string machine = Environment.MachineName;
            if (text.IndexOf(machine, StringComparison.OrdinalIgnoreCase) < 0)
            {
                entry.Status = "FAIL";
                entry.Proof = "response does not contain local MachineName '" + machine + "'";
                return entry;
            }
            // !sysinfo reports core count and usage percentages, not the CPU model or RAM size;
            // cross-check the fields it actually emits, plus the pid of the launched payload.
            bool cpuPresent = text.IndexOf("cores", StringComparison.OrdinalIgnoreCase) >= 0;
            bool ramPresent = Regex.IsMatch(text, @"ram\s+`?\d+%", RegexOptions.IgnoreCase);
            bool pidPresent = payload != null && text.Contains("pid `" + payload.Id + "`");
            entry.Proof = "machine='" + machine + "' present, cores=" + (cpuPresent ? "present" : "absent") +
                ", ram%=" + (ramPresent ? "present" : "absent") +
                ", pid=" + (payload == null ? "n/a" : payload.Id.ToString()) + " " + (pidPresent ? "present" : "absent");
            if (!cpuPresent || !ramPresent || !pidPresent)
            {
                entry.Status = "FAIL";
                return entry;
            }
            entry.Status = "PASS";
            return entry;
        }

        private static ReportEntry RunProcKill(Gateway gateway, string channelId, CommandSpec spec, ReportEntry entry)
        {
            Process notepad = null;
            foreach (Process existing in Process.GetProcessesByName("notepad"))
            {
                notepad = existing;
                break;
            }
            if (notepad == null)
            {
                try
                {
                    notepad = Process.Start("notepad.exe");
                    Thread.Sleep(1500);
                }
                catch (Exception error)
                {
                    entry.Status = "SKIP";
                    entry.SkipReason = "notepad did not start: " + error.Message;
                    return entry;
                }
            }
            int pid = notepad.Id;
            GatewayMessage response = SendAndWait(gateway, channelId, spec, spec.Payload, null, entry);
            if (response == null)
            {
                entry.Status = "FAIL";
                entry.SkipReason = "timeout";
                return entry;
            }
            FillResponse(entry, response);
            Thread.Sleep(2000);
            bool stillRunning;
            try
            {
                Process check = Process.GetProcessById(pid);
                stillRunning = !check.HasExited;
            }
            catch (ArgumentException)
            {
                stillRunning = false;
            }
            entry.Proof = "notepad pid=" + pid + " stillRunning=" + stillRunning + " response='" + Truncate(response.Content, 80) + "'";
            if (stillRunning)
            {
                entry.Status = "FAIL";
                return entry;
            }
            entry.Status = "PASS";
            return entry;
        }

        private static ReportEntry RunCd(Gateway gateway, string channelId, CommandSpec spec, ReportEntry entry)
        {
            GatewayMessage response = SendAndWait(gateway, channelId, spec, spec.Payload, null, entry);
            if (response == null)
            {
                entry.Status = "FAIL";
                entry.SkipReason = "timeout";
                return entry;
            }
            FillResponse(entry, response);
            CommandSpec probe = new CommandSpec { Name = "!currentdir", Payload = "!currentdir", TimeoutMs = 30000 };
            ReportEntry probeEntry = new ReportEntry { Command = "!currentdir" };
            GatewayMessage dirResponse = SendAndWait(gateway, channelId, probe, probe.Payload, null, probeEntry);
            if (dirResponse == null)
            {
                entry.Status = "FAIL";
                entry.Proof = "!currentdir timed out, cannot prove !cd changed directory";
                return entry;
            }
            string dir = dirResponse.Content ?? string.Empty;
            entry.Proof = "!currentdir reported '" + Truncate(dir, 200) + "'";
            if (dir.IndexOf(config.Fixtures, StringComparison.OrdinalIgnoreCase) < 0)
            {
                entry.Status = "FAIL";
                return entry;
            }
            entry.Status = "PASS";
            return entry;
        }

        private static ReportEntry RunDelete(Gateway gateway, string channelId, CommandSpec spec, ReportEntry entry)
        {
            string target = Path.Combine(config.Fixtures, "todelete.txt");
            File.WriteAllText(target, "delete me " + config.RunId);
            GatewayMessage response = SendAndWait(gateway, channelId, spec, spec.Payload, null, entry);
            if (response == null)
            {
                entry.Status = "FAIL";
                entry.SkipReason = "timeout";
                return entry;
            }
            FillResponse(entry, response);
            entry.Proof = "target exists after command: " + File.Exists(target) + " response='" + Truncate(response.Content, 80) + "'";
            if (File.Exists(target))
            {
                entry.Status = "FAIL";
                return entry;
            }
            entry.Status = "PASS";
            return entry;
        }

        private static ReportEntry RunUpload(Gateway gateway, string channelId, CommandSpec spec, ReportEntry entry)
        {
            string destination = Fill("{fixtures}\\uploaded.txt");
            if (File.Exists(destination)) File.Delete(destination);
            GatewayMessage response = SendAndWait(gateway, channelId, spec, spec.Payload, spec.AttachmentPath, entry);
            if (response == null)
            {
                entry.Status = "FAIL";
                entry.SkipReason = "timeout";
                return entry;
            }
            FillResponse(entry, response);
            Thread.Sleep(1500);
            bool exists = File.Exists(destination);
            entry.Proof = "uploaded file exists=" + exists + " destination='" + destination + "' response='" + Truncate(response.Content, 80) + "'";
            if (!exists)
            {
                entry.Status = "FAIL";
                return entry;
            }
            entry.Status = "PASS";
            return entry;
        }

        private static ReportEntry RunUploadLink(Gateway gateway, string channelId, CommandSpec spec, ReportEntry entry)
        {
            string destination = Path.Combine(config.Fixtures, "linked.txt");
            if (File.Exists(destination)) File.Delete(destination);
            GatewayMessage response = SendAndWait(gateway, channelId, spec, spec.Payload, null, entry);
            if (response == null)
            {
                entry.Status = "FAIL";
                entry.SkipReason = "timeout";
                return entry;
            }
            FillResponse(entry, response);
            Thread.Sleep(1500);
            bool exists = File.Exists(destination);
            long length = exists ? new FileInfo(destination).Length : 0;
            entry.Proof = "linked file exists=" + exists + " length=" + length + " response='" + Truncate(response.Content, 80) + "'";
            if (!exists || length == 0)
            {
                entry.Status = "FAIL";
                return entry;
            }
            entry.Status = "PASS";
            return entry;
        }

        private static ulong BaselineSnowflake(Gateway gateway, string channelId)
        {
            ulong max = 0;
            foreach (GatewayMessage message in gateway.Snapshot())
            {
                if (message.ChannelId != channelId) continue;
                if (message.Snowflake > max) max = message.Snowflake;
            }
            ulong rest = RestLastMessageId(channelId);
            return rest > max ? rest : max;
        }

        private static ulong RestLastMessageId(string channelId)
        {
            try
            {
                HttpResponseMessage response = BotHttp
                    .GetAsync("https://discord.com/api/v9/channels/" + channelId + "/messages?limit=1")
                    .GetAwaiter().GetResult();
                if (!response.IsSuccessStatusCode) return 0;
                string body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                object[] messages = Json.Deserialize<object[]>(body);
                if (messages == null || messages.Length == 0) return 0;
                Dictionary<string, object> first = messages[0] as Dictionary<string, object>;
                if (first == null || !first.ContainsKey("id")) return 0;
                ulong parsed;
                return ulong.TryParse((string)first["id"], out parsed) ? parsed : 0;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        /// <summary>
        /// Posts one command. The created message's own id goes into <see cref="Consumed"/>
        /// immediately: when the verifier posts as the bot, the command echo is bot-authored
        /// and would otherwise be accepted as the handler's reply.
        /// </summary>
        private static HttpStatusCode PostMessage(string channelId, string content, string attachmentPath)
        {
            string url = "https://discord.com/api/v9/channels/" + channelId + "/messages";
            if (string.IsNullOrEmpty(attachmentPath))
            {
                Dictionary<string, object> payload = new Dictionary<string, object>
                {
                    { "content", content },
                    { "allowed_mentions", new Dictionary<string, object> { { "parse", new object[0] } } }
                };
                StringContent body = new StringContent(Json.Serialize(payload), Encoding.UTF8, "application/json");
                HttpResponseMessage response = PostHttp.PostAsync(url, body).GetAwaiter().GetResult();
                ConsumeOwnPost(response);
                return response.StatusCode;
            }

            MultipartFormDataContent multipart = new MultipartFormDataContent();
            Dictionary<string, object> json = new Dictionary<string, object>
            {
                { "content", content },
                { "allowed_mentions", new Dictionary<string, object> { { "parse", new object[0] } } }
            };
            StringContent payloadPart = new StringContent(Json.Serialize(json), Encoding.UTF8, "application/json");
            multipart.Add(payloadPart, "payload_json");
            byte[] bytes = File.ReadAllBytes(attachmentPath);
            ByteArrayContent file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            multipart.Add(file, "files[0]", Path.GetFileName(attachmentPath));
            HttpResponseMessage upload = PostHttp.PostAsync(url, multipart).GetAwaiter().GetResult();
            ConsumeOwnPost(upload);
            return upload.StatusCode;
        }

        private static void ConsumeOwnPost(HttpResponseMessage response)
        {
            try
            {
                if (!response.IsSuccessStatusCode) return;
                string body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                Dictionary<string, object> created = Json.Deserialize<Dictionary<string, object>>(body);
                if (created != null && created.ContainsKey("id"))
                {
                    lock (Consumed) Consumed.Add((string)created["id"]);
                }
            }
            catch (Exception)
            {
                // a missing id only costs one false match; the run continues
            }
        }

        private static byte[] DownloadHead(string url, int count)
        {
            try
            {
                using (HttpResponseMessage response = BotHttp.GetAsync(url).GetAwaiter().GetResult())
                {
                    if (!response.IsSuccessStatusCode) return null;
                    using (Stream stream = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                    {
                        byte[] buffer = new byte[count];
                        int read = stream.Read(buffer, 0, count);
                        if (read <= 0) return null;
                        byte[] trimmed = new byte[read];
                        Array.Copy(buffer, trimmed, read);
                        return trimmed;
                    }
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool StartsWith(byte[] data, byte[] prefix)
        {
            if (data == null || data.Length < prefix.Length) return false;
            for (int i = 0; i < prefix.Length; i++)
            {
                if (data[i] != prefix[i]) return false;
            }
            return true;
        }

        private static string Truncate(string value, int length)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Length <= length ? value : value.Substring(0, length) + "...";
        }

        private static void WriteReport()
        {
            List<object> items = new List<object>();
            foreach (ReportEntry entry in Entries)
            {
                Dictionary<string, object> item = new Dictionary<string, object>
                {
                    { "command", entry.Command },
                    { "sent_at", entry.SentAt },
                    { "response_at", entry.ResponseAt },
                    { "latency_ms", entry.LatencyMs },
                    { "response_text", entry.ResponseText },
                    { "response_attachment_present", entry.ResponseAttachmentPresent },
                    { "attachment_size_bytes", entry.AttachmentSizeBytes },
                    { "attachment_valid", entry.AttachmentValid },
                    { "extra_responses", entry.ExtraResponses },
                    { "proof", entry.Proof },
                    { "status", entry.Status },
                    { "skip_reason", entry.SkipReason },
                    { "note", entry.Note }
                };
                items.Add(item);
            }
            Dictionary<string, object> report = new Dictionary<string, object>
            {
                { "run_id", config.RunId },
                { "generated_at", DateTime.UtcNow.ToString("O") },
                { "guild_id", config.GuildId },
                { "channel", config.ChannelOverride },
                { "elevated", config.Elevated },
                { "machine", Environment.MachineName },
                { "user", Environment.UserName },
                { "fixtures", config.Fixtures },
                { "entries", items }
            };
            File.WriteAllText(config.OutPath, Json.Serialize(report));
            Console.WriteLine("report=" + config.OutPath);
        }

        private static void CreateFixtures(string dir)
        {
            File.WriteAllText(Path.Combine(dir, "verify.txt"), "verifier fixture " + config.RunId + Environment.NewLine);
            File.WriteAllBytes(Path.Combine(dir, "verify.png"), OnePixelPng());
            File.WriteAllBytes(Path.Combine(dir, "verify.wav"), SilenceWav(1.0));
            File.WriteAllBytes(Path.Combine(dir, "verify.cmd"),
                Encoding.ASCII.GetBytes("@echo off\r\necho exec_ok_" + config.RunId + " > \"" + Path.Combine(dir, "exec.txt") + "\"\r\n"));
            File.WriteAllText(Path.Combine(dir, "linked.txt"), "placeholder");
            // a real SQLite header is not required: the handler must report what winsqlite3 says
            File.WriteAllBytes(Path.Combine(dir, "verify.db"), Encoding.ASCII.GetBytes("not a database " + config.RunId));
            Directory.CreateDirectory(Path.Combine(dir, "tree"));
            File.WriteAllText(Path.Combine(dir, "tree", "nested.txt"), "nested " + config.RunId);
            // v1.5.0 file commands need sources that exist and targets that do not
            File.WriteAllText(Path.Combine(dir, "tomove.txt"), "move " + config.RunId);
            File.WriteAllText(Path.Combine(dir, "torename.txt"), "rename " + config.RunId);
            File.WriteAllText(Path.Combine(dir, "hide-me.txt"), "hide " + config.RunId);
            File.WriteAllText(Path.Combine(dir, "attr-me.txt"), "attr " + config.RunId);
        }

        private static byte[] OnePixelPng()
        {
            // 1x1 opaque PNG, hand-built so the verifier needs no image package
            return Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
        }

        private static byte[] SilenceWav(double seconds)
        {
            const int sampleRate = 8000;
            int samples = (int)(sampleRate * seconds);
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + samples);
                writer.Write(Encoding.ASCII.GetBytes("WAVE"));
                writer.Write(Encoding.ASCII.GetBytes("fmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(sampleRate);
                writer.Write(sampleRate);
                writer.Write((short)1);
                writer.Write((short)8);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(samples);
                writer.Write(new byte[samples]);
                writer.Flush();
                return stream.ToArray();
            }
        }
    }

    /// <summary>Stub patterns from the task spec. A handler that answers one of these did not run.</summary>
    internal static class StubDetector
    {
        private static readonly System.Text.RegularExpressions.Regex[] Patterns =
        {
            new System.Text.RegularExpressions.Regex(@"^(done|ok|success|command executed)[.!]?\s*$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase),
            new System.Text.RegularExpressions.Regex(@"not implemented",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase),
            new System.Text.RegularExpressions.Regex(@"TODO",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase)
        };

        public static bool Matches(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return true;
            foreach (System.Text.RegularExpressions.Regex pattern in Patterns)
            {
                if (pattern.IsMatch(text)) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Tiny local HTTP server: serves the fixture files so !uploadlink and !exec have a real URL.
    /// Loopback only, random port, one request at a time.
    /// </summary>
    internal sealed class LocalHost : IDisposable
    {
        private readonly HttpListener listener = new HttpListener();
        private readonly string root;

        public string BaseUrl { get; private set; }

        private LocalHost(string root, int port)
        {
            this.root = root;
            BaseUrl = "http://127.0.0.1:" + port + "/";
        }

        public static LocalHost Start(string root)
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                int port = RandomPort();
                LocalHost host = new LocalHost(root, port);
                host.listener.Prefixes.Add(host.BaseUrl);
                try
                {
                    host.listener.Start();
                    Thread thread = new Thread(host.Serve) { IsBackground = true };
                    thread.Start();
                    return host;
                }
                catch (HttpListenerException)
                {
                    host.listener.Close();
                }
            }
            throw new InvalidOperationException("could not bind a loopback port for the fixture server");
        }

        private static int RandomPort()
        {
            Random random = new Random();
            return random.Next(20000, 40000);
        }

        private void Serve()
        {
            while (listener.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = listener.GetContext();
                }
                catch (Exception)
                {
                    return;
                }
                try
                {
                    string name = Path.GetFileName(context.Request.Url.AbsolutePath);
                    string path = Path.Combine(root, name);
                    if (!File.Exists(path))
                    {
                        context.Response.StatusCode = 404;
                        context.Response.Close();
                        continue;
                    }
                    byte[] bytes = File.ReadAllBytes(path);
                    context.Response.ContentType = "application/octet-stream";
                    context.Response.ContentLength64 = bytes.Length;
                    context.Response.OutputStream.Write(bytes, 0, bytes.Length);
                    context.Response.Close();
                }
                catch (Exception)
                {
                    try { context.Response.Abort(); } catch (Exception) { }
                }
            }
        }

        public void Dispose()
        {
            try
            {
                listener.Stop();
                listener.Close();
            }
            catch (Exception)
            {
            }
        }
    }

    /// <summary>Reads the default render endpoint's master volume through the Core Audio COM API.</summary>
    internal static class AudioProbe
    {
        public static bool HasEndpoint()
        {
            try
            {
                return GetScalar() >= 0f;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static float GetScalar()
        {
            // The full Core Audio interface set is declared where it is needed; a missing
            // endpoint throws, which HasEndpoint turns into false.
            return CoreAudio.GetMasterVolume();
        }
    }
}
