using System.Xml.Linq;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class EnrollmentVisualContractTests
{
    private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly string[] EnrollmentDialogNames =
    [
        "CodexAccountDialog",
        "ClaudeCodeAccountDialog",
        "OpenCodeGoAccountDialog",
        "AntigravityAccountDialog",
    ];

    [Fact]
    public void EnrollmentDialogsShareSettingsAlignedChromeDetailsAndFooter()
    {
        var specs = new (string Dialog, string Title, string[] Labels, string[] Hints, string[] Chips)[]
        {
            (
                "CodexAccountDialog",
                "Add Codex account",
                ["Codex executable", "Codex home", "Account alias"],
                ["Select a Windows-native .exe.", "Required for additional accounts.", "Choose a recognizable label."],
                ["Required", "Optional"]),
            (
                "ClaudeCodeAccountDialog",
                "Add Claude Code account",
                ["Claude Code configuration directory", "Account alias"],
                ["Choose your CLAUDE_CONFIG_DIR directory.", "Label, not subscription identity."],
                ["Required"]),
            (
                "OpenCodeGoAccountDialog",
                "Add OpenCode Go account",
                ["Account alias", "OpenCode Go API key"],
                ["Label, not workspace identity.", "Prefer restricted Usage: Read."],
                ["Required"]),
            (
                "AntigravityAccountDialog",
                "Add Antigravity account",
                ["Account alias", "Antigravity CLI executable"],
                ["Choose a recognizable label.", "Browse for the signed executable."],
                ["Required", "Read-only"]),
        };

        foreach (var spec in specs)
        {
            AssertEnrollmentDialog(spec);
        }
    }

    [Fact]
    public void EnrollmentStylesReuseSettingsAndProvideNeutralChrome()
    {
        var styles = XDocument.Parse(ReadDialogResource("EnrollmentStyles.xaml"));
        var stylesText = ReadDialogResource("EnrollmentStyles.xaml");
        Assert.Contains(
            "Source=\"/BaboJUPulse;component/Tray/SettingsStyles.xaml\"",
            stylesText,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Status.Caution", stylesText, StringComparison.Ordinal);
        Assert.DoesNotContain("Icon.Warning", stylesText, StringComparison.Ordinal);
        Assert.DoesNotContain("StaticResource Brush.", stylesText, StringComparison.Ordinal);
        Assert.DoesNotContain("SystemColors.", stylesText, StringComparison.Ordinal);
        Assert.DoesNotContain("#", stylesText, StringComparison.Ordinal);
        AssertStylesHaveKeys(styles);
        foreach (var key in RequiredStyleKeys)
        {
            Assert.Contains(
                styles.Descendants(),
                element => element.Attribute(XName.Get("Key", XamlNamespace))?.Value == key);
        }

        AssertStyleTokens(styles);
        AssertDetailsExpanderStyle(styles);
        AssertProviderListFocusTrigger(styles);
    }

    [Fact]
    public void EnrollmentPresentationIconKeysResolveInThemeDictionaries()
    {
        var styles = XDocument.Parse(ReadDialogResource("EnrollmentStyles.xaml"));
        var icons = XDocument.Parse(
            TrackedFiles.ReadText("src/BaboJUPulse/Themes/Icons.xaml"));
        var geometryKeys = GeometryKeys(styles)
            .Concat(GeometryKeys(icons))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var id in new[] { "codex", "claude-code", "opencode-go", "antigravity" })
        {
            var presentation = EnrollmentPresentation.Describe(new ProviderId(id), id, id);
            Assert.Contains(presentation.ProviderIconKey, geometryKeys);
            foreach (var fact in presentation.Facts)
            {
                Assert.Contains(fact.IconKey, geometryKeys);
            }
        }
    }

    [Fact]
    public void EnrollmentDialogChromePreservesTransitionsFocusAndStatus()
    {
        var controller = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDialogController.cs");
        var back = SettingsContractSyntax.MethodBody(controller, "Back");
        Assert.Contains("_controls.Window.Hide();", back, StringComparison.Ordinal);
        Assert.DoesNotContain("DialogResult", back, StringComparison.Ordinal);
        Assert.Contains("DialogResult = true;", SettingsContractSyntax.MethodBody(controller, "Confirm"), StringComparison.Ordinal);
        Assert.Contains("DialogResult = false;", SettingsContractSyntax.MethodBody(controller, "Cancel"), StringComparison.Ordinal);
        Assert.Contains("EnrollmentStatusPresenter.ApplyReadiness(", controller, StringComparison.Ordinal);
        var showError = SettingsContractSyntax.MethodBody(controller, "ShowError");
        Assert.Contains("SettingsDialogAnnouncer.Announce(", showError, StringComparison.Ordinal);
        Assert.Contains("focusTarget.Focus();", showError, StringComparison.Ordinal);
        var inputChanged = SettingsContractSyntax.MethodBody(controller, "OnInputChanged");
        Assert.Contains("ClearError();", inputChanged, StringComparison.Ordinal);
        Assert.Contains("UpdateFooterState();", inputChanged, StringComparison.Ordinal);
        Assert.DoesNotContain("Details", SettingsContractSyntax.MethodBody(controller, "PrepareForShow"), StringComparison.Ordinal);

        var presenter = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentStatusPresenter.cs");
        Assert.Contains("Brush.Status.Critical.Fill", presenter, StringComparison.Ordinal);
        Assert.Contains("Brush.Text.Accent", presenter, StringComparison.Ordinal);
        Assert.Contains("Brush.Status.Healthy.Fill", presenter, StringComparison.Ordinal);
        Assert.DoesNotContain("Caution", presenter, StringComparison.Ordinal);

        var chrome = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDialogChrome.cs");
        Assert.Contains("e.Handled = true;", chrome, StringComparison.Ordinal);
        Assert.Contains("if (e.IsRepeat)", chrome, StringComparison.Ordinal);
        Assert.Contains("Key.Escape", chrome, StringComparison.Ordinal);
        Assert.Contains("DragMove()", chrome, StringComparison.Ordinal);
        Assert.Contains("FindAncestor<Button>", chrome, StringComparison.Ordinal);
        Assert.Contains("SettingsFocusCues.SuppressForProgrammaticFocus(_window);", chrome, StringComparison.Ordinal);
        var headerDrag = SettingsContractSyntax.MethodBody(chrome, "OnHeaderMouseLeftButtonDown");
        Assert.Contains("e.ChangedButton != MouseButton.Left", headerDrag, StringComparison.Ordinal);
        Assert.Contains("e.ClickCount != 1", headerDrag, StringComparison.Ordinal);
        Assert.Contains("e.LeftButton != MouseButtonState.Pressed", headerDrag, StringComparison.Ordinal);
        Assert.Contains("FindAncestor<Button>", headerDrag, StringComparison.Ordinal);
        Assert.Contains("catch (InvalidOperationException exception)", headerDrag, StringComparison.Ordinal);
        Assert.Contains("Trace.TraceWarning(", headerDrag, StringComparison.Ordinal);
        Assert.Contains("exception.GetType().Name", headerDrag, StringComparison.Ordinal);
        Assert.Contains("the dialog remains open", headerDrag, StringComparison.Ordinal);
    }

    [Fact]
    public void EnrollmentDialogControllerDetachesInputHandlersOnFinalCloseAndGuardsDuplicates()
    {
        var controller = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDialogController.cs");
        Assert.Contains("_window.Closed += OnWindowClosed;", controller, StringComparison.Ordinal);
        var attachText = SettingsContractSyntax.MethodBody(controller, "AttachText");
        Assert.Contains("_detached || _textBoxes.Contains(textBox)", attachText, StringComparison.Ordinal);
        Assert.Contains("_textBoxes.Add(textBox);", attachText, StringComparison.Ordinal);
        Assert.Contains("textBox.TextChanged += OnTextChanged;", attachText, StringComparison.Ordinal);
        var attachPassword = SettingsContractSyntax.MethodBody(controller, "AttachPassword");
        Assert.Contains("_detached || _passwordBoxes.Contains(passwordBox)", attachPassword, StringComparison.Ordinal);
        Assert.Contains("_passwordBoxes.Add(passwordBox);", attachPassword, StringComparison.Ordinal);
        Assert.Contains("passwordBox.PasswordChanged += OnPasswordChanged;", attachPassword, StringComparison.Ordinal);
        var attachConsent = SettingsContractSyntax.MethodBody(controller, "AttachConsent");
        Assert.Contains("_detached || _consentBoxes.Contains(checkBox)", attachConsent, StringComparison.Ordinal);
        Assert.Contains("_consentBoxes.Add(checkBox);", attachConsent, StringComparison.Ordinal);
        Assert.Contains("checkBox.Checked += OnConsentChanged;", attachConsent, StringComparison.Ordinal);
        Assert.Contains("checkBox.Unchecked += OnConsentChanged;", attachConsent, StringComparison.Ordinal);

        var detach = SettingsContractSyntax.MethodBody(controller, "Detach");
        Assert.Contains("if (_detached)", detach, StringComparison.Ordinal);
        Assert.Contains("textBox.TextChanged -= OnTextChanged;", detach, StringComparison.Ordinal);
        Assert.Contains("passwordBox.PasswordChanged -= OnPasswordChanged;", detach, StringComparison.Ordinal);
        Assert.Contains("checkBox.Checked -= OnConsentChanged;", detach, StringComparison.Ordinal);
        Assert.Contains("checkBox.Unchecked -= OnConsentChanged;", detach, StringComparison.Ordinal);
        Assert.Contains("_textBoxes.Clear();", detach, StringComparison.Ordinal);
        Assert.Contains("_passwordBoxes.Clear();", detach, StringComparison.Ordinal);
        Assert.Contains("_consentBoxes.Clear();", detach, StringComparison.Ordinal);
        var onClosed = SettingsContractSyntax.MethodBody(controller, "OnWindowClosed");
        Assert.Contains("_window.Closed -= OnWindowClosed;", onClosed, StringComparison.Ordinal);
        Assert.Contains("Detach();", onClosed, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "Detach(",
            SettingsContractSyntax.MethodBody(controller, "Back"),
            StringComparison.Ordinal);
        var prepare = SettingsContractSyntax.MethodBody(controller, "PrepareForShow");
        Assert.Equal(1, CountOccurrences(prepare, "UpdateFooterState();"));
        Assert.DoesNotContain("Detach(", prepare, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "Detach(",
            SettingsContractSyntax.MethodBody(controller, "Cancel"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void OpenCodeGoKeyBoundaryUsesSecurePasswordForReadinessAndClearsBuffer()
    {
        var input = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDialogInput.cs");
        var hasKey = SettingsContractSyntax.MethodBody(input, "HasOpenCodeKey");
        Assert.Contains("using var secret = keyBox.SecurePassword;", hasKey, StringComparison.Ordinal);
        Assert.Contains("return secret.Length > 0;", hasKey, StringComparison.Ordinal);
        Assert.DoesNotContain(".Password", hasKey, StringComparison.Ordinal);
        var copyKey = SettingsContractSyntax.MethodBody(input, "TryCopyOpenCodeKey");
        Assert.Contains("key = Encoding.UTF8.GetBytes(password);", copyKey, StringComparison.Ordinal);
        Assert.Contains("keyBox.Password = string.Empty;", copyKey, StringComparison.Ordinal);

        var openCode = TrackedFiles.ReadText("src/BaboJUPulse/Tray/OpenCodeGoAccountDialog.xaml.cs");
        var fields = SettingsContractSyntax.MethodText(openCode, "HasRequiredFields");
        Assert.Contains("EnrollmentDialogInput.HasOpenCodeKey(KeyPasswordBox)", fields, StringComparison.Ordinal);
        Assert.DoesNotContain(".Password", fields, StringComparison.Ordinal);
        Assert.Contains(
            "EnrollmentDialogInput.TryCopyOpenCodeKey(KeyPasswordBox, out key);",
            openCode,
            StringComparison.Ordinal);
    }

    [Fact]
    public void EnrollmentDialogsDelegateTransitionsAndPreserveStandaloneRebind()
    {
        foreach (var dialogName in EnrollmentDialogNames)
        {
            var source = TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{dialogName}.xaml.cs");
            Assert.Contains("SettingsFocusCues.Attach(this);", source, StringComparison.Ordinal);
            Assert.Contains("new EnrollmentDialogController(", source, StringComparison.Ordinal);
            Assert.Contains("EnrollmentDialogInput.Validate", source, StringComparison.Ordinal);
            Assert.DoesNotContain("DialogResult", source, StringComparison.Ordinal);
            var confirm = SettingsContractSyntax.MethodBody(source, "OnConfirmClick");
            Assert.True(
                confirm.IndexOf("if (!ValidateInput())", StringComparison.Ordinal) <
                confirm.IndexOf("_controller.Confirm();", StringComparison.Ordinal));
            Assert.Contains("_controller.Back();", source, StringComparison.Ordinal);
            var createController = SettingsContractSyntax.MethodBody(source, "CreateController");
            Assert.Equal(
                1,
                CountOccurrences(createController, "controller.AttachConsent(ConsentCheckBox);"));
            Assert.Contains("controller.UpdateFooterState();", createController, StringComparison.Ordinal);
        }

        var codex = TrackedFiles.ReadText("src/BaboJUPulse/Tray/CodexAccountDialog.xaml.cs");
        Assert.Contains(
            "I consent to start the selected Codex app server again and re-read quota for this account.",
            codex,
            StringComparison.Ordinal);
        Assert.Contains(
            "DetailsConsentText.Text = isRebind ? RebindConsent : presentation.FullConsent;",
            codex,
            StringComparison.Ordinal);
        Assert.Contains("ExecutablePathTextBox.IsReadOnly = isRebind;", codex, StringComparison.Ordinal);
        Assert.Contains("allowBack && !isRebind", codex, StringComparison.Ordinal);

        var flow = TrackedFiles.ReadText("src/BaboJUPulse/Tray/ProviderEnrollmentFlow.cs");
        Assert.Equal(4, CountOccurrences(flow, "allowBack: true"));
        Assert.DoesNotContain("MessageBox.Show", flow, StringComparison.Ordinal);
        Assert.Contains("EnrollmentDialogMessages.ConfirmReplaceKey(_owner)", flow, StringComparison.Ordinal);
        Assert.Contains(
            "await EnrollAsync(new ProviderId(configuration.ProviderId), cancellationToken)",
            flow,
            StringComparison.Ordinal);
        var messages = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDialogMessages.cs");
        Assert.Contains(
            "Replace this key? BaboJUPulse removes the current account, its protected key, and its saved observations, then asks for a new key and creates a new local account.",
            messages,
            StringComparison.Ordinal);
        Assert.Contains("BaboJUPulse never performs that action.", messages, StringComparison.Ordinal);
    }

    [Fact]
    public void AddAccountFlowUsesPortableCoordinatorAndFreshEligibility()
    {
        var coordinator = TrackedFiles.ReadText(
            "src/BaboJUPulse.Core/Presentation/AddAccountFlowCoordinator.cs");
        Assert.Equal(2, CountOccurrences(coordinator, "GetAvailabilityAsync(cancellationToken)"));
        Assert.Contains("ShowUnavailable(availability)", coordinator, StringComparison.Ordinal);
        Assert.Contains("ShowChooser(", coordinator, StringComparison.Ordinal);
        Assert.Contains("CreateEnrollmentDraft(providerId)", coordinator, StringComparison.Ordinal);
        Assert.Contains("EnrollAsync(selected.Value, draft, cancellationToken)", coordinator, StringComparison.Ordinal);
        Assert.Contains("draft.Cleanup();", coordinator, StringComparison.Ordinal);
        Assert.Contains("finally", coordinator, StringComparison.Ordinal);
        Assert.DoesNotContain("Password", coordinator, StringComparison.Ordinal);

        var addFlow = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountAddFlow.cs");
        Assert.Contains("new AccountAddFlowHost(", addFlow, StringComparison.Ordinal);
        Assert.Contains("AddAccountFlowCoordinator.RunAsync(host, cancellationToken)", addFlow, StringComparison.Ordinal);
        Assert.DoesNotContain("GetAvailableProvidersAsync", addFlow, StringComparison.Ordinal);
        Assert.DoesNotContain("accountManager.EnrollAsync", addFlow, StringComparison.Ordinal);

        var host = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountAddFlowHost.cs");
        Assert.Contains("GetAvailableProvidersAsync(cancellationToken)", host, StringComparison.Ordinal);
        Assert.Contains("_accountManager", host, StringComparison.Ordinal);
        Assert.Contains("LoadAsync(cancellationToken)", host, StringComparison.Ordinal);
        Assert.Contains("AccountManager.DescribeUnavailableProviders(load)", host, StringComparison.Ordinal);
        Assert.Contains("EnrollmentPresentation.Project(choices)", host, StringComparison.Ordinal);
        Assert.Contains("new ProviderChooserDialog(choices, rememberedProvider)", host, StringComparison.Ordinal);
        Assert.Contains("_attachDialogTheme(dialog);", host, StringComparison.Ordinal);
        Assert.Contains("dialog.ShowDialog()", host, StringComparison.Ordinal);
        Assert.Contains("_enrollmentFlow.CreateAddDraft(providerId)", host, StringComparison.Ordinal);
        Assert.Contains("_enrollmentFlow", host, StringComparison.Ordinal);
        Assert.Contains("EnrollAddAsync(providerId, draft, cancellationToken)", host, StringComparison.Ordinal);
        Assert.Contains("_showAccountCollectionNotice(message)", host, StringComparison.Ordinal);

        var flow = TrackedFiles.ReadText("src/BaboJUPulse/Tray/ProviderEnrollmentFlow.cs");
        var createDraft = SettingsContractSyntax.MethodBody(flow, "CreateAddDraft");
        Assert.Contains("_attachDialogTheme(dialog);", createDraft, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowDialog", createDraft, StringComparison.Ordinal);
        var enrollAdd = SettingsContractSyntax.MethodBody(flow, "EnrollAddAsync");
        Assert.Contains("wpf.Window", enrollAdd, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowDialog", enrollAdd, StringComparison.Ordinal);
        Assert.Contains("new AntigravityAccountDialog(allowBack: true)", createDraft, StringComparison.Ordinal);
        Assert.Contains("new ClaudeCodeAccountDialog(allowBack: true)", createDraft, StringComparison.Ordinal);
        Assert.Contains("new CodexAccountDialog(isRebind: false, allowBack: true)", createDraft, StringComparison.Ordinal);
        Assert.Contains("new OpenCodeGoAccountDialog(allowBack: true)", createDraft, StringComparison.Ordinal);

        var draft = TrackedFiles.ReadText("src/BaboJUPulse/Tray/WpfEnrollmentDraft.cs");
        Assert.Contains("IAddAccountEnrollmentDraft", draft, StringComparison.Ordinal);
        Assert.Contains("_dialog.PrepareForShow();", draft, StringComparison.Ordinal);
        Assert.Contains("_window.ShowDialog()", draft, StringComparison.Ordinal);
        Assert.Contains("_window.Close();", draft, StringComparison.Ordinal);
        Assert.DoesNotContain("attachDialogTheme", draft, StringComparison.Ordinal);
        Assert.DoesNotContain("ThemeHelper", draft, StringComparison.Ordinal);
        Assert.DoesNotContain(".Password", draft, StringComparison.Ordinal);
        Assert.DoesNotContain("TryCopyKey", draft, StringComparison.Ordinal);
        Assert.DoesNotContain("KeyPasswordBox", draft, StringComparison.Ordinal);

        var workArea = TrackedFiles.ReadText("src/BaboJUPulse/Tray/DialogWorkArea.cs");
        Assert.Contains("States.TryAdd(window, state)", workArea, StringComparison.Ordinal);
        Assert.Contains("window.IsVisibleChanged +=", workArea, StringComparison.Ordinal);
        Assert.Contains("window.SizeChanged +=", workArea, StringComparison.Ordinal);
        Assert.Contains("window.DpiChanged +=", workArea, StringComparison.Ordinal);
        Assert.Contains("TrayPopupPositioner.CalculateCenteredForDialog(", workArea, StringComparison.Ordinal);
        var positioner = TrackedFiles.ReadText("src/BaboJUPulse/Tray/TrayPopupPositioner.cs");
        Assert.Contains("ResolveDialogMonitor(ownerHandle, dialogHandle)", positioner, StringComparison.Ordinal);
        Assert.Contains("CalculateCenteredOnMonitor(", positioner, StringComparison.Ordinal);
    }

    [Fact]
    public void AddAccountDiscoveryIsBoundedLocalAndKeepsRebindAndOpenCodeGoKeyOnly()
    {
        foreach (var (dialogName, attachMethod, targetField) in new[]
                 {
                     ("CodexAccountDialog", "AttachCodexDiscovery", "ExecutablePathTextBox"),
                     ("ClaudeCodeAccountDialog", "AttachClaudeCodeDiscovery", "ConfigDirectoryTextBox"),
                     ("AntigravityAccountDialog", "AttachAntigravityDiscovery", "ExecutablePathTextBox"),
                 })
        {
            var xaml = ReadDialogXaml(dialogName);
            var code = TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{dialogName}.xaml.cs");
            Assert.Contains("x:Name=\"CandidatePanel\"", xaml, StringComparison.Ordinal);
            Assert.Contains("x:Name=\"CandidateComboBox\"", xaml, StringComparison.Ordinal);
            Assert.Contains("Style=\"{StaticResource PulseComboBox}\"", xaml, StringComparison.Ordinal);
            Assert.Contains($"AutomationProperties.Name=\"Detected local path candidates\"", xaml, StringComparison.Ordinal);
            Assert.Contains($"Attach{attachMethod["Attach".Length..]}(", code, StringComparison.Ordinal);
            Assert.Contains($"_controller.{attachMethod}(", code, StringComparison.Ordinal);
            Assert.Contains("_controller.SetDiscoveryTargetFromBrowse(", code, StringComparison.Ordinal);
            Assert.Contains(targetField, code, StringComparison.Ordinal);
        }

        var codexXaml = ReadDialogXaml("CodexAccountDialog");
        Assert.Contains("x:Name=\"CodexHomeTextBox\"", codexXaml, StringComparison.Ordinal);
        var codexCode = TrackedFiles.ReadText("src/BaboJUPulse/Tray/CodexAccountDialog.xaml.cs");
        Assert.Contains("_controller.AttachCodexDiscovery(", codexCode, StringComparison.Ordinal);
        Assert.Contains("allowBack && !isRebind", codexCode, StringComparison.Ordinal);
        Assert.Contains("CodexHomeTextBox.Text = dialog.FolderName;", codexCode, StringComparison.Ordinal);
        var homeGuardIndex = codexCode.IndexOf("if (allowBack && !isRebind)", StringComparison.Ordinal);
        var homeTrackIndex = codexCode.IndexOf(
            "_controller.TrackCodexHomeConsentChange(CodexHomeTextBox);",
            StringComparison.Ordinal);
        Assert.True(homeGuardIndex >= 0 && homeTrackIndex > homeGuardIndex);

        foreach (var openCodeFile in new[]
                 {
                     "src/BaboJUPulse/Tray/OpenCodeGoAccountDialog.xaml",
                     "src/BaboJUPulse/Tray/OpenCodeGoAccountDialog.xaml.cs",
                 })
        {
            var text = TrackedFiles.ReadText(openCodeFile);
            Assert.DoesNotContain("CandidatePanel", text, StringComparison.Ordinal);
            Assert.DoesNotContain("CandidateComboBox", text, StringComparison.Ordinal);
            Assert.DoesNotContain("EnrollmentDiscovery", text, StringComparison.Ordinal);
        }

        var controller = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDialogController.cs");
        Assert.Contains("_discovery?.PrepareForShow();", controller, StringComparison.Ordinal);
        Assert.Contains("_discovery?.CancelDiscovery();", SettingsContractSyntax.MethodBody(controller, "Confirm"), StringComparison.Ordinal);
        Assert.Contains("_discovery?.CancelDiscovery();", SettingsContractSyntax.MethodBody(controller, "Back"), StringComparison.Ordinal);
        Assert.Contains("_discovery?.CancelDiscovery();", SettingsContractSyntax.MethodBody(controller, "Cancel"), StringComparison.Ordinal);
        Assert.Contains("TrackCodexHomeConsentChange(TextBox homeTextBox)", controller, StringComparison.Ordinal);
        Assert.Contains("_discovery?.TrackOptionalConsentField(homeTextBox)", controller, StringComparison.Ordinal);

        var view = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDiscoveryView.cs");
        Assert.Contains("EnrollmentPathDiscovery.DiscoverAsync(", view, StringComparison.Ordinal);
        Assert.Contains("_field.ApplyDiscovery(", view, StringComparison.Ordinal);
        Assert.Contains("_field.CancelDiscovery();", view, StringComparison.Ordinal);
        Assert.Contains("SetTargetFromBrowse", view, StringComparison.Ordinal);
        Assert.Contains("_consentCheckBox.IsChecked = false;", view, StringComparison.Ordinal);
        Assert.Contains("_field.NoteUserEdit(", view, StringComparison.Ordinal);
        Assert.Contains("TrackOptionalConsentField(TextBox textBox)", view, StringComparison.Ordinal);
        Assert.Contains("new EnrollmentConsentChangeTracker(textBox.Text)", view, StringComparison.Ordinal);
        Assert.Contains("tracker.Observe(textBox.Text)", view, StringComparison.Ordinal);
        Assert.Contains("consentField.TextChanged -= OnConsentFieldTextChanged;", view, StringComparison.Ordinal);
        Assert.DoesNotContain("Process.", view, StringComparison.Ordinal);
        Assert.DoesNotContain("File.Read", view, StringComparison.Ordinal);
        Assert.DoesNotContain("Credential", view, StringComparison.Ordinal);
    }

    private static readonly string[] RequiredStyleKeys =
    [
        "EnrollmentWindowBorder",
        "EnrollmentHeaderBar",
        "EnrollmentHeaderTile",
        "EnrollmentHeaderTitle",
        "EnrollmentCloseIconButton",
        "EnrollmentSectionTitle",
        "EnrollmentChip",
        "EnrollmentFieldLabel",
        "EnrollmentFieldHint",
        "EnrollmentProviderListBox",
        "EnrollmentProviderListItem",
        "EnrollmentNoticeCard",
        "EnrollmentFactIconPath",
        "EnrollmentDetailBody",
        "EnrollmentDetailsChevron",
        "EnrollmentDetailsExpander",
        "EnrollmentDetailsHeaderToggle",
        "EnrollmentFooterBar",
        "EnrollmentBackButton",
        "EnrollmentStatusText",
        "EnrollmentFactTemplate",
        "EnrollmentDetailBlockTemplate",
    ];

    private static void AssertEnrollmentDialog(
        (string Dialog, string Title, string[] Labels, string[] Hints, string[] Chips) spec)
    {
        var document = LoadDialogXaml(spec.Dialog);
        AssertEnrollmentWindow(document, spec.Dialog, spec.Title);
        var elements = document.Descendants().ToList();
        AssertEnrollmentTextCopy(elements, spec);
        AssertEnrollmentChrome(elements);
        AssertConsentAccessibleName(spec.Dialog, elements);
        AssertAllFieldControlsAccessible(elements);
        AssertEnrollmentDetailsContract(elements);
        AssertEnrollmentFooterContract(elements);
        AssertDialogSpecificControls(spec.Dialog, document);
    }

    private static void AssertEnrollmentWindow(XDocument document, string dialogName, string title)
    {
        var root = document.Root;
        Assert.NotNull(root);
        Assert.Equal("740", root.Attribute("Width")?.Value);
        Assert.Equal("Height", root.Attribute("SizeToContent")?.Value);
        Assert.Equal("None", root.Attribute("WindowStyle")?.Value);
        Assert.Equal("NoResize", root.Attribute("ResizeMode")?.Value);
        Assert.Equal("False", root.Attribute("ShowInTaskbar")?.Value);
        Assert.Equal("CenterScreen", root.Attribute("WindowStartupLocation")?.Value);
        Assert.Equal(title, root.Attribute("Title")?.Value);
        Assert.Equal(title, root.Attribute("AutomationProperties.Name")?.Value);
        var xaml = ReadDialogXaml(dialogName);
        Assert.Contains(
            "Source=\"/BaboJUPulse;component/Tray/EnrollmentStyles.xaml\"",
            xaml,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Status.Caution", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Icon.Warning", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("ToolTip=\"", xaml, StringComparison.Ordinal);
    }

    private static void AssertEnrollmentTextCopy(
        List<XElement> elements,
        (string Dialog, string Title, string[] Labels, string[] Hints, string[] Chips) spec)
    {
        var textBlocks = elements
            .Where(element => element.Name.LocalName == "TextBlock")
            .Select(element => element.Attribute("Text")?.Value)
            .Where(text => !string.IsNullOrEmpty(text))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var text in new[] { spec.Title, "Account", "Details", "Error" }
                     .Concat(spec.Labels)
                     .Concat(spec.Hints)
                     .Concat(spec.Chips))
        {
            Assert.Contains(text, textBlocks);
        }
    }

    private static void AssertEnrollmentChrome(List<XElement> elements)
    {
        var header = NamedElement(elements, "HeaderBar");
        Assert.Equal("Border", header.Name.LocalName);
        Assert.Equal("{StaticResource EnrollmentHeaderBar}", header.Attribute("Style")?.Value);
        var close = NamedElement(elements, "CloseButton");
        Assert.Equal("{StaticResource EnrollmentCloseIconButton}", close.Attribute("Style")?.Value);
        Assert.StartsWith(
            "Close ",
            close.Attribute("AutomationProperties.Name")?.Value ?? string.Empty,
            StringComparison.Ordinal);
        Assert.Equal("Cancel and close this dialog.", close.Attribute("AutomationProperties.HelpText")?.Value);
        Assert.Equal("Cancel and close this dialog.", ToolTipContent(close));
        var body = NamedElement(elements, "BodyScrollViewer");
        Assert.Equal("{StaticResource PulseScrollViewer}", body.Attribute("Style")?.Value);
        Assert.Equal("20,17", body.Attribute("Padding")?.Value);
        Assert.Equal("Auto", body.Attribute("VerticalScrollBarVisibility")?.Value);
        Assert.Equal("Disabled", body.Attribute("HorizontalScrollBarVisibility")?.Value);
        Assert.True(elements.Count(element =>
            element.Attribute("Style")?.Value == "{StaticResource SettingsCard}") >= 2);
        Assert.True(elements.Count(element =>
            element.Attribute("Style")?.Value == "{StaticResource SettingsHeadIconTile}") >= 2);
        foreach (var style in new[]
                 {
                     "{StaticResource SettingsAlertCard}",
                     "{StaticResource EnrollmentNoticeCard}",
                     "{StaticResource SettingsStandardButton}",
                     "{StaticResource SettingsPrimaryButton}",
                     "{StaticResource SettingsToolTip}",
                     "{StaticResource PulseErrorCallout}",
                 })
        {
            Assert.Contains(elements, element => element.Attribute("Style")?.Value == style);
        }
    }

    private static void AssertAllFieldControlsAccessible(List<XElement> elements)
    {
        foreach (var control in elements.Where(element =>
                     element.Name.LocalName is "TextBox" or "PasswordBox" or "CheckBox"))
        {
            Assert.False(
                string.IsNullOrWhiteSpace(control.Attribute("AutomationProperties.Name")?.Value));
        }

        foreach (var browse in elements.Where(element =>
                     element.Name.LocalName == "Button"
                     && element.Attribute("Content")?.Value == "Browse..."))
        {
            Assert.StartsWith(
                "Browse for ",
                browse.Attribute("AutomationProperties.Name")?.Value ?? string.Empty,
                StringComparison.Ordinal);
        }
    }

    private static void AssertEnrollmentDetailsContract(List<XElement> elements)
    {
        var expander = NamedElement(elements, "DetailsExpander");
        Assert.Equal("Expander", expander.Name.LocalName);
        Assert.Equal("{StaticResource EnrollmentDetailsExpander}", expander.Attribute("Style")?.Value);
        Assert.Equal("False", expander.Attribute("IsExpanded")?.Value);
        var scroll = expander.Descendants().Single(element => Named(element) == "DetailsScrollViewer");
        Assert.Equal("{StaticResource PulseScrollViewer}", scroll.Attribute("Style")?.Value);
        Assert.Equal("160", scroll.Attribute("MaxHeight")?.Value);
        Assert.Equal("Auto", scroll.Attribute("VerticalScrollBarVisibility")?.Value);
        Assert.Equal("Disabled", scroll.Attribute("HorizontalScrollBarVisibility")?.Value);
        var hint = expander.Descendants().Single(element => Named(element) == "DetailsOverflowHint");
        Assert.Equal("Scroll for full text", hint.Attribute("Text")?.Value);
        Assert.Equal("Collapsed", hint.Attribute("Visibility")?.Value);
        Assert.Contains(
            expander.Descendants(),
            element => element.Name.LocalName == "Path"
                && element.Attribute("Style")?.Value == "{StaticResource EnrollmentDetailsChevron}");
        Assert.Contains(
            expander.Descendants(),
            element => element.Name.LocalName == "ItemsControl"
                && element.Attribute("ItemsSource")?.Value == "{Binding DetailsBlocks}");
        Assert.Contains(
            expander.Descendants(),
            element => (element.Name.LocalName == "TextBlock"
                    && element.Attribute("Text")?.Value == "{Binding FullConsent}")
                || Named(element) == "DetailsConsentText");
    }

    private static void AssertEnrollmentFooterContract(List<XElement> elements)
    {
        var footer = elements.Single(element =>
            element.Name.LocalName == "Border"
            && element.Attribute("Style")?.Value == "{StaticResource EnrollmentFooterBar}");
        var columns = footer.Descendants()
            .First(element => element.Name.LocalName == "Grid")
            .Elements()
            .Single(element => element.Name.LocalName == "Grid.ColumnDefinitions")
            .Elements()
            .Select(element => element.Attribute("Width")?.Value ?? string.Empty)
            .ToArray();
        Assert.Equal(["Auto", "*", "Auto"], columns);
        AssertBackButton(elements);
        AssertFooterStatus(elements);
        AssertFooterActions(elements);
        Assert.Contains(elements, element =>
            element.Name.LocalName == "ToolTip"
            && element.Attribute("Style")?.Value == "{StaticResource SettingsToolTip}");
    }

    private static void AssertBackButton(List<XElement> elements)
    {
        var back = NamedElement(elements, "BackButton");
        Assert.Equal("{StaticResource EnrollmentBackButton}", back.Attribute("Style")?.Value);
        Assert.Equal("Collapsed", back.Attribute("Visibility")?.Value);
        Assert.Equal("Back to Add account", back.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal("Back to Add account", back.Attribute("AutomationProperties.HelpText")?.Value);
        Assert.Equal("Back to Add account", ToolTipContent(back));
        Assert.Contains(
            back.Descendants(),
            element => element.Name.LocalName == "Path"
                && element.Attribute("Data")?.Value == "{StaticResource Icon.Chevron}"
                && element.Descendants().Any(transform =>
                    transform.Name.LocalName == "RotateTransform"
                    && transform.Attribute("Angle")?.Value == "90"));
        Assert.Contains(
            back.Descendants(),
            element => element.Name.LocalName == "TextBlock"
                && element.Attribute("Text")?.Value == "Back");
    }

    private static void AssertFooterStatus(List<XElement> elements)
    {
        var status = NamedElement(elements, "EnrollmentStatusText");
        Assert.Equal("{StaticResource EnrollmentStatusText}", status.Attribute("Style")?.Value);
        var dot = NamedElement(elements, "EnrollmentStatusDot");
        Assert.Equal("Ellipse", dot.Name.LocalName);
        Assert.Equal("6", dot.Attribute("Width")?.Value);
        Assert.Equal("6", dot.Attribute("Height")?.Value);
        Assert.StartsWith(
            "{DynamicResource Brush.",
            dot.Attribute("Fill")?.Value ?? string.Empty,
            StringComparison.Ordinal);
    }

    private static void AssertFooterActions(List<XElement> elements)
    {
        var cancel = NamedElement(elements, "CancelButton");
        Assert.Equal("Cancel", cancel.Attribute("Content")?.Value);
        Assert.Equal("{StaticResource SettingsStandardButton}", cancel.Attribute("Style")?.Value);
        Assert.Equal("True", cancel.Attribute("IsCancel")?.Value);
        Assert.Equal("Cancel and close this dialog.", ToolTipContent(cancel));
        var confirm = NamedElement(elements, "ConfirmButton");
        Assert.Equal("Add account", confirm.Attribute("Content")?.Value);
        Assert.Equal("{StaticResource SettingsPrimaryButton}", confirm.Attribute("Style")?.Value);
        Assert.Equal("True", confirm.Attribute("IsDefault")?.Value);
        Assert.Equal("Add account", confirm.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal("True", confirm.Attribute("ToolTipService.ShowOnDisabled")?.Value);
    }

    private static void AssertDialogSpecificControls(string dialogName, XDocument document)
    {
        var elements = document.Descendants().ToList();
        Assert.Contains(elements, element =>
            element.Name.LocalName == "TextBlock"
            && element.Attribute("Text")?.Value == "{Binding DisplayName}");
        Assert.Contains(elements, element =>
            element.Name.LocalName == "TextBlock"
            && element.Attribute("Text")?.Value == "{Binding CardinalityPill}");
        Assert.Contains(elements, element =>
            element.Name.LocalName == "ItemsControl"
            && element.Attribute("ItemsSource")?.Value == "{Binding Facts}");
        Assert.Contains(elements, element =>
            element.Name.LocalName == "TextBlock"
            && element.Attribute("Text")?.Value == "{Binding NoticeTitle}");
        Assert.Contains(elements, element =>
            element.Name.LocalName == "TextBlock"
            && element.Attribute("Text")?.Value == "{Binding NoticeSupport}");

        if (dialogName == "CodexAccountDialog")
        {
            var heading = NamedElement(elements, "HeadingText");
            Assert.Equal("{StaticResource EnrollmentHeaderTitle}", heading.Attribute("Style")?.Value);
            Assert.Equal("Add Codex account", heading.Attribute("Text")?.Value);
            Assert.Equal("TextBlock", NamedElement(elements, "ConsentText").Name.LocalName);
        }

        if (dialogName == "OpenCodeGoAccountDialog")
        {
            Assert.Equal(
                "{StaticResource PulsePasswordBox}",
                NamedElement(elements, "KeyPasswordBox").Attribute("Style")?.Value);
        }

        if (dialogName == "AntigravityAccountDialog")
        {
            Assert.Equal(
                "True",
                NamedElement(elements, "ExecutablePathTextBox").Attribute("IsReadOnly")?.Value);
        }
    }

    private static void AssertStylesHaveKeys(XDocument styles)
    {
        var stylesWithKeys = styles.Descendants()
            .Where(element => element.Name.LocalName == "Style")
            .ToArray();
        Assert.NotEmpty(stylesWithKeys);
        Assert.All(stylesWithKeys, style => Assert.NotNull(style.Attribute(XName.Get("Key", XamlNamespace))));
    }

    private static void AssertStyleTokens(XDocument styles)
    {
        foreach (var (style, property, value) in new[]
                 {
                     ("EnrollmentHeaderBar", "Height", "58"),
                     ("EnrollmentHeaderTile", "Width", "32"),
                     ("EnrollmentHeaderTile", "Height", "32"),
                     ("EnrollmentHeaderTile", "CornerRadius", "{StaticResource Radius.Flyout}"),
                     ("EnrollmentHeaderTitle", "FontSize", "18.5"),
                     ("EnrollmentHeaderTitle", "FontWeight", "Bold"),
                     ("EnrollmentCloseIconButton", "Width", "30"),
                     ("EnrollmentCloseIconButton", "Height", "30"),
                     ("EnrollmentSectionTitle", "FontSize", "15"),
                     ("EnrollmentSectionTitle", "FontWeight", "Bold"),
                     ("EnrollmentFooterBar", "Height", "56"),
                     ("EnrollmentStatusText", "FontSize", "12"),
                     ("EnrollmentStatusText", "TextWrapping", "NoWrap"),
                     ("EnrollmentStatusText", "TextTrimming", "CharacterEllipsis"),
                     ("EnrollmentDetailBody", "TextWrapping", "Wrap"),
                     ("EnrollmentDetailBody", "TextTrimming", "None"),
                 })
        {
            AssertStyleSetter(styles, style, property, value);
        }
    }

    private static void AssertDetailsExpanderStyle(XDocument styles)
    {
        var expanderStyle = FindKeyedElement(styles, "EnrollmentDetailsExpander");
        Assert.Contains(
            expanderStyle.Descendants().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("Property")?.Value == "AutomationProperties.HelpText"
                && setter.Attribute("Value")?.Value == "Show or hide full provider and consent information.");
        Assert.Contains(
            expanderStyle.Descendants(),
            element => element.Name.LocalName == "ToggleButton" && Named(element) == "HeaderSite");
        Assert.Contains(
            expanderStyle.Descendants(),
            element => element.Name.LocalName == "ContentPresenter" && Named(element) == "ExpandSite");

        AssertStyleSetter(styles, "EnrollmentDetailsChevron", "Data", "{StaticResource Icon.Chevron}");
        var chevronStyle = FindKeyedElement(styles, "EnrollmentDetailsChevron");
        var defaultRotate = chevronStyle.Elements()
            .Where(element => element.Name.LocalName == "Setter"
                && element.Attribute("Property")?.Value == "RenderTransform")
            .SelectMany(element => element.Descendants())
            .Single(element => element.Name.LocalName == "RotateTransform");
        Assert.Equal("0", defaultRotate.Attribute("Angle")?.Value);
        var expandedTrigger = chevronStyle.Descendants()
            .Single(element => element.Name.LocalName == "DataTrigger");
        Assert.Equal(
            "{Binding IsExpanded, RelativeSource={RelativeSource AncestorType={x:Type Expander}}}",
            expandedTrigger.Attribute("Binding")?.Value);
        Assert.Equal("True", expandedTrigger.Attribute("Value")?.Value);
        var expandedRotate = expandedTrigger.Descendants()
            .Single(element => element.Name.LocalName == "RotateTransform");
        Assert.Equal("180", expandedRotate.Attribute("Angle")?.Value);
    }

    private static void AssertProviderListFocusTrigger(XDocument styles)
    {
        var rowStyle = FindKeyedElement(styles, "EnrollmentProviderListItem");
        Assert.Contains(
            rowStyle.Elements().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("Property")?.Value == "FocusVisualStyle"
                && setter.Attribute("Value")?.Value == "{x:Null}");
        var template = rowStyle.Descendants()
            .Single(element => element.Name.LocalName == "ControlTemplate");
        var focusTrigger = template.Descendants()
            .Single(element =>
                element.Name.LocalName == "MultiDataTrigger"
                && element.Descendants().Any(setter =>
                    setter.Name.LocalName == "Setter"
                    && setter.Attribute("TargetName")?.Value == "FocusOutline"
                    && setter.Attribute("Property")?.Value == "Visibility"
                    && setter.Attribute("Value")?.Value == "Visible"));
        AssertFocusTriggerConditions(focusTrigger);
        AssertSelectedFocusBrush(template);
    }

    private static void AssertFocusTriggerConditions(XElement focusTrigger)
    {
        var conditions = focusTrigger.Descendants()
            .Where(element => element.Name.LocalName == "Condition")
            .ToArray();
        Assert.Equal(3, conditions.Length);
        Assert.All(conditions, condition => Assert.Equal("True", condition.Attribute("Value")?.Value));
        var bindings = conditions
            .Select(condition => condition.Attribute("Binding")?.Value ?? string.Empty)
            .ToArray();
        AssertSelfTrueBinding(bindings, "IsKeyboardFocused");
        AssertSelfTrueBinding(bindings, "SettingsFocusCues.ShowCues");
        AssertSelfTrueBinding(bindings, "IsEnabled");
        Assert.DoesNotContain(
            bindings,
            binding => binding.Contains("TemplatedParent", StringComparison.Ordinal));
    }

    private static void AssertSelfTrueBinding(string[] bindings, string property) =>
        Assert.Contains(bindings, binding =>
            binding.Contains(property, StringComparison.Ordinal)
            && binding.Contains("RelativeSource={RelativeSource Self}", StringComparison.Ordinal));

    private static void AssertSelectedFocusBrush(XElement template)
    {
        var selectedTrigger = template.Descendants()
            .Single(element =>
                element.Name.LocalName == "Trigger"
                && element.Attribute("Property")?.Value == "IsSelected"
                && element.Attribute("Value")?.Value == "True");
        Assert.Contains(
            selectedTrigger.Descendants().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("TargetName")?.Value == "FocusOutline"
                && setter.Attribute("Property")?.Value == "BorderBrush"
                && setter.Attribute("Value")?.Value == "{DynamicResource Brush.Border.FocusOnSelected}");
    }

    private static void AssertConsentAccessibleName(
        string dialogName,
        List<XElement> elements)
    {
        var consent = NamedElement(elements, "ConsentCheckBox");
        var expected = dialogName == "CodexAccountDialog"
            ? "{Binding Text, ElementName=ConsentText}"
            : "{Binding ShortConsent}";
        Assert.Equal(expected, consent.Attribute("AutomationProperties.Name")?.Value);
        Assert.NotEqual("Consent", consent.Attribute("AutomationProperties.Name")?.Value);
    }

    private static void AssertStyleSetter(
        XDocument styles,
        string styleKey,
        string property,
        string value)
    {
        var style = FindKeyedElement(styles, styleKey);
        Assert.Contains(
            style.Elements().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("Property")?.Value == property
                && setter.Attribute("Value")?.Value == value);
    }

    private static XDocument LoadDialogXaml(string dialogName) =>
        XDocument.Parse(ReadDialogXaml(dialogName));

    private static string ReadDialogXaml(string dialogName) =>
        TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{dialogName}.xaml");

    private static string ReadDialogResource(string fileName) =>
        TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{fileName}");

    private static XElement NamedElement(List<XElement> elements, string name) =>
        elements.Single(element => Named(element) == name);

    private static XElement FindKeyedElement(XDocument document, string key) =>
        document.Descendants().Single(element =>
            element.Attribute(XName.Get("Key", XamlNamespace))?.Value == key);

    private static IEnumerable<string> GeometryKeys(XDocument document) =>
        document.Descendants()
            .Where(element => element.Name.LocalName == "Geometry")
            .Select(element => element.Attribute(XName.Get("Key", XamlNamespace))?.Value)
            .Where(key => !string.IsNullOrEmpty(key))
            .Select(key => key ?? string.Empty);

    private static string? ToolTipContent(XElement owner) =>
        owner.Elements()
            .FirstOrDefault(element => element.Name.LocalName.EndsWith(".ToolTip", StringComparison.Ordinal))
            ?.Elements()
            .SingleOrDefault(element => element.Name.LocalName == "ToolTip")
            ?.Attribute("Content")
            ?.Value;

    private static string? Named(XElement element) =>
        element.Attribute(XName.Get("Name", XamlNamespace))?.Value;

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = text.IndexOf(value, StringComparison.Ordinal);
        while (index >= 0)
        {
            count++;
            index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal);
        }

        return count;
    }
}
