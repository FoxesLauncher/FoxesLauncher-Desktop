using System.ComponentModel;
using System.Diagnostics;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Platform;

/// <summary>
/// 扫描本机常见的 JDK/JRE 安装位置，并通过 <c>java -XshowSettings:properties -version</c> 探测版本。
/// 不使用注册表或 Windows 专属 API，三平台共用同一套候选路径与探测流程。
/// </summary>
public sealed class JavaRuntimeProvider : IJavaRuntimeProvider
{
    private const int MaxCandidates = 48;
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(8);

    private readonly IAppPaths _paths;
    private readonly ILogger<JavaRuntimeProvider> _logger;

    public JavaRuntimeProvider(IAppPaths paths, ILogger<JavaRuntimeProvider> logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public Task<IReadOnlyList<JavaRuntime>> DiscoverAsync(CancellationToken cancellationToken = default) =>
        // 候选枚举、File.Exists 与进程启动都是同步 I/O；整体放到线程池，避免调用方（Avalonia UI 线程）被阻塞。
        Task.Run(() => DiscoverCoreAsync(cancellationToken), cancellationToken);

    private async Task<IReadOnlyList<JavaRuntime>> DiscoverCoreAsync(CancellationToken cancellationToken)
    {
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        var candidates = EnumerateCandidates()
            .Select(TryNormalize)
            .Where(path => path is not null && File.Exists(path))
            .Select(path => path!)
            .Distinct(comparer)
            .Take(MaxCandidates)
            .ToList();

        var runtimes = new List<JavaRuntime>();

        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var runtime = await ProbeAsync(candidate, cancellationToken).ConfigureAwait(false);
            if (runtime is not null)
                runtimes.Add(runtime);
        }

        _logger.LogInformation("Java 探测完成：{CandidateCount} 个候选中发现 {RuntimeCount} 个可用运行时", candidates.Count, runtimes.Count);
        return runtimes;
    }

    public Task<JavaRuntime?> ProbeAsync(string executablePath, CancellationToken cancellationToken = default) =>
        Task.Run(() => ProbeCoreAsync(executablePath, cancellationToken), cancellationToken);

