using System.Windows;
using System.Windows.Controls;

namespace BaboJUPulse.Tray.Settings;

internal sealed class SettingsDialogLayoutController
{
    private readonly Grid _bodyGrid;
    private readonly ColumnDefinition _leftColumn;
    private readonly ColumnDefinition _rightColumn;
    private readonly RowDefinition _topRow;
    private readonly RowDefinition _middleRow;
    private readonly RowDefinition _bottomRow;
    private readonly Border _accountCard;
    private readonly Border _notificationsCard;
    private readonly Border _startupCard;
    private readonly Border _resourceAlertsCard;
    private readonly Border _quotaAlertsCard;
    private readonly ColumnDefinition _alertLeftColumn;
    private readonly ColumnDefinition _alertRightColumn;
    private readonly RowDefinition _alertTopRow;
    private readonly RowDefinition _alertBottomRow;
    private bool _narrow;

    internal SettingsDialogLayoutController(SettingsDialog dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);

        _bodyGrid = dialog.BodyGrid;
        _leftColumn = dialog.LeftColumn;
        _rightColumn = dialog.RightColumn;
        _topRow = dialog.TopRow;
        _middleRow = dialog.MiddleRow;
        _bottomRow = dialog.BottomRow;
        _accountCard = dialog.AccountCard;
        _notificationsCard = dialog.NotificationsCard;
        _startupCard = dialog.StartupCard;
        _resourceAlertsCard = dialog.ResourceAlertsCard;
        _quotaAlertsCard = dialog.QuotaAlertsCard;
        _alertLeftColumn = dialog.AlertLeftColumn;
        _alertRightColumn = dialog.AlertRightColumn;
        _alertTopRow = dialog.AlertTopRow;
        _alertBottomRow = dialog.AlertBottomRow;
    }

    internal void Update(double width, double fallbackWidth)
    {
        if (width <= 0)
        {
            width = fallbackWidth;
        }

        var narrow = width > 0 && width < 760;
        if (narrow == _narrow && _bodyGrid.ActualWidth > 0)
        {
            return;
        }

        _narrow = narrow;
        if (narrow)
        {
            ApplyNarrow();
        }
        else
        {
            ApplyWide();
        }
    }

    private void ApplyWide()
    {
        _leftColumn.Width = new GridLength(334);
        _rightColumn.Width = new GridLength(1, GridUnitType.Star);
        _topRow.Height = new GridLength(240);
        _middleRow.Height = new GridLength(60);
        _bottomRow.Height = new GridLength(0);
        Grid.SetRow(_accountCard, 0);
        Grid.SetColumn(_accountCard, 0);
        Grid.SetColumnSpan(_accountCard, 1);
        _accountCard.Margin = new Thickness(0, 0, 7, 6);
        Grid.SetRow(_notificationsCard, 0);
        Grid.SetColumn(_notificationsCard, 1);
        _notificationsCard.Margin = new Thickness(7, 0, 0, 6);
        Grid.SetRow(_startupCard, 1);
        Grid.SetColumn(_startupCard, 0);
        Grid.SetColumnSpan(_startupCard, 2);
        _startupCard.Margin = new Thickness(0, 6, 0, 0);
        _alertLeftColumn.Width = new GridLength(1, GridUnitType.Star);
        _alertRightColumn.Width = new GridLength(1, GridUnitType.Star);
        _alertTopRow.Height = GridLength.Auto;
        _alertBottomRow.Height = new GridLength(0);
        Grid.SetRow(_resourceAlertsCard, 0);
        Grid.SetColumn(_resourceAlertsCard, 0);
        _resourceAlertsCard.Margin = new Thickness(0, 0, 5, 0);
        Grid.SetRow(_quotaAlertsCard, 0);
        Grid.SetColumn(_quotaAlertsCard, 1);
        _quotaAlertsCard.Margin = new Thickness(5, 0, 0, 0);
    }

    private void ApplyNarrow()
    {
        _leftColumn.Width = new GridLength(1, GridUnitType.Star);
        _rightColumn.Width = new GridLength(0);
        _topRow.Height = new GridLength(220);
        _middleRow.Height = GridLength.Auto;
        _bottomRow.Height = new GridLength(60);
        Grid.SetRow(_accountCard, 0);
        Grid.SetColumn(_accountCard, 0);
        Grid.SetColumnSpan(_accountCard, 1);
        _accountCard.Margin = new Thickness(0, 0, 0, 10);
        Grid.SetRow(_notificationsCard, 1);
        Grid.SetColumn(_notificationsCard, 0);
        _notificationsCard.Margin = new Thickness(0, 0, 0, 10);
        Grid.SetRow(_startupCard, 2);
        Grid.SetColumn(_startupCard, 0);
        Grid.SetColumnSpan(_startupCard, 1);
        _startupCard.Margin = new Thickness(0);
        _alertLeftColumn.Width = new GridLength(1, GridUnitType.Star);
        _alertRightColumn.Width = new GridLength(0);
        _alertTopRow.Height = GridLength.Auto;
        _alertBottomRow.Height = GridLength.Auto;
        Grid.SetRow(_resourceAlertsCard, 0);
        Grid.SetColumn(_resourceAlertsCard, 0);
        _resourceAlertsCard.Margin = new Thickness(0, 0, 0, 8);
        Grid.SetRow(_quotaAlertsCard, 1);
        Grid.SetColumn(_quotaAlertsCard, 0);
        _quotaAlertsCard.Margin = new Thickness(0);
    }
}
