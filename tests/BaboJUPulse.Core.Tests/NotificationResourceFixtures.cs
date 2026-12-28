using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;

namespace BaboJUPulse.Core.Tests;

internal static class NotificationResourceFixtures
{
    /// <summary>
    /// Publishes a high reading for one resource. An unusable one keeps a retained sample or
    /// has no percentage, and leaves the other GPU values unusable too.
    /// </summary>
    internal static void PublishResource(
        this NotificationDeliveryHarness harness,
        string resource,
        bool usable)
    {
        var now = harness.Clock.Now;
        switch (resource)
        {
            case "cpu":
                var cpu = new CpuUtilizationSample(95, now);
                harness.Delivery.PublishCpu(
                    usable ? CpuUtilizationReading.Available(cpu) : CpuUtilizationReading.Failed(cpu));
                break;
            case "ram":
                var ram = new RamUsageSample(95, 100, now);
                harness.Delivery.PublishRam(
                    usable ? RamUsageReading.Available(ram) : RamUsageReading.Failed(ram));
                break;
            default:
                harness.Delivery.PublishGpu(CreateGpuReading(resource, usable, now));
                break;
        }
    }

    private static GpuMetricsReading CreateGpuReading(string resource, bool usable, DateTimeOffset now)
    {
        const GpuUnavailableReason Reason = GpuUnavailableReason.QueryFailed;
        var utilization = new GpuUtilizationSample(95, now);
        return new GpuMetricsReading(
            "Adapter",
            resource == "gpu" && usable
                ? GpuUtilizationReading.Available(utilization)
                : GpuUtilizationReading.Unavailable(Reason, utilization),
            resource == "dedicated"
                ? GpuDedicatedMemoryReading.Available(new GpuDedicatedMemorySample(95, usable ? 100UL : 0UL, now))
                : GpuDedicatedMemoryReading.Unavailable(Reason, new GpuDedicatedMemorySample(95, 100, now)),
            GpuSharedMemoryReading.Available(new GpuSharedMemorySample(95, now)));
    }
}
