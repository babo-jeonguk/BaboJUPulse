namespace GpuMetricsProbe;

public static class SchemaOutput
{
    public static void PrintArraySchema(string label, PdhArrayResult array, bool includeTypes)
    {
        if (!array.IsSuccess)
        {
            Console.WriteLine(
                $"schema.{label}.array: status=0x{array.Status:X8} ({PdhStatus.Describe(array.Status)}) failure=\"{array.Failure}\"");
            return;
        }

        int valid = array.Items.Count(item => GpuAggregation.IsValidStatus(item.Status));
        int invalid = array.Items.Count - valid;
        Console.WriteLine(
            $"schema.{label}.array: items={array.ItemCount} valid={valid} invalid={invalid} bufferBytes={array.BufferSize}");

        if (includeTypes)
        {
            var types = new SortedSet<string>(StringComparer.Ordinal);
            int malformed = 0;
            foreach (PdhFormattedItem item in array.Items)
            {
                if (EngineInstanceParser.TryParse(item.Name, out EngineInstance instance))
                {
                    types.Add(instance.EngineType.Length == 0 ? "(empty)" : instance.EngineType);
                }
                else
                {
                    malformed++;
                }
            }

            Console.WriteLine(
                $"schema.engine.types: {string.Join(", ", types)} malformed={malformed}");
        }
    }

    public static void PrintLocalizationAndFailureChecks()
    {
        PdhQuery? testQuery = null;
        uint openStatus = PdhQuery.TryOpen(out testQuery);
        try
        {
            if (openStatus != PdhStatus.Success || testQuery is null)
            {
                Console.WriteLine($"schema.localization: testQueryOpenFailed=0x{openStatus:X8}");
                return;
            }

            uint gpuViaLocalized = testQuery.AddLocalizedCounter(
                @"\GPU Engine(*)\Utilization Percentage",
                out _);
            uint processorViaEnglish = testQuery.AddEnglishCounter(
                @"\Processor(_Total)\% Processor Time",
                out _);
            uint processorViaLocalized = testQuery.AddLocalizedCounter(
                @"\Processor(_Total)\% Processor Time",
                out _);
            uint missingCounter = testQuery.AddEnglishCounter(
                @"\GPU Engine(*)\DefinitelyNotACounter",
                out _);
            uint missingObject = testQuery.AddLocalizedCounter(
                @"\NoSuchGpuObject(*)\NoSuchCounter",
                out _);

            Console.WriteLine(
                $"schema.localization.gpuViaLocalizedApi=0x{gpuViaLocalized:X8} ({PdhStatus.Describe(gpuViaLocalized)})");
            Console.WriteLine(
                $"schema.localization.processorViaEnglishApi=0x{processorViaEnglish:X8} ({PdhStatus.Describe(processorViaEnglish)})");
            Console.WriteLine(
                $"schema.localization.processorViaLocalizedApi=0x{processorViaLocalized:X8} ({PdhStatus.Describe(processorViaLocalized)})");
            Console.WriteLine(
                $"schema.failure.missingCounter=0x{missingCounter:X8} ({PdhStatus.Describe(missingCounter)})");
            Console.WriteLine(
                $"schema.failure.missingObject=0x{missingObject:X8} ({PdhStatus.Describe(missingObject)})");
        }
        finally
        {
            testQuery?.Dispose();
        }
    }
}
