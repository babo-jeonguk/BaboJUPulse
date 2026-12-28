using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

namespace BaboJUPulse.Core.Tests;

public sealed class GpuInstanceParserTests
{
    [Fact]
    public void ParsesEngineInstanceWithFullLuidAndMetadata()
    {
        var name = "pid_1234_luid_0x00000003_0x89ABCDEF_phys_1_eng_2_engtype_VideoProcessing";

        var parsed = GpuEngineInstanceParser.TryParse(name, out var instance);

        Assert.True(parsed);
        Assert.Equal(name, instance.InstanceName);
        Assert.Equal(1234U, instance.ProcessId);
        Assert.Equal(new GpuLuid(0x89ABCDEF, 0x00000003), instance.Luid);
        Assert.Equal(1U, instance.PhysicalNode);
        Assert.Equal(2U, instance.EngineIndex);
        Assert.Equal("VideoProcessing", instance.EngineType);
    }

    [Fact]
    public void PreservesEngineTypeWithUnderscoresAsMetadata()
    {
        var name = "pid_1_luid_0x00000000_0x00000001_phys_0_eng_0_engtype_GDI_Render";

        var parsed = GpuEngineInstanceParser.TryParse(name, out var instance);

        Assert.True(parsed);
        Assert.Equal("GDI_Render", instance.EngineType);
    }

    [Theory]
    [InlineData("")]
    [InlineData("pid_1_luid_0x00000000_0x00000001_phys_0_eng_0")]
    [InlineData("pid_1_luid_0x00000000_0x00000001_phys_0_eng_0_engtype")]
    [InlineData("process_1_luid_0x00000000_0x00000001_phys_0_eng_0_engtype_3D")]
    [InlineData("pid_x_luid_0x00000000_0x00000001_phys_0_eng_0_engtype_3D")]
    [InlineData("pid_1_luid_0xGGGGGGGG_0x00000001_phys_0_eng_0_engtype_3D")]
    [InlineData("pid_1_luid_0x00000000_0x00000001_phys_x_eng_0_engtype_3D")]
    [InlineData("pid_1_luid_0x00000000_0x00000001_phys_0_eng_x_engtype_3D")]
    [InlineData("pid_1_luid_0x00000000_0x00000001_phys_0_eng_0_other_3D")]
    public void RejectsMalformedEngineInstances(string name)
    {
        Assert.False(GpuEngineInstanceParser.TryParse(name, out _));
    }

    [Fact]
    public void ParsesMemoryInstanceWithNonzeroHighLuidPart()
    {
        var name = "luid_0x00000003_0x89ABCDEF_phys_2";

        var parsed = GpuMemoryInstanceParser.TryParse(name, out var instance);

        Assert.True(parsed);
        Assert.Equal(name, instance.InstanceName);
        Assert.Equal(new GpuLuid(0x89ABCDEF, 0x00000003), instance.Luid);
        Assert.Equal(2U, instance.PhysicalNode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("luid_0x00000000_0x00000001_phys")]
    [InlineData("luid_0x00000000_0x00000001_phys_0_part_0")]
    [InlineData("luid_0x00000000_0x00000001_phys_x")]
    [InlineData("adapter_00000000_00000001_phys_0")]
    [InlineData("luid_0x00000000_0x00000001_phys_0_")]
    public void RejectsMalformedMemoryInstances(string name)
    {
        Assert.False(GpuMemoryInstanceParser.TryParse(name, out _));
    }
}
