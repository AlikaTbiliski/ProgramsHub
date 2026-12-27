using System;

namespace ProgramsHub
{
    public sealed class ProgramItem
    {
        public ProgramItem(
            string name, string category, string fileName, string downloadUrl,
            string iconFileName = null, string latestDownloadUrl = null,
            string latestReleaseRepository = null, string latestReleaseAssetPattern = null,
            string latestReleaseIndexUrl = null, bool isNvidiaDriver = false,
            bool isAmdDriver = false)
        {
            bool hasReleaseSource =
                !string.IsNullOrWhiteSpace(latestReleaseRepository) ||
                !string.IsNullOrWhiteSpace(latestReleaseIndexUrl);
            if (hasReleaseSource != !string.IsNullOrWhiteSpace(latestReleaseAssetPattern) ||
                (!string.IsNullOrWhiteSpace(latestReleaseRepository) &&
                 !string.IsNullOrWhiteSpace(latestReleaseIndexUrl)))
                throw new ArgumentException(
                    "Configure exactly one latest-release source with its asset pattern.");

            Name = name;
            Category = category;
            FileName = fileName;
            DownloadUrl = downloadUrl;
            IconFileName = iconFileName;
            LatestDownloadUrl = latestDownloadUrl;
            LatestReleaseRepository = latestReleaseRepository;
            LatestReleaseAssetPattern = latestReleaseAssetPattern;
            LatestReleaseIndexUrl = latestReleaseIndexUrl;
            IsNvidiaDriver = isNvidiaDriver;
            IsAmdDriver = isAmdDriver;
        }

        public string Name { get; private set; }
        public string Category { get; private set; }
        public string FileName { get; private set; }
        public string DownloadUrl { get; private set; }
        public string IconFileName { get; private set; }
        public string LatestDownloadUrl { get; private set; }
        public string LatestReleaseRepository { get; private set; }
        public string LatestReleaseAssetPattern { get; private set; }
        public string LatestReleaseIndexUrl { get; private set; }
        public bool IsNvidiaDriver { get; private set; }
        public bool IsAmdDriver { get; private set; }

        public bool SupportsLatestDownload
        {
            get
            {
                return !string.IsNullOrWhiteSpace(LatestDownloadUrl) ||
                    !string.IsNullOrWhiteSpace(LatestReleaseRepository) ||
                    !string.IsNullOrWhiteSpace(LatestReleaseIndexUrl);
            }
        }
    }
}
