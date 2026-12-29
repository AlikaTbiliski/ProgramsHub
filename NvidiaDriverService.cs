using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

namespace ProgramsHub
{
    public sealed class NvidiaDriverRelease
    {
        internal NvidiaDriverRelease(
            string name, string version, string releaseDate, string fileSize,
            string driverType, string fileName, Uri downloadUri)
        {
            Name = name;
            Version = version;
            ReleaseDate = releaseDate;
            FileSize = fileSize;
            DriverType = driverType;
            FileName = fileName;
            DownloadUri = downloadUri;
        }

        public string Name { get; private set; }
        public string Version { get; private set; }
        public string ReleaseDate { get; private set; }
        public string FileSize { get; private set; }
        public string FileName { get; private set; }
        public Uri DownloadUri { get; private set; }
        public string DriverType { get; private set; }
    }

    public static class NvidiaDriverService
    {
        private const string LookupBaseUrl =
            "https://www.nvidia.com/Download/API/lookupValueSearch.aspx";
        private const string DriverLookupUrl =
            "https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php";
        private static readonly HttpClient Http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30)
        };

        public static async Task<IList<NvidiaDriverRelease>> GetCompatibleReleasesAsync(
            string gpuName, int operatingSystemId, bool studioDriver,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(gpuName))
                throw new ArgumentException("An NVIDIA GPU name is required.", "gpuName");
            if (gpuName.IndexOf("GeForce", StringComparison.OrdinalIgnoreCase) < 0)
                throw new InvalidOperationException(
                    "Automatic driver lookup currently supports NVIDIA GeForce GPUs.");

            Match model = Regex.Match(
                gpuName,
                @"\b(?:(?<family>RTX|GTX|GT|MX)\s*(?<number>[0-9]{3,4})|(?<number>[0-9]{3,4})(?<mobile>MX|M))\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!model.Success)
                throw new InvalidOperationException(
                    "Could not identify the GeForce model from Windows' adapter name: " + gpuName);

            string seriesName = GetSeriesName(gpuName, model);
            IList<NvidiaLookupValue> seriesValues = await GetLookupValuesAsync(
                2, 1, cancellationToken);
            NvidiaLookupValue series = seriesValues.FirstOrDefault(value =>
                string.Equals(value.Name, seriesName, StringComparison.OrdinalIgnoreCase));
            if (series == null &&
                seriesName.EndsWith(" (Notebooks)", StringComparison.OrdinalIgnoreCase))
            {
                string singularNotebookName = seriesName.Substring(
                    0, seriesName.Length - "(Notebooks)".Length) + "(Notebook)";
                series = seriesValues.FirstOrDefault(value =>
                    string.Equals(
                        value.Name, singularNotebookName,
                        StringComparison.OrdinalIgnoreCase));
            }
            if (series == null)
                throw new InvalidOperationException(
                    "NVIDIA's driver catalog does not list the detected GPU series (" +
                    seriesName + ").");

            int seriesId;
            if (!int.TryParse(
                series.Value, NumberStyles.None, CultureInfo.InvariantCulture,
                out seriesId))
                throw new InvalidOperationException(
                    "NVIDIA returned an invalid identifier for the detected GPU series.");

            IList<NvidiaLookupValue> products = await GetLookupValuesAsync(
                3, seriesId, cancellationToken);
            string normalizedModel = NormalizeGpuModel(gpuName);
            NvidiaLookupValue product = products.FirstOrDefault(value =>
                string.Equals(
                    NormalizeGpuModel(value.Name), normalizedModel,
                    StringComparison.OrdinalIgnoreCase));
            if (product == null)
                throw new InvalidOperationException(
                    "NVIDIA's driver catalog does not list the detected GPU model (" +
                    gpuName + ").");

            string query = DriverLookupUrl +
                "?func=DriverManualLookup&psid=" + Uri.EscapeDataString(series.Value) +
                "&pfid=" + Uri.EscapeDataString(product.Value) +
                "&osID=" + operatingSystemId.ToString(CultureInfo.InvariantCulture) +
                "&languageCode=1033&beta=0" +
                (studioDriver ? string.Empty : "&isWHQL=1") +
                "&dch=1&upCRD=" + (studioDriver ? "1" : "0") +
                "&qnf=0&sort1=1&numberOfResults=500";
            NvidiaDriverLookupResponse response =
                await GetDriverLookupAsync(query, cancellationToken);
            if (response == null || response.Drivers == null ||
                response.Drivers.Length == 0)
                throw new InvalidOperationException(
                    "NVIDIA returned no compatible " +
                    (studioDriver ? "Studio" : "WHQL Game Ready") +
                    " driver versions.");

            var releases = new List<NvidiaDriverRelease>();
            foreach (NvidiaDriverEntry entry in response.Drivers)
            {
                NvidiaDriverInfo info = entry == null ? null : entry.DownloadInfo;
                if (info == null ||
                    string.IsNullOrWhiteSpace(info.Version) ||
                    (!studioDriver &&
                     !string.Equals(info.IsWHQL, "1", StringComparison.Ordinal)) ||
                    string.Equals(info.IsBeta, "1", StringComparison.Ordinal) ||
                    string.IsNullOrWhiteSpace(info.DownloadUrl))
                    continue;

                Uri downloadUri;
                if (!Uri.TryCreate(info.DownloadUrl, UriKind.Absolute, out downloadUri) ||
                    !IsTrustedNvidiaDownload(downloadUri))
                    continue;

                string fileName = Path.GetFileName(downloadUri.LocalPath);
                if (string.IsNullOrWhiteSpace(fileName) ||
                    !fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    continue;

                string releaseName = Uri.UnescapeDataString(
                    info.Name ?? (studioDriver
                        ? "NVIDIA Studio Driver"
                        : "GeForce Game Ready Driver"));
                releases.Add(new NvidiaDriverRelease(
                    releaseName,
                    info.Version.Trim(),
                    info.ReleaseDateTime ?? string.Empty,
                    info.DownloadUrlFileSize ?? string.Empty,
                    releaseName,
                    fileName,
                    downloadUri));
            }

            if (releases.Count == 0)
                throw new InvalidOperationException(
                    "NVIDIA returned no usable compatible " +
                    (studioDriver ? "Studio" : "WHQL Game Ready") + " installers.");

            return releases;
        }

        private static string GetSeriesName(string gpuName, Match model)
        {
            int modelNumber = int.Parse(
                model.Groups["number"].Value, CultureInfo.InvariantCulture);
            string family = model.Groups["family"].Value.ToUpperInvariant();
            bool isNotebook = family == "MX" || model.Groups["mobile"].Success ||
                gpuName.IndexOf("laptop", StringComparison.OrdinalIgnoreCase) >= 0 ||
                gpuName.IndexOf("notebook", StringComparison.OrdinalIgnoreCase) >= 0 ||
                Regex.IsMatch(
                    gpuName,
                    @"\b" + Regex.Escape(model.Groups["number"].Value) + @"M\b",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            int generation;
            string seriesPrefix;
            if (family == "RTX")
            {
                generation = modelNumber / 100;
                seriesPrefix = "GeForce RTX ";
            }
            else if (family == "MX")
            {
                generation = (modelNumber / 100) * 100;
                seriesPrefix = "GeForce MX";
            }
            else if (family == "GTX" && modelNumber >= 1600 && modelNumber < 1700)
            {
                generation = 16;
                seriesPrefix = "GeForce GTX ";
            }
            else
            {
                generation = modelNumber >= 9000
                    ? 9
                    : modelNumber >= 1000
                        ? modelNumber / 100
                        : (modelNumber / 100) * 100;
                bool mobileSeries = isNotebook &&
                    model.Groups["number"].Value.Length == 3 &&
                    generation >= 600 && generation <= 900;
                seriesPrefix = "GeForce ";
                if (mobileSeries)
                    generation = generation / 100 * 100;
                string mobileSuffix = mobileSeries ? "M" : string.Empty;
                string legacySeries = seriesPrefix +
                    generation.ToString(CultureInfo.InvariantCulture) +
                    mobileSuffix + " Series";
                return isNotebook
                    ? legacySeries + " (Notebooks)"
                    : legacySeries;
            }

            string name = seriesPrefix +
                generation.ToString(CultureInfo.InvariantCulture) + " Series";
            return isNotebook ? name + " (Notebooks)" : name;
        }

        private static string NormalizeGpuModel(string value)
        {
            value = Regex.Replace(
                value, @"\b(NVIDIA|GEFORCE|LAPTOP|NOTEBOOK|MOBILE|GPU)\b",
                string.Empty, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            value = Regex.Replace(
                value, @"\bWITH\s+MAX-Q\s+DESIGN\b|\bMAX-Q\s+DESIGN\b",
                string.Empty, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return Regex.Replace(value, @"[^A-Za-z0-9]", string.Empty)
                .ToUpperInvariant();
        }

        private static async Task<IList<NvidiaLookupValue>> GetLookupValuesAsync(
            int typeId, int parentId, CancellationToken cancellationToken)
        {
            string url = LookupBaseUrl + "?TypeID=" +
                typeId.ToString(CultureInfo.InvariantCulture) + "&ParentID=" +
                parentId.ToString(CultureInfo.InvariantCulture);
            using (HttpResponseMessage response = await Http.GetAsync(url, cancellationToken))
            {
                response.EnsureSuccessStatusCode();
                using (Stream stream = await response.Content.ReadAsStreamAsync())
                using (XmlReader reader = XmlReader.Create(stream, new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null
                }))
                {
                    XDocument document = XDocument.Load(reader);
                    return document.Descendants("LookupValue")
                        .Select(element => new NvidiaLookupValue
                        {
                            Name = (string)element.Element("Name"),
                            Value = (string)element.Element("Value")
                        })
                        .Where(value =>
                            !string.IsNullOrWhiteSpace(value.Name) &&
                            !string.IsNullOrWhiteSpace(value.Value))
                        .ToList();
                }
            }
        }

        private static async Task<NvidiaDriverLookupResponse> GetDriverLookupAsync(
            string url, CancellationToken cancellationToken)
        {
            using (HttpResponseMessage response = await Http.GetAsync(url, cancellationToken))
            {
                response.EnsureSuccessStatusCode();
                using (Stream stream = await response.Content.ReadAsStreamAsync())
                {
                    var serializer =
                        new DataContractJsonSerializer(typeof(NvidiaDriverLookupResponse));
                    return serializer.ReadObject(stream) as NvidiaDriverLookupResponse;
                }
            }
        }

        private static bool IsTrustedNvidiaDownload(Uri uri)
        {
            return uri.Scheme == Uri.UriSchemeHttps &&
                (string.Equals(uri.Host, "nvidia.com", StringComparison.OrdinalIgnoreCase) ||
                 uri.Host.EndsWith(".nvidia.com", StringComparison.OrdinalIgnoreCase));
        }

        private sealed class NvidiaLookupValue
        {
            public string Name { get; set; }
            public string Value { get; set; }
        }

        [DataContract]
        private sealed class NvidiaDriverLookupResponse
        {
            [DataMember(Name = "IDS")]
            public NvidiaDriverEntry[] Drivers { get; set; }
        }

        [DataContract]
        private sealed class NvidiaDriverEntry
        {
            [DataMember(Name = "downloadInfo")]
            public NvidiaDriverInfo DownloadInfo { get; set; }
        }

        [DataContract]
        private sealed class NvidiaDriverInfo
        {
            [DataMember(Name = "Name")]
            public string Name { get; set; }

            [DataMember(Name = "Version")]
            public string Version { get; set; }

            [DataMember(Name = "ReleaseDateTime")]
            public string ReleaseDateTime { get; set; }

            [DataMember(Name = "DownloadURL")]
            public string DownloadUrl { get; set; }

            [DataMember(Name = "DownloadURLFileSize")]
            public string DownloadUrlFileSize { get; set; }

            [DataMember(Name = "IsWHQL")]
            public string IsWHQL { get; set; }

            [DataMember(Name = "IsBeta")]
            public string IsBeta { get; set; }
        }
    }
}
