using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

internal static class SourceSyntaxContracts
{
    internal static int CountEventSubscriptions(string source, string eventName)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        return root.DescendantNodes()
            .OfType<AssignmentExpressionSyntax>()
            .Count(assignment =>
                IsAssignmentKind(assignment) &&
                assignment.Left is MemberAccessExpressionSyntax member &&
                member.Name.Identifier.ValueText == eventName);
    }

    internal static void AssertSingleHostSubscription(
        string source,
        string eventName,
        string addReceiver,
        string removeReceiver,
        string handler)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var assignments = root.DescendantNodes()
            .OfType<AssignmentExpressionSyntax>()
            .Where(assignment =>
                IsAssignmentKind(assignment) &&
                assignment.Left is MemberAccessExpressionSyntax member &&
                member.Name.Identifier.ValueText == eventName)
            .ToArray();

        Assert.Equal(2, assignments.Length);
        var additions = assignments
            .Where(assignment => assignment.IsKind(SyntaxKind.AddAssignmentExpression))
            .ToArray();
        var removals = assignments
            .Where(assignment => assignment.IsKind(SyntaxKind.SubtractAssignmentExpression))
            .ToArray();
        var addition = Assert.Single(additions);
        var removal = Assert.Single(removals);
        AssertSubscription(addition, addReceiver, handler);
        AssertUnconditionalInConstructor(addition);
        AssertSubscription(removal, removeReceiver, handler);
    }

    internal static int CountEventInvocations(string source, string eventName)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        return root.DescendantNodes()
            .OfType<ConditionalAccessExpressionSyntax>()
            .Count(access =>
                access.Expression is IdentifierNameSyntax identifier &&
                identifier.Identifier.ValueText == eventName &&
                access.WhenNotNull is InvocationExpressionSyntax invocation &&
                invocation.Expression is MemberBindingExpressionSyntax binding &&
                binding.Name.Identifier.ValueText == "Invoke");
    }

    internal static void AssertThemeAttachedBeforeShowDialog(string hostName, string source)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var methods = root.DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .ToArray();
        var shows = 0;
        foreach (var method in methods)
        {
            var methodShows = method.DescendantNodes()
                .OfType<InvocationExpressionSyntax>()
                .Where(IsShowDialog)
                .ToArray();
            if (methodShows.Length == 0)
            {
                continue;
            }

            var attachments = method.DescendantNodes()
                .OfType<InvocationExpressionSyntax>()
                .Where(IsThemeAttachment)
                .ToArray();
            foreach (var show in methodShows)
            {
                var showReceiver = ShowReceiver(show);
                Assert.NotNull(showReceiver);
                var matching = attachments
                    .Where(attachment =>
                        string.Equals(
                            AttachmentReceiver(attachment),
                            showReceiver,
                            StringComparison.Ordinal))
                    .ToArray();
                var attachmentNode = Assert.Single(matching);
                Assert.True(
                    attachmentNode.SpanStart < show.SpanStart,
                    $"{hostName} must attach the dialog theme before ShowDialog on the same receiver.");
                var attachBlock = (attachmentNode.Parent as ExpressionStatementSyntax)?.Parent as BlockSyntax;
                var showBlock = show.Ancestors().OfType<BlockSyntax>().FirstOrDefault();
                Assert.True(
                    attachBlock is not null &&
                    showBlock is not null &&
                    (attachBlock == showBlock || attachBlock.Span.Contains(showBlock.Span)),
                    $"{hostName} must attach the dialog theme on the same path as ShowDialog.");
                shows++;
            }
        }

        Assert.True(shows > 0, $"{hostName} must show at least one dialog.");
    }

    private static void AssertUnconditionalInConstructor(AssignmentExpressionSyntax assignment)
    {
        var constructor = Assert.IsType<ConstructorDeclarationSyntax>(
            assignment.FirstAncestorOrSelf<MemberDeclarationSyntax>());
        Assert.NotNull(constructor.Body);
        SettingsBindingSyntax.AssertDirectMemberStatement(assignment, constructor.Body);
    }

    private static void AssertSubscription(
        AssignmentExpressionSyntax assignment,
        string receiver,
        string handler)
    {
        var member = Assert.IsType<MemberAccessExpressionSyntax>(assignment.Left);
        var receiverName = Assert.IsType<IdentifierNameSyntax>(member.Expression).Identifier.ValueText;
        var handlerName = Assert.IsType<IdentifierNameSyntax>(assignment.Right).Identifier.ValueText;
        Assert.Equal(receiver, receiverName);
        Assert.Equal(handler, handlerName);
    }

    private static bool IsAssignmentKind(AssignmentExpressionSyntax assignment) =>
        assignment.IsKind(SyntaxKind.AddAssignmentExpression) ||
        assignment.IsKind(SyntaxKind.SubtractAssignmentExpression);

    private static bool IsShowDialog(InvocationExpressionSyntax invocation) =>
        invocation.Expression is MemberAccessExpressionSyntax member &&
        member.Name.Identifier.ValueText == "ShowDialog";

    private static bool IsThemeAttachment(InvocationExpressionSyntax invocation) =>
        AttachmentReceiver(invocation) is not null;

    private static string? AttachmentReceiver(InvocationExpressionSyntax invocation)
    {
        var name = invocation.Expression switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            _ => null,
        };
        if (name is not ("attachDialogTheme" or "_attachDialogTheme") ||
            invocation.ArgumentList.Arguments.Count != 1 ||
            invocation.ArgumentList.Arguments[0].Expression is not IdentifierNameSyntax receiver)
        {
            return null;
        }

        return receiver.Identifier.ValueText;
    }

    private static string? ShowReceiver(InvocationExpressionSyntax invocation) =>
        invocation.Expression is MemberAccessExpressionSyntax member &&
        member.Expression is IdentifierNameSyntax receiver
            ? receiver.Identifier.ValueText
            : null;
}
