namespace VirtualDiskInspector.Core;

public static class AppInfo
{
    /// <summary>Product version (all projects share it via Directory.Build.props), e.g. "0.7.0".</summary>
    public static string Version { get; } = typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? "?";
}
