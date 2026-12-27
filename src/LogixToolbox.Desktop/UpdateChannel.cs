namespace LogixToolbox.Desktop;

// Replaced by the release pipeline before compiling each installer.
// The checked-in defaults remain Stable, preserving existing stable installations.
internal static class UpdateChannel
{
    internal const string Name = "stable";
    internal const string ReleaseTag = "v0.4.1";
    internal static bool IsBeta => Name == "beta";
    internal static string DisplayName => IsBeta ? "Beta" : "Stable";
    internal static string SdkWorkerSubfolder => IsBeta ? "LogixToolbox-Beta" : "LogixToolbox";
}
