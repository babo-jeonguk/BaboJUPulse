using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

internal static class SettingsGuardSyntax
{
    internal static void AssertInvocationNotInsideLock(
        string source,
        string methodName,
        string invocationName)
    {
        var method = SettingsContractSyntax.FindMethod(
            CSharpSyntaxTree.ParseText(source).GetRoot(),
            methodName);
        var invocation = method.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Single(candidate => SettingsContractSyntax.InvocationName(candidate) == invocationName);
        Assert.DoesNotContain(
            invocation.Ancestors().OfType<LockStatementSyntax>(),
            _ => true);
    }
}
