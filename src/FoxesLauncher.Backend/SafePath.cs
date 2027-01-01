namespace FoxesLauncher.Backend;

/// <summary>把相对路径解析到指定根目录下，并拒绝越界路径。供预检与资源下载共用。</summary>
internal static class SafePath
{
    public static string? ResolveUnder(string baseDirectory, string relativePath)
    {
        try
        {
            var root = Path.GetFullPath(baseDirectory);
            var fullPath = Path.GetFullPath(Path.Combine(root, relativePath));
            var rootWithSeparator = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

            return fullPath.StartsWith(rootWithSeparator, comparison) ? fullPath : null;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}
