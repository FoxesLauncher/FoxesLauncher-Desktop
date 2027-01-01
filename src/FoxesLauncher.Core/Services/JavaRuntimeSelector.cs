using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Services;

/// <summary>
/// 从探测到的 Java 运行时中为版本挑选最合适的一个。
/// </summary>
public static class JavaRuntimeSelector
{
    /// <summary>
    /// 没有主版本要求时：优先 64 位，再选最高主版本。
    /// 有主版本要求时：在满足要求（主版本 ≥ 要求）的运行时中，优先 64 位；64 位候选中优先主版本完全一致，
    /// 否则选择高于要求的最小主版本。若没有任何 64 位满足要求，再使用 32 位候选（同样先精确、再最小更高版本）。
    /// 若所有运行时都低于要求，则回退到最高版本（由启动后端拒绝自动启动并给出提示）。
    /// </summary>
    public static JavaRuntime? Select(IReadOnlyList<JavaRuntime> runtimes, int? requiredMajor = null)
    {
        ArgumentNullException.ThrowIfNull(runtimes);

        var usable = runtimes
            .Where(runtime => runtime.MajorVersion > 0 && !string.IsNullOrWhiteSpace(runtime.ExecutablePath))
            .ToList();

        if (usable.Count == 0)
            return null;

        if (requiredMajor is not > 0)
            return OrderByArchitectureThenMajorDescending(usable)[0];

        var required = requiredMajor.Value;
        var satisfying = usable.Where(runtime => runtime.MajorVersion >= required).ToList();

        if (satisfying.Count == 0)
            return OrderByArchitectureThenMajorDescending(usable)[0];

        var satisfying64Bit = satisfying.Where(runtime => runtime.Is64Bit).ToList();
        var pool = satisfying64Bit.Count > 0 ? satisfying64Bit : satisfying;

        // 精确主版本优先；只有 32 位精确版本时，若存在更新的 64 位运行时，上面的选择会优先 64 位，
        // 避免 32 位 JVM 的堆上限导致无法使用用户配置的内存。
        var exact = pool
            .Where(runtime => runtime.MajorVersion == required)
            .OrderBy(runtime => runtime.ExecutablePath, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();

        if (exact is not null)
            return exact;

        return pool
            .OrderBy(runtime => runtime.MajorVersion)
            .ThenBy(runtime => runtime.ExecutablePath, StringComparer.OrdinalIgnoreCase)
            .First();
    }

    private static List<JavaRuntime> OrderByArchitectureThenMajorDescending(List<JavaRuntime> runtimes) =>
        runtimes
            .OrderByDescending(runtime => runtime.Is64Bit)
            .ThenByDescending(runtime => runtime.MajorVersion)
            .ThenBy(runtime => runtime.ExecutablePath, StringComparer.OrdinalIgnoreCase)
            .ToList();
}
