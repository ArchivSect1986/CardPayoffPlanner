using System;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading.Tasks;

namespace CardPayoffPlanner
{
    public enum UpdateStatus { New, Current, NoReleases, Failed }

    public sealed class UpdateResult
    {
        public UpdateResult(UpdateStatus status, string detail = "")
        {
            Status = status;
            Detail = detail;
        }

        public UpdateStatus Status { get; }
        public string Detail { get; }
    }

    /// <summary>Asks GitHub for the latest release. Nothing about the cards is ever sent.</summary>
    public static class Updates
    {
        // The GitHub repo the update button and bank rules use.
        public const string Repo = "ArchivSect1986/CardPayoffPlanner";
        public const string DownloadPage = "https://github.com/" + Repo + "/releases/latest";

        public static readonly HttpClient Http = MakeClient();

        /// <summary>This program's version, such as 1.1.0. It's set in the .csproj file.</summary>
        public static string CurrentVersion => Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

        private static HttpClient MakeClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 1_000_000 };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("CardPayoffPlanner");
            return client;
        }

        public static async Task<UpdateResult> CheckAsync()
        {
            try
            {
                using (var reply = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest"))
                {
                    if (reply.StatusCode == HttpStatusCode.NotFound) return new UpdateResult(UpdateStatus.NoReleases);
                    if (!reply.IsSuccessStatusCode)
                        return new UpdateResult(UpdateStatus.Failed, $"GitHub answered with error {(int)reply.StatusCode}.");
                    var release = Json.ParseObject(await reply.Content.ReadAsStringAsync());
                    return Compare(Json.Get(release, "tag_name") as string ?? "", CurrentVersion);
                }
            }
            catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException || e is FormatException)
            {
                return new UpdateResult(UpdateStatus.Failed, "Check your internet connection and try again.");
            }
        }

        public static UpdateResult Compare(string tag, string current)
        {
            if (!TryVersion(tag, out var latest) || !TryVersion(current, out var mine))
                return new UpdateResult(UpdateStatus.Failed, $"The latest release has an unusual version name: {tag}");
            return new UpdateResult(latest > mine ? UpdateStatus.New : UpdateStatus.Current, tag.TrimStart('v', 'V'));
        }

        private static bool TryVersion(string text, out Version version)
        {
            string number = text.Trim().TrimStart('v', 'V').Split('-')[0];
            if (number.IndexOf('.') < 0) number += ".0";
            bool ok = Version.TryParse(number, out version);
            if (ok) version = new Version(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));
            return ok;
        }
    }
}