    private async Task<JavaRuntime?> ProbeCoreAsync(string executablePath, CancellationToken cancellationToken)
    {
        var fullPath = TryNormalize(executablePath);
        if (fullPath is null || !File.Exists(fullPath))
            return null;

        var startInfo = new ProcessStartInfo
        {
            FileName = fullPath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("-XshowSettings:properties");
        startInfo.ArgumentList.Add("-version");

        using var process = new Process { StartInfo = startInfo };

        try
        {
            if (!process.Start())
                return null;

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(ProbeTimeout);

            var stdoutTask = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(timeout.Token);

            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);

            var stdout = await stdoutTask.ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);

            var runtime = JavaVersionOutputParser.Parse(stdout + Environment.NewLine + stderr, fullPath);
            if (runtime is null)
            {
                _logger.LogDebug("无法从输出中解析 Java 版本：{JavaPath}", fullPath);
            }

            return runtime;
        }
        catch (OperationCanceledException)
        {
            TryKill(process);

            if (cancellationToken.IsCancellationRequested)
                throw;

            _logger.LogDebug("探测 Java 超时：{JavaPath}", fullPath);
            return null;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            _logger.LogDebug(exception, "无法探测 Java：{JavaPath}", fullPath);
            return null;
        }
    }

    private IEnumerable<string> EnumerateCandidates()
    {
        var executableName = OperatingSystem.IsWindows() ? "java.exe" : "java";

        // 启动器自己下载到数据目录的 Java 排在前面，避免被系统里大量候选挤出 MaxCandidates 上限。
        foreach (var path in EnumerateManagedCandidates(_paths.DataDirectory, executableName))
            yield return path;

        foreach (var path in FromEnvironment(executableName))
            yield return path;

        foreach (var path in FromSystemLocations(executableName))
            yield return path;

        foreach (var path in FromMinecraftRuntime(_paths.DefaultGameDirectory, executableName))
            yield return path;
    }

    /// <summary>
    /// 启动器数据目录下安装的 Java 运行时候选。布局为 &lt;data&gt;/java/&lt;component&gt;/bin/&lt;exe&gt;（另兼容 macOS 的 Contents/Home）。
    /// 安装过程中的 .staging-* 临时目录会被忽略。
    /// </summary>
    internal static IEnumerable<string> EnumerateManagedCandidates(string dataDirectory, string executableName)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory))
            yield break;

        var javaRoot = Path.Combine(dataDirectory, LauncherRules.ManagedJavaDirectoryName);
        if (!Directory.Exists(javaRoot))
            yield break;

        foreach (var directory in SafeEnumerateDirectories(javaRoot))
        {
            var name = Path.GetFileName(directory);
            if (name.StartsWith('.'))
                continue;

            yield return Path.Combine(directory, "bin", executableName);
            yield return Path.Combine(directory, "Contents", "Home", "bin", executableName);
        }
    }

    private static IEnumerable<string> FromEnvironment(string executableName)
    {
        foreach (var variable in new[] { "JAVA_HOME", "JDK_HOME" })
        {
            var home = Environment.GetEnvironmentVariable(variable);
            if (string.IsNullOrWhiteSpace(home))
                continue;

            yield return Path.Combine(home.Trim().Trim('"'), "bin", executableName);
        }

        var pathVariable = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathVariable))
            yield break;

        foreach (var entry in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var directory = entry.Trim().Trim('"');
            if (directory.Length > 0)
                yield return Path.Combine(directory, executableName);
        }
    }

    private static IEnumerable<string> FromSystemLocations(string executableName)
    {
        if (OperatingSystem.IsWindows())
        {
            var roots = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            };

            foreach (var root in roots.Where(root => !string.IsNullOrWhiteSpace(root)))
            {
                foreach (var vendor in new[]
                         {
                             "Java", "Eclipse Adoptium", "Eclipse Foundation", "Microsoft", "Zulu", "BellSoft",
                             "Amazon Corretto", "Azul", "OpenJDK", "JetBrains"
                         })
                {
                    foreach (var directory in SafeEnumerateDirectories(Path.Combine(root, vendor)))
                        yield return Path.Combine(directory, "bin", executableName);
                }

                yield return Path.Combine(root, "Android", "Android Studio", "jbr", "bin", executableName);
            }

            foreach (var root in roots.Where(root => !string.IsNullOrWhiteSpace(root)))
            {
                var launcherRuntime = Path.Combine(root, "Minecraft Launcher", "runtime");
                foreach (var path in FindJavaUnderRuntime(launcherRuntime, executableName))
                    yield return path;
            }

            yield break;
        }

        if (OperatingSystem.IsMacOS())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            foreach (var root in new[]
                     {
                         "/Library/Java/JavaVirtualMachines",
                         Path.Combine(home, "Library", "Java", "JavaVirtualMachines"),
                         "/System/Library/Java/JavaVirtualMachines"
                     })
            {
                foreach (var directory in SafeEnumerateDirectories(root))
                    yield return Path.Combine(directory, "Contents", "Home", "bin", executableName);
            }

            foreach (var root in new[] { "/opt/homebrew/opt", "/usr/local/opt" })
            {
                foreach (var directory in SafeEnumerateDirectories(root, "openjdk*"))
                    yield return Path.Combine(directory, "bin", executableName);
            }

            yield return "/Applications/Android Studio.app/Contents/jbr/Contents/Home/bin/java";
            yield break;
        }

        var unixHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var directories = new List<string>();

        foreach (var root in new[] { "/usr/lib/jvm", "/usr/lib64/jvm", "/usr/java" })
        {
            directories.AddRange(SafeEnumerateDirectories(root).Select(directory => Path.Combine(directory, "bin", executableName)));
        }

        foreach (var root in new[]
                 {
                     Path.Combine(unixHome, ".jdks"),
                     Path.Combine(unixHome, ".sdkman", "candidates", "java"),
                     "/usr/local/sdkman/candidates/java"
                 })
        {
            directories.AddRange(SafeEnumerateDirectories(root).Select(directory => Path.Combine(directory, "bin", executableName)));
        }

        directories.Add("/usr/local/android-studio/jbr/bin/java");
        directories.Add("/opt/android-studio/jbr/bin/java");
        directories.Add("/opt/java/openjdk/bin/java");

        foreach (var directory in directories)
            yield return directory;
    }

    private IEnumerable<string> FromMinecraftRuntime(string gameDirectory, string executableName)
    {
        var runtimeRoot = Path.Combine(gameDirectory, "runtime");
        foreach (var path in FindJavaUnderRuntime(runtimeRoot, executableName))
            yield return path;
    }

    private static IEnumerable<string> FindJavaUnderRuntime(string runtimeRoot, string executableName)
    {
        if (!Directory.Exists(runtimeRoot))
            yield break;

        string[] files;
        try
        {
            files = Directory.GetFiles(runtimeRoot, executableName, SearchOption.AllDirectories);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            yield break;
        }

        foreach (var file in files)
        {
            if (string.Equals(Path.GetFileName(Path.GetDirectoryName(file)), "bin", StringComparison.OrdinalIgnoreCase))
                yield return file;
        }
    }

    private static IEnumerable<string> SafeEnumerateDirectories(string root, string pattern = "*")
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            return [];

        try
        {
            return Directory.GetDirectories(root, pattern);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return [];
        }
    }

    private static string? TryNormalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        try
        {
            var expanded = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            return Path.GetFullPath(expanded);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // 进程可能已经自行退出。
        }
    }
}
