namespace IPhoneMirror.App.Updater;

internal enum UpdateDownloadPhase
{
    Download,
    ConnectivityTest,
    ThroughputTest,
    Verification,
}

internal sealed record UpdateDownloadProgress(
    long BytesReceived, long? TotalBytes, double BytesPerSecond,
    UpdateDownloadPhase Phase = UpdateDownloadPhase.Download)
{
    internal double? Percentage => TotalBytes is > 0
        ? Math.Clamp(BytesReceived * 100.0 / TotalBytes.Value, 0, 100)
        : null;
}
