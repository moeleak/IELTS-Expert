namespace IELTSExpert.Core;

/// <summary>Describes how far a download is.</summary>
public static class DownloadProgressText
{
    extension(DownloadProgress progress)
    {
        /// <summary>Such as "120 MB / 3.21 GB".</summary>
        public string Amount => $"{CoreMethods.FileSize((long)progress.Received)} / {CoreMethods.FileSize((long)progress.Total)}";
    }
}
