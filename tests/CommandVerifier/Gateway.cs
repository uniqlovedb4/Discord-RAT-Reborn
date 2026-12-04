using System;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace CommandVerifier
{
    /// <summary>One gateway MESSAGE_CREATE, flattened to what the verifier needs.</summary>
    internal sealed class GatewayMessage
    {
        public string Id;
        public string ChannelId;
        public string GuildId;
        public string Content;
        public string AuthorId;
        public string AuthorName;
        public bool AuthorBot;
        public DateTime TimestampUtc;
        public int AttachmentCount;
        public long AttachmentBytes;
        public List<string> AttachmentNames = new List<string>();
        public List<string> AttachmentUrls = new List<string>();

        /// <summary>Numeric snowflake, used to compare against a REST baseline id.</summary>
        public ulong Snowflake
        {
            get { ulong v; return ulong.TryParse(Id, out v) ? v : 0; }
        }
    }

    /// <summary>
    /// Minimal gateway client. Same transport as the payload: raw ClientWebSocket against
    /// wss://gateway.discord.gg/?v=9&amp;encoding=json, JSON over text frames. No Discord.Net.
    /// The verifier connects with the bot token so it observes exactly what the payload would.
    /// </summary>
    internal sealed class Gateway : IDisposable
    {
        private const int MessageContentIntent = 1 << 15;
        private const int GuildsIntent = 1 << 0;
        private const int GuildMessagesIntent = 1 << 9;
        private const int DirectMessagesIntent = 1 << 12;
        private const int IntentMask = GuildsIntent | GuildMessagesIntent | DirectMessagesIntent | MessageContentIntent;

        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private readonly object gate = new object();
        private readonly Dictionary<string, string> channelNames = new Dictionary<string, string>();
        private readonly HashSet<string> guildIds = new HashSet<string>();
        private readonly List<GatewayMessage> messages = new List<GatewayMessage>();
        private readonly TaskCompletionSource<bool> ready = new TaskCompletionSource<bool>();
        private readonly TaskCompletionSource<bool> guildSeen = new TaskCompletionSource<bool>();

        private ClientWebSocket socket;
        private CancellationTokenSource cancel;
        private Task receiveTask;
        private Task heartbeatTask;
        private string sessionId;
        private int sequence = -1;
        private int heartbeatIntervalMs = 41250;
        private bool disposed;

        public readonly string BotToken;

        public Gateway(string botToken)
        {
            BotToken = botToken;
        }

        public int RawMessageCount
        {
            get { lock (gate) return messages.Count; }
        }

        public Task ConnectAsync()
        {
            cancel = new CancellationTokenSource();
            socket = new ClientWebSocket();
            socket.ConnectAsync(new Uri("wss://gateway.discord.gg/?v=9&encoding=json"), cancel.Token).GetAwaiter().GetResult();
            receiveTask = Task.Run(() => ReceiveLoop(cancel.Token));
            return Task.CompletedTask;
        }

        /// <summary>Waits until READY and every guild in READY has delivered GUILD_CREATE.</summary>
        public bool WaitReady(TimeSpan timeout)
        {
            bool ok = ready.Task.Wait(timeout);
            if (!ok) return false;
            // a second of settle time for the GUILD_CREATE frames that follow READY
            guildSeen.Task.Wait(TimeSpan.FromSeconds(10));
            return true;
        }

        /// <summary>Channel id for the guild's session-N channel, or null when none exists yet.</summary>
        public string FindSessionChannel(string guildId)
        {
            lock (gate)
            {
                string bestId = null;
                int bestNumber = -1;
                foreach (KeyValuePair<string, string> pair in channelNames)
                {
                    if (!pair.Value.StartsWith("session-", StringComparison.OrdinalIgnoreCase)) continue;
                    int number;
                    string digits = new string(Array.FindAll(pair.Value.ToCharArray(), char.IsDigit));
                    if (!int.TryParse(digits, out number)) continue;
                    if (number > bestNumber)
                    {
                        bestNumber = number;
                        bestId = pair.Key;
                    }
                }
                return bestId;
            }
        }

        public List<KeyValuePair<string, string>> Channels(string guildId)
        {
            lock (gate)
            {
                List<KeyValuePair<string, string>> copy = new List<KeyValuePair<string, string>>();
                foreach (KeyValuePair<string, string> pair in channelNames) copy.Add(pair);
                return copy;
            }
        }

        /// <summary>Snapshot of every message observed so far. Caller never mutates the list.</summary>
        public List<GatewayMessage> Snapshot()
        {
            lock (gate) return new List<GatewayMessage>(messages);
        }

        /// <summary>
        /// Waits for a bot-authored message in <paramref name="channelId"/> that arrived after
        /// <paramref name="afterSnowflake"/> and is not in <paramref name="alreadyConsumed"/>.
        /// Polls the in-memory gateway buffer every 250 ms. Returns null on timeout.
        /// </summary>
        public GatewayMessage WaitForBotMessage(
            string channelId,
            ulong afterSnowflake,
            DateTime sentAtUtc,
            HashSet<string> alreadyConsumed,
            TimeSpan timeout,
            out int extraResponses)
        {
            extraResponses = 0;
            DateTime deadline = DateTime.UtcNow + timeout;
            GatewayMessage first = null;
            while (DateTime.UtcNow < deadline)
            {
                List<GatewayMessage> snapshot = Snapshot();
                foreach (GatewayMessage message in snapshot)
                {
                    if (message.ChannelId != channelId) continue;
                    if (!message.AuthorBot) continue;
                    if (message.Snowflake <= afterSnowflake) continue;
                    if (message.TimestampUtc < sentAtUtc.AddSeconds(-2)) continue;
                    lock (alreadyConsumed)
                    {
                        if (alreadyConsumed.Contains(message.Id)) continue;
                        alreadyConsumed.Add(message.Id);
                    }
                    if (first == null)
                    {
                        first = message;
                    }
                    else
                    {
                        extraResponses++;
                    }
                }
                if (first != null)
                {
                    // give late duplicates a moment to land so extra_responses is honest
                    Task.Delay(400).Wait();
                    List<GatewayMessage> later = Snapshot();
                    foreach (GatewayMessage message in later)
                    {
                        if (message.ChannelId != channelId) continue;
                        if (!message.AuthorBot) continue;
                        if (message.Snowflake <= afterSnowflake) continue;
                        if (message.TimestampUtc < sentAtUtc.AddSeconds(-2)) continue;
                        lock (alreadyConsumed)
                        {
                            if (alreadyConsumed.Contains(message.Id)) continue;
                            alreadyConsumed.Add(message.Id);
                        }
                        if (message.Id != first.Id) extraResponses++;
                    }
                    return first;
                }
                Task.Delay(250).Wait();
            }
            return null;
        }

        /// <summary>Collects bot attachments in a channel for a bounded window (ghost frames).</summary>
        public List<GatewayMessage> CollectBotAttachments(string channelId, TimeSpan window, HashSet<string> alreadyConsumed)
        {
            List<GatewayMessage> found = new List<GatewayMessage>();
            DateTime deadline = DateTime.UtcNow + window;
            while (DateTime.UtcNow < deadline)
            {
                foreach (GatewayMessage message in Snapshot())
                {
                    if (message.ChannelId != channelId) continue;
                    if (!message.AuthorBot) continue;
                    if (message.AttachmentCount == 0) continue;
                    lock (alreadyConsumed)
                    {
                        if (alreadyConsumed.Contains(message.Id)) continue;
                        alreadyConsumed.Add(message.Id);
                    }
                    found.Add(message);
                }
                Task.Delay(250).Wait();
            }
            return found;
        }

        private async Task ReceiveLoop(CancellationToken token)
        {
            byte[] buffer = new byte[1 << 20];
            StringBuilder partial = new StringBuilder();
            try
            {
                while (!token.IsCancellationRequested && socket.State == WebSocketState.Open)
                {
                    WebSocketReceiveResult result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                    if (result.MessageType == WebSocketMessageType.Close) break;
                    partial.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                    if (!result.EndOfMessage) continue;
                    string text = partial.ToString();
                    partial.Length = 0;
                    Dispatch(text);
                }
            }
            catch (OperationCanceledException)
            {
                // expected on shutdown
            }
            catch (WebSocketException)
            {
                // socket died; the verifier reports the missing responses as timeouts
            }
        }

        private void Dispatch(string text)
        {
            Dictionary<string, object> root;
            try
            {
                root = json.Deserialize<Dictionary<string, object>>(text);
            }
            catch (Exception)
            {
                return;
            }
            if (root == null || !root.ContainsKey("op")) return;
            int op = Convert.ToInt32(root["op"]);
            if (root.ContainsKey("s") && root["s"] != null)
            {
                sequence = Convert.ToInt32(root["s"]);
            }

            switch (op)
            {
                case 10:
                    heartbeatIntervalMs = Convert.ToInt32(AsDictionary(root["d"])["heartbeat_interval"]);
                    if (heartbeatTask == null || heartbeatTask.IsCompleted)
                    {
                        heartbeatTask = Task.Run(() => HeartbeatLoop(cancel.Token));
                    }
                    SendIdentify();
                    break;
                case 11:
                    break;
                case 0:
                    HandleDispatch(root);
                    break;
                case 9:
                    // invalid session: report it instead of silently waiting out every timeout
                    Console.Error.WriteLine("gateway INVALID SESSION");
                    break;
            }
        }

        private void HandleDispatch(Dictionary<string, object> root)
        {
            if (!root.ContainsKey("t") || root["t"] == null) return;
            string type = (string)root["t"];
            Dictionary<string, object> data = AsDictionary(root["d"]);
            if (data == null) return;

            switch (type)
            {
                case "READY":
                    sessionId = data.ContainsKey("session_id") ? (string)data["session_id"] : null;
                    if (data.ContainsKey("guilds") && data["guilds"] is object[])
                    {
                        foreach (object entry in (object[])data["guilds"])
                        {
                            Dictionary<string, object> guild = AsDictionary(entry);
                            if (guild != null && guild.ContainsKey("id")) guildIds.Add((string)guild["id"]);
                        }
                    }
                    ready.TrySetResult(true);
                    break;

                case "GUILD_CREATE":
                    RecordGuild(data);
                    guildSeen.TrySetResult(true);
                    break;

                case "CHANNEL_CREATE":
                case "CHANNEL_UPDATE":
                    if (data.ContainsKey("id") && data.ContainsKey("name"))
                    {
                        lock (gate) channelNames[(string)data["id"]] = (string)data["name"];
                    }
                    break;

                case "MESSAGE_CREATE":
                    RecordMessage(data);
                    break;
            }
        }

        private void RecordGuild(Dictionary<string, object> data)
        {
            if (data.ContainsKey("id")) guildIds.Add((string)data["id"]);
            if (!data.ContainsKey("channels") || !(data["channels"] is object[])) return;
            lock (gate)
            {
                foreach (object entry in (object[])data["channels"])
                {
                    Dictionary<string, object> channel = AsDictionary(entry);
                    if (channel == null) continue;
                    if (!channel.ContainsKey("id") || !channel.ContainsKey("name")) continue;
                    if (!channel.ContainsKey("type")) continue;
                    if (Convert.ToInt32(channel["type"]) != 0) continue;
                    channelNames[(string)channel["id"]] = (string)channel["name"];
                }
            }
        }

        private void RecordMessage(Dictionary<string, object> data)
        {
            GatewayMessage message = new GatewayMessage();
            message.Id = data.ContainsKey("id") ? (string)data["id"] : null;
            message.ChannelId = data.ContainsKey("channel_id") ? (string)data["channel_id"] : null;
            message.GuildId = data.ContainsKey("guild_id") && data["guild_id"] != null ? (string)data["guild_id"] : null;
            message.Content = data.ContainsKey("content") && data["content"] != null ? (string)data["content"] : string.Empty;
            message.TimestampUtc = ParseTimestamp(data.ContainsKey("timestamp") ? (string)data["timestamp"] : null);

            Dictionary<string, object> author = AsDictionary(data.ContainsKey("author") ? data["author"] : null);
            if (author != null)
            {
                message.AuthorId = author.ContainsKey("id") ? (string)author["id"] : null;
                message.AuthorName = author.ContainsKey("username") ? (string)author["username"] : null;
                message.AuthorBot = author.ContainsKey("bot") && author["bot"] is bool && (bool)author["bot"];
            }

            if (data.ContainsKey("attachments") && data["attachments"] is object[])
            {
                foreach (object entry in (object[])data["attachments"])
                {
                    Dictionary<string, object> attachment = AsDictionary(entry);
                    if (attachment == null) continue;
                    message.AttachmentCount++;
                    if (attachment.ContainsKey("size")) message.AttachmentBytes += Convert.ToInt64(attachment["size"]);
                    if (attachment.ContainsKey("filename")) message.AttachmentNames.Add((string)attachment["filename"]);
                    if (attachment.ContainsKey("url")) message.AttachmentUrls.Add((string)attachment["url"]);
                }
            }

            lock (gate) messages.Add(message);
        }

        private static DateTime ParseTimestamp(string value)
        {
            DateTime parsed;
            if (!string.IsNullOrEmpty(value) &&
                DateTime.TryParse(value, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal,
                    out parsed))
            {
                return parsed;
            }
            return DateTime.UtcNow;
        }

        private static Dictionary<string, object> AsDictionary(object value)
        {
            Dictionary<string, object> typed = value as Dictionary<string, object>;
            if (typed != null) return typed;
            // JavaScriptSerializer hands back Dictionary<string, object>; anything else is noise
            return null;
        }

        private void SendIdentify()
        {
            Dictionary<string, object> properties = new Dictionary<string, object>
            {
                { "os", "windows" },
                { "browser", "CommandVerifier" },
                { "device", "CommandVerifier" }
            };
            Dictionary<string, object> inner = new Dictionary<string, object>
            {
                { "token", BotToken },
                { "intents", IntentMask },
                { "properties", properties }
            };
            Dictionary<string, object> payload = new Dictionary<string, object>
            {
                { "op", 2 },
                { "d", inner }
            };
            SendRaw(json.Serialize(payload));
        }

        private async Task HeartbeatLoop(CancellationToken token)
        {
            try
            {
                await Task.Delay(Math.Max(1, heartbeatIntervalMs - new Random().Next(heartbeatIntervalMs / 10)), token);
                while (!token.IsCancellationRequested && socket.State == WebSocketState.Open)
                {
                    Dictionary<string, object> payload = new Dictionary<string, object>
                    {
                        { "op", 1 },
                        { "d", sequence < 0 ? (object)null : sequence }
                    };
                    SendRaw(json.Serialize(payload));
                    await Task.Delay(heartbeatIntervalMs, token);
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        private void SendRaw(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cancel.Token)
                .GetAwaiter().GetResult();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try
            {
                if (cancel != null) cancel.Cancel();
            }
            catch (Exception)
            {
            }
            try
            {
                if (socket != null && socket.State == WebSocketState.Open)
                {
                    socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None)
                        .Wait(TimeSpan.FromSeconds(3));
                }
            }
            catch (Exception)
            {
            }
            try
            {
                if (socket != null) socket.Dispose();
            }
            catch (Exception)
            {
            }
        }
    }
}
