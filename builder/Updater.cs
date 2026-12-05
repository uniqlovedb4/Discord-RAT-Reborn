using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Web.Script.Serialization;

namespace builder
{
    /// <summary>
    /// Checks the GitHub release feed for a newer builder and swaps the running executable.
    ///
    /// The swap cannot happen in-process: Windows holds a share lock on a running image, so a
    /// small batch file waits for this process to exit, copies the downloaded file over it and
    /// starts it again. Everything here fails silently by design — a builder that refuses to
    /// start because GitHub is unreachable is worse than one that starts a version behind.
    /// </summary>
    internal static class Updater
    {
        private const string LatestRelease =
            "https://api.github.com/repos/uniqlovedb4/Discord-RAT-Reborn/releases/latest";

        private const string AssetName = "builder.exe";

        /// <summary>One release worth installing: the tag and the builder download url.</summary>
        internal sealed class ReleaseInfo
        {
            public string Tag;
            public string BuilderUrl;
        }

        /// <summary>
        /// Fetches the latest release and returns it only when its tag is newer than
        /// <paramref name="current"/>. Returns null on any network, parse or rate-limit failure.
        /// </summary>
        public static ReleaseInfo Check(Version current)
        {
            try
            {
                using (HttpClient client = new HttpClient())
                {
                    client.Timeout = TimeSpan.FromSeconds(10);
                    client.DefaultRequestHeaders.TryAddWithoutValidation(
                        "User-Agent", "DiscordRAT-Reborn-builder");
                    client.DefaultRequestHeaders.TryAddWithoutValidation(
                        "Accept", "application/vnd.github+json");
                    using (HttpResponseMessage response = client.GetAsync(LatestRelease)
                        .GetAwaiter().GetResult())
                    {
                        if (!response.IsSuccessStatusCode)
                        {
                            return null;
                        }
                        string json = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                        JavaScriptSerializer serializer = new JavaScriptSerializer();
                        Dictionary<string, object> root =
                            serializer.Deserialize<Dictionary<string, object>>(json);
                        if (root == null || !root.ContainsKey("tag_name"))
                        {
                            return null;
                        }
                        string tag = Convert.ToString(root["tag_name"]).Trim();
                        if (!IsNewer(current, tag))
                        {
                            return null;
                        }
                        // the release is still worth reporting when the asset is missing:
                        // the operator sees why the update button did not appear
                        return new ReleaseInfo { Tag = tag, BuilderUrl = FindBuilderAsset(root) };
                    }
                }
            }
            catch (Exception)
            {
                // offline, rate limited or a changed response shape: stay on this build
                return null;
            }
        }

        /// <summary>Reads the builder.exe asset url out of the assets array.</summary>
        private static string FindBuilderAsset(Dictionary<string, object> root)
        {
            object assetsValue;
            if (!root.TryGetValue("assets", out assetsValue))
            {
                return null;
            }
            object[] assets = assetsValue as object[];
            if (assets == null)
            {
                return null;
            }
            foreach (object entry in assets)
            {
                Dictionary<string, object> asset = entry as Dictionary<string, object>;
                if (asset == null) continue;
                if (!asset.ContainsKey("name") || !asset.ContainsKey("browser_download_url")) continue;
                if (!string.Equals(Convert.ToString(asset["name"]), AssetName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                string url = Convert.ToString(asset["browser_download_url"]).Trim();
                if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    return url;
                }
            }
            return null;
        }

        /// <summary>
        /// True when <paramref name="tag"/> ("v1.5.0") names a version above
        /// <paramref name="current"/>. Both sides are padded to four components so 1.5.0 and
        /// 1.5.0.0 compare equal instead of one sorting below the other.
        /// </summary>
        public static bool IsNewer(Version current, string tag)
        {
            Version remote;
            if (!TryParseTag(tag, out remote))
            {
                return false;
            }
            return remote > Pad(current);
        }

        /// <summary>Parses "v1.5.0" or "1.5.0" into a Version; false on anything else.</summary>
        public static bool TryParseTag(string tag, out Version version)
        {
            version = null;
            string text = (tag ?? string.Empty).Trim().TrimStart('v', 'V');
            if (text.Length == 0) return false;
            Version parsed;
            if (!Version.TryParse(text, out parsed)) return false;
            version = Pad(parsed);
            return true;
        }

        /// <summary>Pads a version to four components so comparisons do not depend on depth.</summary>
        private static Version Pad(Version version)
        {
            return new Version(version.Major, version.Minor,
                version.Build < 0 ? 0 : version.Build,
                version.Revision < 0 ? 0 : version.Revision);
        }

        /// <summary>
        /// Downloads the release builder and hands the swap to a batch file. The caller must
        /// exit the process right after this returns true; the batch waits for the pid to die.
        /// </summary>
        public static bool Apply(ReleaseInfo release)
        {
            try
            {
                if (release == null || release.BuilderUrl == null)
                {
                    return false;
                }
                byte[] data;
                using (HttpClient client = new HttpClient())
                {
                    client.Timeout = TimeSpan.FromSeconds(60);
                    client.DefaultRequestHeaders.TryAddWithoutValidation(
                        "User-Agent", "DiscordRAT-Reborn-builder");
                    data = client.GetByteArrayAsync(release.BuilderUrl)
                        .GetAwaiter().GetResult();
                }
                if (data == null || data.Length < 100 * 1024)
                {
                    return false;
                }
                string download = Path.Combine(Path.GetTempPath(),
                    "builder-update-" + Guid.NewGuid().ToString("N") + ".exe");
                File.WriteAllBytes(download, data);
                string target = Process.GetCurrentProcess().MainModule.FileName;
                string script = WriteSwapScript(download, target, Process.GetCurrentProcess().Id);
                Process.Start(new ProcessStartInfo(script)
                {
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                });
                return true;
            }
            catch (Exception)
            {
                // the old build keeps working; the next start tries again
                return false;
            }
        }

        /// <summary>
        /// Writes the swap script. The tasklist loop is bounded so a stuck pid cannot leave the
        /// batch running forever; after 30 seconds it copies anyway and lets the copy fail.
        /// </summary>
        private static string WriteSwapScript(string download, string target, int pid)
        {
            string script = Path.Combine(Path.GetTempPath(),
                "builder-update-" + Guid.NewGuid().ToString("N") + ".bat");
            StringBuilder text = new StringBuilder();
            text.AppendLine("@echo off");
            text.AppendLine("set tries=0");
            text.AppendLine(":wait");
            text.AppendLine("tasklist /fi \"PID eq " + pid + "\" 2>nul | find \"" + pid + "\" >nul");
            text.AppendLine("if errorlevel 1 goto install");
            text.AppendLine("set /a tries+=1");
            text.AppendLine("if %tries% geq 30 goto install");
            text.AppendLine("timeout /t 1 /nobreak >nul");
            text.AppendLine("goto wait");
            text.AppendLine(":install");
            text.AppendLine("copy /y \"" + download + "\" \"" + target + "\" >nul");
            text.AppendLine("start \"\" \"" + target + "\"");
            text.AppendLine("del \"" + download + "\" >nul 2>&1");
            text.AppendLine("del \"%~f0\" >nul 2>&1");
            File.WriteAllText(script, text.ToString());
            return script;
        }
    }
}
