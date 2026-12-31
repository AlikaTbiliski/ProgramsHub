using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ProgramsHub
{
    public sealed class AmdDriverRelease
    {
        internal AmdDriverRelease(
            string version, string releaseDate, string fileSize,
            string driverType, string fileName, Uri downloadUri)
        {
            Version = version;
            ReleaseDate = releaseDate;
            FileSize = fileSize;
            DriverType = driverType;
            FileName = fileName;
            DownloadUri = downloadUri;
        }

        public string Version { get; private set; }
        public string ReleaseDate { get; private set; }
        public string FileSize { get; private set; }
        public string DriverType { get; private set; }
        public string FileName { get; private set; }
        public Uri DownloadUri { get; private set; }
    }

    public static class AmdDriverService
    {
        private const string ProductCatalogUrl =
            "https://www.amd.com/en/support/download/drivers.html";
        private static readonly HttpClient Http = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ProgramsHub/1.0");
            return client;
        }

        public static async Task<IList<AmdDriverRelease>> GetCompatibleReleasesAsync(
            string gpuName, string operatingSystem, CancellationToken cancellationToken)
        {
            return await GetCompatibleReleasesAsync(
                gpuName, null, operatingSystem, cancellationToken);
        }

        public static async Task<IList<AmdDriverRelease>> GetCompatibleReleasesAsync(
            string gpuName, string processorName, string operatingSystem,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(gpuName))
                throw new ArgumentException("An AMD GPU name is required.", "gpuName");
            if (!string.Equals(operatingSystem, "Windows 10", StringComparison.Ordinal) &&
                !string.Equals(operatingSystem, "Windows 11", StringComparison.Ordinal))
                throw new ArgumentException(
                    "AMD driver lookup supports Windows 10 and Windows 11.", "operatingSystem");

            string catalog = await DownloadPageAsync(
                new Uri(ProductCatalogUrl), cancellationToken);
            Uri productPage = ResolveProductPage(catalog, gpuName, processorName);
            string previousVersionsUrl = productPage.AbsoluteUri.Replace(
                "/support/downloads/drivers.html/",
                "/support/downloads/previous-drivers.html/");
            var pageTasks = new[]
            {
                DownloadPageAsync(productPage, cancellationToken),
                DownloadPageAsync(new Uri(previousVersionsUrl), cancellationToken)
            };
            string[] pages = await Task.WhenAll(pageTasks);

            var releases = new List<AmdDriverRelease>();
            var seenDownloadUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string page in pages)
            {
                string category = FindWindowsCategory(page, operatingSystem);
                foreach (AmdDriverRelease release in ParseReleases(category))
                {
                    if (seenDownloadUrls.Add(release.DownloadUri.AbsoluteUri))
                        releases.Add(release);
                }
            }

            if (releases.Count == 0)
                throw new InvalidOperationException(
                    "AMD returned no compatible Windows driver installers for " +
                    gpuName + ".");

            return releases;
        }

        private static async Task<string> DownloadPageAsync(
            Uri uri, CancellationToken cancellationToken)
        {
            using (HttpResponseMessage response = await Http.GetAsync(
                uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
            {
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync();
            }
        }

        private static Uri ResolveProductPage(
            string catalog, string gpuName, string processorName)
        {
            string decodedCatalog = WebUtility.HtmlDecode(catalog);
            MatchCollection products = Regex.Matches(
                decodedCatalog,
                "\"url\":\"(?<url>https://www\\.amd\\.com/en/support/downloads/drivers\\.html/[^\" ]+\\.html)\",\"title\":\"(?<title>[^\"\\\\]*)\"",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            List<Match> exactGpuMatches = products.Cast<Match>()
                .Where(product => string.Equals(
                    NormalizeProductName(product.Groups["title"].Value),
                    NormalizeProductName(gpuName),
                    StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (exactGpuMatches.Count > 0)
                return ResolveUniqueProductPage(exactGpuMatches, gpuName, false);

            string normalizedGpuName = NormalizeProductName(gpuName);
            List<Match> hardwareIdMatches = products.Cast<Match>()
                .Where(product =>
                {
                    string title = NormalizeProductName(
                        product.Groups["title"].Value);
                    return title.Length > 0 &&
                        normalizedGpuName.IndexOf(
                            title, StringComparison.OrdinalIgnoreCase) >= 0;
                })
                .OrderByDescending(product =>
                    NormalizeProductName(product.Groups["title"].Value).Length)
                .ToList();
            if (hardwareIdMatches.Count > 0)
            {
                int longestTitleLength = NormalizeProductName(
                    hardwareIdMatches[0].Groups["title"].Value).Length;
                hardwareIdMatches = hardwareIdMatches
                    .Where(product => NormalizeProductName(
                        product.Groups["title"].Value).Length == longestTitleLength)
                    .ToList();
                return ResolveUniqueProductPage(
                    hardwareIdMatches, gpuName, false);
            }

            if (!string.IsNullOrWhiteSpace(processorName))
            {
                string normalizedProcessor = NormalizeProductName(processorName);
                List<Match> processorMatches = products.Cast<Match>()
                    .Where(product =>
                    {
                        string title = NormalizeProductName(
                            product.Groups["title"].Value);
                        return normalizedProcessor.StartsWith(
                            title, StringComparison.OrdinalIgnoreCase);
                    })
                    .OrderByDescending(product => product.Groups["title"].Value.Length)
                    .ToList();
                if (processorMatches.Count > 0)
                {
                    int longestTitleLength =
                        processorMatches[0].Groups["title"].Value.Length;
                    processorMatches = processorMatches
                        .Where(product =>
                            product.Groups["title"].Value.Length == longestTitleLength)
                        .ToList();
                    return ResolveUniqueProductPage(
                        processorMatches, processorName, true);
                }
            }

            throw new InvalidOperationException(
                "AMD's catalog could not identify a support page for " + gpuName +
                (string.IsNullOrWhiteSpace(processorName)
                    ? ". Make sure Windows reports the specific AMD GPU model."
                    : " or the AMD processor (" + processorName + ")."));
        }

        private static Uri ResolveUniqueProductPage(
            IEnumerable<Match> products, string productName, bool preferGraphicsPage)
        {
            var matchingUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match product in products)
            {
                Uri productUri;
                if (Uri.TryCreate(
                    product.Groups["url"].Value, UriKind.Absolute, out productUri) &&
                    IsTrustedAmdProductPage(productUri))
                    matchingUrls.Add(productUri.AbsoluteUri);
            }

            if (matchingUrls.Count > 1 && preferGraphicsPage)
            {
                string[] graphicsPages = matchingUrls
                    .Where(url => url.IndexOf(
                        "/graphics/", StringComparison.OrdinalIgnoreCase) >= 0)
                    .ToArray();
                if (graphicsPages.Length == 1)
                    return new Uri(graphicsPages[0]);
            }

            if (matchingUrls.Count != 1)
                throw new InvalidOperationException(
                    "AMD's catalog could not identify a unique support page for " +
                    productName + ".");

            return new Uri(matchingUrls.Single());
        }

        private static string NormalizeProductName(string value)
        {
            value = Regex.Replace(
                value, @"\(\s*TM\s*\)|\bTM\b|\bAMD\b", string.Empty,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            value = Regex.Replace(
                value, @"\s+Series\s*$", string.Empty,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return Regex.Replace(value, @"[^A-Za-z0-9]", string.Empty)
                .ToUpperInvariant();
        }

        private static bool IsTrustedAmdProductPage(Uri uri)
        {
            return uri.Scheme == Uri.UriSchemeHttps &&
                string.Equals(uri.Host, "www.amd.com", StringComparison.OrdinalIgnoreCase) &&
                uri.AbsolutePath.StartsWith(
                    "/en/support/downloads/drivers.html/",
                    StringComparison.OrdinalIgnoreCase);
        }

        private static string FindWindowsCategory(string page, string operatingSystem)
        {
            MatchCollection categories = Regex.Matches(
                page,
                "<div\\s+class=\"accordion-item\"\\s+id=\"accordion-[^\"]+-category-\\d+\"",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            for (int i = 0; i < categories.Count; i++)
            {
                int start = categories[i].Index;
                int end = i + 1 < categories.Count
                    ? categories[i + 1].Index
                    : page.Length;
                string category = page.Substring(start, end - start);
                Match heading = Regex.Match(
                    category, "<button[^>]*>(?<text>.*?)</button>",
                    RegexOptions.IgnoreCase | RegexOptions.Singleline);
                if (!heading.Success)
                    continue;

                string title = NormalizeWhitespace(WebUtility.HtmlDecode(
                    Regex.Replace(heading.Groups["text"].Value, "<[^>]*>", string.Empty)));
                if (string.Equals(
                    title, operatingSystem + " - 64-Bit Edition",
                    StringComparison.OrdinalIgnoreCase))
                    return category;
            }

            throw new InvalidOperationException(
                "AMD's support page does not list drivers for " + operatingSystem +
                " for the detected GPU.");
        }

        private static IList<AmdDriverRelease> ParseReleases(string category)
        {
            var releases = new List<AmdDriverRelease>();
            MatchCollection articles = Regex.Matches(
                category, "<article\\b(?<body>.*?)</article>",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);
            foreach (Match article in articles)
            {
                string body = article.Groups["body"].Value;
                string title = ExtractTagText(body, "h4");
                if (title.IndexOf("Auto-Detect", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (title.IndexOf("Adrenalin Edition", StringComparison.OrdinalIgnoreCase) < 0 &&
                     title.IndexOf("Radeon Software", StringComparison.OrdinalIgnoreCase) < 0 &&
                     title.IndexOf("PRO Edition", StringComparison.OrdinalIgnoreCase) < 0))
                    continue;

                Match download = Regex.Match(
                    body, "href=[\"'](?<url>https://drivers\\.amd\\.com/[^\"']+\\.exe)(?:[\"'])",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (!download.Success)
                    continue;

                Uri downloadUri;
                if (!Uri.TryCreate(
                    WebUtility.HtmlDecode(download.Groups["url"].Value),
                    UriKind.Absolute, out downloadUri) ||
                    !IsTrustedAmdDownload(downloadUri))
                    continue;

                string fileName = Path.GetFileName(downloadUri.LocalPath);
                if (string.IsNullOrWhiteSpace(fileName) ||
                    !fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    continue;

                string revision = ExtractLabeledValue(body, "Revision Number");
                Match version = Regex.Match(
                    revision, @"\d+\.\d+(?:\.\d+)?",
                    RegexOptions.CultureInvariant);
                if (!version.Success)
                {
                    version = Regex.Match(
                        fileName, @"\d+\.\d+(?:\.\d+)?",
                        RegexOptions.CultureInvariant);
                }
                if (!version.Success)
                    continue;

                string releaseDate = ExtractLabeledValue(body, "Release Date");
                string fileSize = ExtractLabeledValue(body, "File Size");
                string releaseType = revision.IndexOf(
                    "Recommended", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "Recommended"
                    : revision.IndexOf("Optional", StringComparison.OrdinalIgnoreCase) >= 0
                        ? "Optional"
                        : revision.IndexOf("WHQL", StringComparison.OrdinalIgnoreCase) >= 0
                            ? "WHQL"
                            : string.Empty;
                string displayVersion = string.IsNullOrWhiteSpace(revision)
                    ? version.Value
                    : NormalizeWhitespace(revision);
                releases.Add(new AmdDriverRelease(
                    displayVersion,
                    NormalizeWhitespace(releaseDate),
                    NormalizeWhitespace(fileSize),
                    releaseType,
                    fileName,
                    downloadUri));
            }

            return releases;
        }

        private static string ExtractTagText(string html, string tagName)
        {
            Match match = Regex.Match(
                html, "<" + tagName + @"\b[^>]*>(?<text>.*?)</" + tagName + ">",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);
            return match.Success
                ? NormalizeWhitespace(WebUtility.HtmlDecode(
                    Regex.Replace(match.Groups["text"].Value, "<[^>]*>", string.Empty)))
                : string.Empty;
        }

        private static string ExtractLabeledValue(string html, string label)
        {
            string pattern = "<strong>\\s*" + Regex.Escape(label) +
                "\\s*</strong>\\s*<p>(?<value>.*?)</p>";
            Match match = Regex.Match(
                html, pattern,
                RegexOptions.IgnoreCase | RegexOptions.Singleline);
            return match.Success
                ? WebUtility.HtmlDecode(
                    Regex.Replace(match.Groups["value"].Value, "<[^>]*>", string.Empty))
                : string.Empty;
        }

        private static string NormalizeWhitespace(string value)
        {
            return Regex.Replace(value ?? string.Empty, @"\s+", " ").Trim();
        }

        private static bool IsTrustedAmdDownload(Uri uri)
        {
            return uri.Scheme == Uri.UriSchemeHttps &&
                string.Equals(uri.Host, "drivers.amd.com", StringComparison.OrdinalIgnoreCase);
        }
    }
}
