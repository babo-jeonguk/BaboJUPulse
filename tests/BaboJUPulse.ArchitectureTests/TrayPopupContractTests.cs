using System.Xml.Linq;

namespace BaboJUPulse.ArchitectureTests;

/// <summary>
/// Source-contract checks for the Tray Popup shell. The WPF application assembly cannot
/// run in the portable test process, so these protect the semantic theme usage, meter
/// instantiation rules, notice placement, accessible names, and code-behind behavior
/// that later slices and reviews depend on.
/// </summary>
[Trait("Category", "RepositoryPolicy")]
public sealed class TrayPopupContractTests
{
    private const string XamlPath = "src/BaboJUPulse/Tray/TrayPopup.xaml";
    private const string CodePath = "src/BaboJUPulse/Tray/TrayPopup.xaml.cs";
    private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void PopupUsesSemanticWindowAndDynamicThemeBrushes()
    {
        var text = TrackedFiles.ReadText(XamlPath);

        Assert.Contains("Style=\"{StaticResource PulseWindow}\"", text, StringComparison.Ordinal);
        Assert.Contains("Width=\"420\"", text, StringComparison.Ordinal);
        Assert.Contains("Height=\"720\"", text, StringComparison.Ordinal);
        Assert.Contains("WindowStyle=\"None\"", text, StringComparison.Ordinal);
        Assert.Contains("ResizeMode=\"NoResize\"", text, StringComparison.Ordinal);
        Assert.Contains("ShowInTaskbar=\"False\"", text, StringComparison.Ordinal);
        Assert.Contains("WindowStartupLocation=\"Manual\"", text, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.Name=\"BaboJUPulse Tray Popup\"", text, StringComparison.Ordinal);
        Assert.Contains("DynamicResource Brush.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("SystemColors.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("AllowsTransparency", text, StringComparison.Ordinal);

        var window = LoadXaml().Root;
        Assert.NotNull(window);
        Assert.Null(window.Attribute("MinWidth"));
        Assert.Null(window.Attribute("MinHeight"));
    }

    [Fact]
    public void ProgressBarsAreOnlyInstantiatedInsideHasMeterTemplates()
    {
        var document = LoadXaml();
        var progressBars = document.Descendants()
            .Where(element => element.Name.LocalName == "ProgressBar")
            .ToList();

        Assert.Equal(2, progressBars.Count);
        foreach (var progressBar in progressBars)
        {
            var template = progressBar.Ancestors().FirstOrDefault(ancestor => ancestor.Name.LocalName == "DataTemplate");
            Assert.NotNull(template);

            var trigger = progressBar.Ancestors()
                .FirstOrDefault(ancestor => ancestor.Name.LocalName == "DataTrigger");
            Assert.NotNull(trigger);
            Assert.Equal("{Binding HasMeter}", trigger.Attribute("Binding")?.Value);
            Assert.Equal("True", trigger.Attribute("Value")?.Value);

            var value = progressBar.Attribute("Value")?.Value;
            Assert.NotNull(value);
            Assert.Contains("MeterPercent", value, StringComparison.Ordinal);
            Assert.Contains("Mode=OneWay", value, StringComparison.Ordinal);
        }

        var xaml = TrackedFiles.ReadText(XamlPath);
        Assert.DoesNotContain("Opacity", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void CollectionAndActionNoticesRemainOutsideConfiguredQuotaCard()
    {
        var document = LoadXaml();
        var configuredCard = document.Descendants()
            .Single(element => element.Attributes()
                .Any(attribute => attribute.Value.Contains("Quota.IsConfigured", StringComparison.Ordinal)));

        var collectionNotice = document.Descendants()
            .Single(element => element.Attribute("Text")?.Value == "{Binding AccountCollectionNoticeText}");
        var actionNotice = document.Descendants()
            .Single(element => element.Attribute("Text")?.Value == "{Binding Quota.NoticeText}");

        Assert.DoesNotContain(collectionNotice, configuredCard.Descendants());
        Assert.DoesNotContain(actionNotice, configuredCard.Descendants());

        var collectionNoticeContainer = collectionNotice.Ancestors()
            .First(ancestor => ancestor.Name.LocalName == "Border");
        var actionNoticeContainer = actionNotice.Ancestors()
            .First(ancestor => ancestor.Name.LocalName == "Border");
        Assert.Contains("HasAccountCollectionNotice", collectionNoticeContainer.Attribute("Visibility")?.Value, StringComparison.Ordinal);
        Assert.Contains("Quota.HasNotice", actionNoticeContainer.Attribute("Visibility")?.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void RequiredCommandsAccessibleNamesAndNamedControlsRemainIntact()
    {
        var document = LoadXaml();
        var elements = document.Descendants().ToList();

        var accessibleNames = elements
            .Select(element => element.Attribute("AutomationProperties.Name")?.Value)
            .Where(value => !string.IsNullOrEmpty(value))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var expected in new[]
                 {
                     "BaboJUPulse Tray Popup",
                     "Open display and account settings",
                     "Open notification settings",
                     "Open startup settings",
                     "Close BaboJUPulse",
                     "Add account",
                     "Refresh quota",
                     "Disable quota monitoring",
                     "Enable quota monitoring",
                     "Rebind account",
                     "Replace account key",
                     "Rename account alias",
                     "Remove account",
                     "More account actions",
                     "Configured accounts",
                 })
        {
            Assert.Contains(expected, accessibleNames);
        }

        var clickHandlers = elements
            .Select(element => element.Attribute("Click")?.Value)
            .Where(value => !string.IsNullOrEmpty(value))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var expected in new[]
                 {
                     "OnSettingsClick",
                     "OnNotificationsClick",
                     "OnStartupClick",
                     "OnCloseClick",
                     "OnAddAccountClick",
                     "OnRefreshQuotaClick",
                     "OnDisableAccountClick",
                     "OnEnableAccountClick",
                     "OnRebindAccountClick",
                     "OnReplaceKeyClick",
                     "OnRenameAccountClick",
                     "OnRemoveAccountClick",
                 })
        {
            Assert.Contains(expected, clickHandlers);
        }

        var namedElements = elements
            .Select(element => element.Attribute(XName.Get("Name", XamlNamespace))?.Value)
            .Where(value => !string.IsNullOrEmpty(value))
            .ToHashSet(StringComparer.Ordinal);
        Assert.Contains("CloseButton", namedElements);
        Assert.Contains("MoreActionsToggle", namedElements);

        var toolTips = elements
            .Select(element => element.Attribute("ToolTip")?.Value)
            .Where(value => !string.IsNullOrEmpty(value))
            .ToHashSet(StringComparer.Ordinal);
        Assert.Contains("Display and account settings", toolTips);
        Assert.Contains("Notification settings", toolTips);
        Assert.Contains("Startup settings", toolTips);
        Assert.Contains("Close", toolTips);
        Assert.Contains("Account actions", toolTips);
    }

    [Fact]
    public void AccountListUsesInlineListBoxInsideSingleVerticalScrollViewer()
    {
        var document = LoadXaml();
        var accountList = Assert.Single(document.Descendants(), element => element.Name.LocalName == "ListBox");
        Assert.Equal(
            "{StaticResource PulseInlineListBox}",
            accountList.Attribute("Style")?.Value);
        Assert.Equal(
            "{StaticResource PulseListBoxItem}",
            accountList.Attribute("ItemContainerStyle")?.Value);
        Assert.Equal("36", accountList.Attribute("MinHeight")?.Value);
        Assert.Null(accountList.Attribute("MaxHeight"));
        Assert.Null(accountList.Attribute("ScrollViewer.VerticalScrollBarVisibility"));
        Assert.Null(accountList.Attribute("ScrollViewer.HorizontalScrollBarVisibility"));

        var scrollViewers = document.Descendants()
            .Where(element => element.Name.LocalName == "ScrollViewer")
            .ToList();
        var scrollViewer = Assert.Single(scrollViewers);
        Assert.Equal("Auto", scrollViewer.Attribute("VerticalScrollBarVisibility")?.Value);
        Assert.Equal("Disabled", scrollViewer.Attribute("HorizontalScrollBarVisibility")?.Value);
    }

    [Fact]
    public void PopupCodeUses420By720DesiredSizeAndClosesMoreActionsSafely()
    {
        var source = TrackedFiles.ReadText(CodePath);
        var compact = Compact(source);

        Assert.Contains("privateconstdoubleDesiredWidth=420;", compact, StringComparison.Ordinal);
        Assert.Contains("privateconstdoubleDesiredHeight=720;", compact, StringComparison.Ordinal);

        var keyHandler = MethodBody(compact, "OnPreviewKeyDown");
        var escapeGuard = keyHandler.IndexOf("MoreActionsToggle.IsChecked==true", StringComparison.Ordinal);
        var closeMore = keyHandler.IndexOf("MoreActionsToggle.IsChecked=false", StringComparison.Ordinal);
        var focusMore = keyHandler.IndexOf("MoreActionsToggle.Focus()", StringComparison.Ordinal);
        var hidePopup = keyHandler.IndexOf("HidePopup()", StringComparison.Ordinal);
        Assert.True(escapeGuard >= 0, "Escape must check whether the more-actions strip is open.");
        Assert.True(closeMore > escapeGuard, "Escape must close the more-actions strip.");
        Assert.True(focusMore > closeMore, "Escape must return focus to the more-actions toggle.");
        Assert.True(hidePopup > focusMore, "Escape must only hide the popup after closing the strip.");
        Assert.Contains("e.Handled=true;", keyHandler, StringComparison.Ordinal);

        var hideBody = MethodBody(compact, "HidePopup");
        Assert.Contains("CloseMoreActions();", hideBody, StringComparison.Ordinal);

        foreach (var handler in new[]
                 {
                     "OnDisableAccountClick",
                     "OnEnableAccountClick",
                     "OnRebindAccountClick",
                     "OnReplaceKeyClick",
                     "OnRenameAccountClick",
                     "OnRemoveAccountClick",
                 })
        {
            Assert.Contains("CloseMoreActions();", MethodBody(compact, handler), StringComparison.Ordinal);
        }

        var accountListHandler = MethodBody(compact, "OnAccountListPropertyChanged");
        Assert.Contains("nameof(AccountListViewModel.SelectedAccount)", accountListHandler, StringComparison.Ordinal);
        Assert.Contains("CloseMoreActions();", accountListHandler, StringComparison.Ordinal);

        Assert.Contains("DataContextChanged+=OnDataContextChanged;", compact, StringComparison.Ordinal);
        Assert.Contains("Closed+=OnClosed;", compact, StringComparison.Ordinal);
        Assert.Contains("AccountList.PropertyChanged+=OnAccountListPropertyChanged;", compact, StringComparison.Ordinal);
        Assert.Contains("AccountList.PropertyChanged-=OnAccountListPropertyChanged;", compact, StringComparison.Ordinal);
        Assert.Contains("DataContextChanged-=OnDataContextChanged;", compact, StringComparison.Ordinal);
        Assert.Contains("Closed-=OnClosed;", compact, StringComparison.Ordinal);
    }

    private static XDocument LoadXaml() =>
        XDocument.Load(Path.Combine(RepositoryPaths.Root, XamlPath));

    private static string Compact(string text) =>
        string.Concat(text.Where(character => !char.IsWhiteSpace(character)));

    private static string MethodBody(string compactSource, string methodName)
    {
        var signature = "void" + methodName + "(";
        var start = compactSource.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{methodName} was not found in the popup code-behind.");
        var openBrace = compactSource.IndexOf('{', start);
        Assert.True(openBrace >= 0, $"{methodName} does not have a body.");

        var depth = 0;
        for (var index = openBrace; index < compactSource.Length; index++)
        {
            if (compactSource[index] == '{')
            {
                depth++;
            }
            else if (compactSource[index] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return compactSource[(openBrace + 1)..index];
                }
            }
        }

        throw new InvalidOperationException($"{methodName} body was not terminated.");
    }
}
