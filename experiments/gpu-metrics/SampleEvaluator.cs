namespace GpuMetricsProbe;

internal static class SampleEvaluator
{
    internal static List<AdapterSample> Evaluate(GpuSample sample, IReadOnlyList<AdapterInfo> adapters)
    {
        var results = new List<AdapterSample>(adapters.Count);
        foreach (AdapterInfo adapter in adapters)
        {
            if (adapter.IsSoftware)
            {
                results.Add(new AdapterSample(
                    adapter.Index,
                    null,
                    "software adapter excluded",
                    null,
                    "software adapter excluded"));
                continue;
            }

            if (sample.CollectStatus != PdhStatus.Success)
            {
                results.Add(new AdapterSample(
                    adapter.Index,
                    null,
                    "query collection failed",
                    null,
                    "query collection failed"));
                continue;
            }

            AdapterUtilization? utilization = null;
            string? utilizationReason = null;
            if (sample.MalformedEngineInstances > 0)
            {
                utilizationReason = "malformed engine instance names";
            }
            else
            {
                utilization = GpuAggregation.AggregateBusiestEngine(
                    adapter.Luid,
                    sample.EngineReadings,
                    out utilizationReason);
            }

            AdapterMemory? memory = null;
            string? memoryReason = null;
            if (sample.MalformedMemoryInstances > 0)
            {
                memoryReason = "malformed memory instance names";
            }
            else
            {
                memory = GpuAggregation.AggregateAdapterMemory(
                    adapter.Luid,
                    sample.MemoryReadings,
                    adapter.DedicatedVideoMemory,
                    out memoryReason);
            }

            results.Add(new AdapterSample(
                adapter.Index,
                utilization,
                utilizationReason,
                memory,
                memoryReason));
        }

        return results;
    }
}
