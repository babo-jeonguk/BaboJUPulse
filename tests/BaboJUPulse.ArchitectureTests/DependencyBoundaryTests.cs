using ArchUnitNET.Domain;
using ArchUnitNET.Fluent;
using ArchUnitNET.Fluent.Extensions;
using ArchUnitNET.Loader;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using static ArchUnitNET.Fluent.Slices.SliceRuleDefinition;

namespace BaboJUPulse.ArchitectureTests;

/// <summary>
/// ADR-0002's ArchUnitNET trigger applies now that the walking skeleton has a
/// separate pure production assembly. These tests protect the inward dependency
/// direction that lets the metric and sampling logic run without Windows or WPF.
/// </summary>
public sealed class DependencyBoundaryTests
{
    private static readonly Architecture CoreArchitecture = new ArchLoader()
        .LoadAssemblies(typeof(CpuUtilizationTracker).Assembly)
        .Build();

    public static TheoryData<string> ProviderAdapterNamespaces => new(
        "BaboJUPulse.Core.Providers.Antigravity",
        "BaboJUPulse.Core.Providers.ClaudeCode",
        "BaboJUPulse.Core.Providers.Codex",
        "BaboJUPulse.Core.Providers.OpenCodeGo");

    [Fact]
    public void CoreDoesNotDependOnWindowsUiOrInterop()
    {
        var rule = Types().That().ResideInNamespaceOrBelow("BaboJUPulse.Core")
            .Should().NotDependOnAny(
                Types().That().ResideInNamespaceOrBelow("System.Windows")
                    .Or().ResideInNamespaceOrBelow("System.Windows.Forms")
                    .Or().ResideInNamespaceOrBelow("System.Drawing")
                    .Or().ResideInNamespaceOrBelow("System.Runtime.InteropServices"));

        var violations = rule.Evaluate(CoreArchitecture);
        Assert.True(violations.All(result => result.Passed), violations.ToErrorMessage());
    }

    [Fact]
    public void CoreNamespacesAreFreeOfCycles()
    {
        var rule = Slices().Matching("BaboJUPulse.Core.(*)")
            .Should().BeFreeOfCycles();

        var violations = rule.Evaluate(CoreArchitecture);
        Assert.True(violations.All(result => result.Passed), violations.ToErrorMessage());
    }

    [Theory]
    [MemberData(nameof(ProviderAdapterNamespaces))]
    public void SharedPresentationDoesNotDependOnProviderAdapters(string adapterNamespace)
    {
        var adapterTypes = Types().That().ResideInNamespaceOrBelow(adapterNamespace);
        Assert.NotEmpty(adapterTypes.GetObjects(CoreArchitecture));

        var rule = Types().That().ResideInNamespaceOrBelow("BaboJUPulse.Core.Presentation")
            .Should().NotDependOnAny(adapterTypes);

        var violations = rule.Evaluate(CoreArchitecture);
        Assert.True(violations.All(result => result.Passed), violations.ToErrorMessage());
    }

    [Theory]
    [MemberData(nameof(ProviderAdapterNamespaces))]
    public void SharedAccountLifecycleDoesNotDependOnProviderAdapters(string adapterNamespace)
    {
        var adapterTypes = Types().That().ResideInNamespaceOrBelow(adapterNamespace);
        Assert.NotEmpty(adapterTypes.GetObjects(CoreArchitecture));

        var accountTypes = Types().That().ResideInNamespaceOrBelow("BaboJUPulse.Core.SharedDomain.Accounts");
        Assert.NotEmpty(accountTypes.GetObjects(CoreArchitecture));

        var rule = accountTypes
            .Should().NotDependOnAny(adapterTypes);

        var violations = rule.Evaluate(CoreArchitecture);
        Assert.True(violations.All(result => result.Passed), violations.ToErrorMessage());
    }
}
