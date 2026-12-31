using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ProgramsHub
{
    public static class PciHardwareIdService
    {
        private const string PciIdsUrl = "https://pci-ids.ucw.cz/v2.2/pci.ids";
        private static readonly HttpClient Http = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ProgramsHub/1.0");
            return client;
        }

        public static async Task<string> ResolveGpuNameAsync(
            string hardwareId, CancellationToken cancellationToken)
        {
            PciHardwareId ids;
            if (!TryParseHardwareId(hardwareId, out ids))
                return null;

            string cachePath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ProgramsHub", "pci.ids");
            string cachedDatabase = null;
            if (File.Exists(cachePath))
            {
                try
                {
                    cachedDatabase = await Task.Run(
                        () => File.ReadAllText(cachePath), cancellationToken);
                    string cachedName = ResolveGpuName(cachedDatabase, ids);
                    if (!string.IsNullOrWhiteSpace(cachedName))
                        return cachedName;
                }
                catch (Exception ex) when (
                    ex is IOException ||
                    ex is UnauthorizedAccessException ||
                    ex is OperationCanceledException)
                {
                    if (ex is OperationCanceledException)
                        throw;
                    Debug.WriteLine("Could not read the cached PCI ID database: " + ex.Message);
                }
            }

            string database = await DownloadDatabaseAsync(cancellationToken);
            string resolvedName = ResolveGpuName(database, ids);
            if (string.IsNullOrWhiteSpace(resolvedName) &&
                !string.IsNullOrWhiteSpace(cachedDatabase))
                resolvedName = ResolveGpuName(cachedDatabase, ids);

            try
            {
                await SaveDatabaseAsync(cachePath, database, cancellationToken);
            }
            catch (Exception ex) when (
                ex is IOException ||
                ex is UnauthorizedAccessException ||
                ex is ArgumentException)
            {
                Debug.WriteLine("Could not cache the PCI ID database: " + ex.Message);
            }
            if (!string.IsNullOrWhiteSpace(resolvedName))
                return resolvedName;

            throw new InvalidOperationException(
                "The PCI ID database does not contain a model name for hardware ID " +
                hardwareId + ".");
        }

        private static bool TryParseHardwareId(string hardwareId, out PciHardwareId ids)
        {
            ids = null;
            if (string.IsNullOrWhiteSpace(hardwareId))
                return false;

            Match match = Regex.Match(
                hardwareId,
                @"VEN_(?<vendor>[0-9A-F]{4})&DEV_(?<device>[0-9A-F]{4})",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success)
                return false;

            string vendor = match.Groups["vendor"].Value.ToLowerInvariant();
            if (vendor != "10de" && vendor != "1002")
                return false;

            Match subsystem = Regex.Match(
                hardwareId, @"SUBSYS_(?<subsystem>[0-9A-F]{8})",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            ids = new PciHardwareId(
                vendor,
                match.Groups["device"].Value.ToLowerInvariant(),
                subsystem.Success
                    ? subsystem.Groups["subsystem"].Value.ToLowerInvariant()
                    : null);
            return true;
        }

        private static string ResolveGpuName(string database, PciHardwareId ids)
        {
            if (string.IsNullOrWhiteSpace(database))
                return null;

            string targetSubsystemVendor = ids.Subsystem == null
                ? null
                : ids.Subsystem.Substring(4, 4);
            string targetSubsystemDevice = ids.Subsystem == null
                ? null
                : ids.Subsystem.Substring(0, 4);

            string deviceName = null;
            string subsystemName = null;
            bool inTargetVendor = false;
            bool inTargetDevice = false;
            string[] lines = database.Split(new[] { '\n' }, StringSplitOptions.None);
            foreach (string rawLine in lines)
            {
                string line = rawLine.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#')
                    continue;

                if (line[0] != '\t')
                {
                    Match vendorMatch = Regex.Match(
                        line, @"^(?<id>[0-9A-F]{4})\s+(?<name>.+)$",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    inTargetVendor = vendorMatch.Success &&
                        string.Equals(vendorMatch.Groups["id"].Value, ids.Vendor,
                            StringComparison.OrdinalIgnoreCase);
                    inTargetDevice = false;
                    if (!inTargetVendor && deviceName != null)
                        break;
                    continue;
                }

                if (!inTargetVendor)
                    continue;

                if (line.StartsWith("\t\t", StringComparison.Ordinal))
                {
                    if (!inTargetDevice || targetSubsystemVendor == null)
                        continue;

                    Match subdeviceMatch = Regex.Match(
                        line,
                        @"^\t\t(?<vendor>[0-9A-F]{4})\s+(?<device>[0-9A-F]{4})\s+(?<name>.+)$",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    if (subdeviceMatch.Success &&
                        string.Equals(subdeviceMatch.Groups["vendor"].Value,
                            targetSubsystemVendor, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(subdeviceMatch.Groups["device"].Value,
                            targetSubsystemDevice, StringComparison.OrdinalIgnoreCase))
                    {
                        subsystemName = subdeviceMatch.Groups["name"].Value.Trim();
                        break;
                    }

                    continue;
                }

                Match deviceMatch = Regex.Match(
                    line, @"^\t(?<id>[0-9A-F]{4})\s+(?<name>.+)$",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                inTargetDevice = deviceMatch.Success &&
                    string.Equals(deviceMatch.Groups["id"].Value, ids.Device,
                        StringComparison.OrdinalIgnoreCase);
                if (inTargetDevice)
                    deviceName = deviceMatch.Groups["name"].Value.Trim();
            }

            string preferredName = ContainsGpuModel(subsystemName)
                ? subsystemName
                : deviceName;
            return ExtractMarketingName(ids.Vendor, preferredName);
        }

        private static bool ContainsGpuModel(string name)
        {
            return !string.IsNullOrWhiteSpace(name) &&
                (name.IndexOf("GeForce", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 name.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static string ExtractMarketingName(string vendor, string description)
        {
            if (string.IsNullOrWhiteSpace(description))
                return null;

            string keyword = vendor == "10de" ? "GeForce" : "Radeon";
            int start = description.IndexOf(keyword, StringComparison.OrdinalIgnoreCase);
            if (start < 0)
                return null;

            int end = description.IndexOf(']', start);
            if (end < 0)
                end = description.Length;
            return description.Substring(start, end - start).Trim();
        }

        private static async Task<string> DownloadDatabaseAsync(
            CancellationToken cancellationToken)
        {
            using (HttpResponseMessage response = await Http.GetAsync(
                PciIdsUrl, HttpCompletionOption.ResponseContentRead, cancellationToken))
            {
                response.EnsureSuccessStatusCode();
                string database = await response.Content.ReadAsStringAsync();
                if (database.IndexOf("\n10de ", StringComparison.OrdinalIgnoreCase) < 0 ||
                    database.IndexOf("\n1002 ", StringComparison.OrdinalIgnoreCase) < 0)
                    throw new InvalidDataException(
                        "The downloaded PCI ID database is incomplete.");
                return database;
            }
        }

        private static async Task SaveDatabaseAsync(
            string cachePath, string database, CancellationToken cancellationToken)
        {
            string directory = Path.GetDirectoryName(cachePath);
            string temporaryPath = cachePath + ".part";
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                Directory.CreateDirectory(directory);
                File.WriteAllText(temporaryPath, database);
                if (File.Exists(cachePath))
                    File.Replace(temporaryPath, cachePath, null);
                else
                    File.Move(temporaryPath, cachePath);
            }, cancellationToken);
        }

        private sealed class PciHardwareId
        {
            public PciHardwareId(string vendor, string device, string subsystem)
            {
                Vendor = vendor;
                Device = device;
                Subsystem = subsystem;
            }

            public string Vendor { get; private set; }
            public string Device { get; private set; }
            public string Subsystem { get; private set; }
        }
    }
}
