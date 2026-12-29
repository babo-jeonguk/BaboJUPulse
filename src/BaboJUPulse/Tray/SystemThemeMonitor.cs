using System.ComponentModel;
using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace BaboJUPulse.Tray;

internal enum AppVisualTheme
{
    Light,
    Dark,
    HighContrast,
}

internal sealed class SystemThemeMonitor : IDisposable
{
    private const string PersonalizeKeyPath =
        @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string AppsUseLightThemeValue = "AppsUseLightTheme";

    private readonly Dispatcher _dispatcher;
    private readonly object _readGate = new();
    private AppVisualTheme _currentTheme = AppVisualTheme.Light;
    private long _requestVersion;
    private bool _readInFlight;
    private bool _paletteApplied;
    private volatile bool _disposed;

    internal SystemThemeMonitor()
    {
        _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
        SystemParameters.StaticPropertyChanged += OnSystemParametersPropertyChanged;
    }

    internal AppVisualTheme CurrentTheme => _currentTheme;

    internal event EventHandler<AppVisualTheme>? ThemeChanged;

    internal void Initialize()
    {
        if (_disposed)
        {
            return;
        }

        if (!_dispatcher.CheckAccess())
        {
            _ = _dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(Initialize));
            return;
        }

        if (SystemParameters.HighContrast)
        {
            InvalidatePendingReads();
            ApplyTheme(AppVisualTheme.HighContrast);
            return;
        }

        var initialTheme = ReadThemeFromRegistry();
        ApplyTheme(initialTheme);
    }

    internal void NotifySystemThemeChanged()
    {
        if (_disposed)
        {
            return;
        }

        if (!_dispatcher.CheckAccess())
        {
            _ = _dispatcher.BeginInvoke(
                DispatcherPriority.Send,
                new Action(NotifySystemThemeChanged));
            return;
        }

        if (SystemParameters.HighContrast)
        {
            InvalidatePendingReads();
            ApplyTheme(AppVisualTheme.HighContrast);
            return;
        }

        if (_currentTheme == AppVisualTheme.HighContrast)
        {
            ApplyTheme(AppVisualTheme.Light);
        }

        RequestThemeRead();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        SystemParameters.StaticPropertyChanged -= OnSystemParametersPropertyChanged;
        lock (_readGate)
        {
            _requestVersion++;
        }

        GC.SuppressFinalize(this);
    }

    private static AppVisualTheme ReadThemeFromRegistry()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKeyPath, writable: false);
            if (key?.GetValue(AppsUseLightThemeValue) is int value)
            {
                return value == 0 ? AppVisualTheme.Dark : AppVisualTheme.Light;
            }
        }
        catch (SecurityException)
        {
            return AppVisualTheme.Light;
        }
        catch (UnauthorizedAccessException)
        {
            return AppVisualTheme.Light;
        }
        catch (IOException)
        {
            return AppVisualTheme.Light;
        }

        return AppVisualTheme.Light;
    }

    private static Uri ThemeUri(AppVisualTheme theme)
    {
        var name = theme switch
        {
            AppVisualTheme.Dark => "DarkTheme.xaml",
            AppVisualTheme.HighContrast => "HighContrastTheme.xaml",
            _ => "LightTheme.xaml",
        };
        return new Uri($"/BaboJUPulse;component/SharedPlatform/Themes/{name}", UriKind.Relative);
    }

    private static readonly string[] PaletteDictionaryNames =
    [
        "ThemeColors.xaml",
        "LightTheme.xaml",
        "DarkTheme.xaml",
        "HighContrastTheme.xaml",
    ];

    private static bool IsPaletteSource(string? source)
    {
        if (source is null)
        {
            return false;
        }

        return PaletteDictionaryNames.Any(name =>
            source.EndsWith(name, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsThemePaletteDictionary(ResourceDictionary dictionary)
    {
        if (IsPaletteSource(dictionary.Source?.OriginalString))
        {
            return true;
        }

        return dictionary.MergedDictionaries.Count == 1
            && IsPaletteSource(dictionary.MergedDictionaries[0].Source?.OriginalString);
    }

    private static void ReplacePalette(AppVisualTheme theme)
    {
        var application = Application.Current;
        if (application is null)
        {
            return;
        }

        var dictionaries = application.Resources.MergedDictionaries;
        var paletteIndex = -1;
        for (var index = 0; index < dictionaries.Count; index++)
        {
            if (IsThemePaletteDictionary(dictionaries[index]))
            {
                paletteIndex = index;
                break;
            }
        }

        var palette = new ResourceDictionary { Source = ThemeUri(theme) };
        if (paletteIndex >= 0)
        {
            dictionaries[paletteIndex] = palette;
        }
        else
        {
            dictionaries.Insert(0, palette);
        }
    }

    private void OnSystemParametersPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(SystemParameters.HighContrast), StringComparison.Ordinal))
        {
            NotifySystemThemeChanged();
        }
    }

    private void InvalidatePendingReads()
    {
        lock (_readGate)
        {
            _requestVersion++;
        }
    }

    private void RequestThemeRead()
    {
        if (_dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
        {
            return;
        }

        lock (_readGate)
        {
            if (_disposed)
            {
                return;
            }

            _requestVersion++;
            if (_readInFlight)
            {
                return;
            }

            _readInFlight = true;
        }

        ThreadPool.QueueUserWorkItem(_ => ReadThemeOnWorker());
    }

    private void ReadThemeOnWorker()
    {
        while (true)
        {
            long version;
            lock (_readGate)
            {
                if (_disposed)
                {
                    _readInFlight = false;
                    return;
                }

                version = _requestVersion;
            }

            var theme = ReadThemeFromRegistry();
            var postResult = false;

            lock (_readGate)
            {
                if (_disposed)
                {
                    _readInFlight = false;
                    return;
                }

                if (_requestVersion == version)
                {
                    _readInFlight = false;
                    postResult = true;
                }
            }

            if (postResult)
            {
                PostThemeResult(theme, version);
                return;
            }
        }
    }

    private void PostThemeResult(AppVisualTheme theme, long version)
    {
        if (_dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
        {
            return;
        }

        _ = _dispatcher.BeginInvoke(
            DispatcherPriority.Background,
            new Action(() => ApplyThemeResult(theme, version)));
    }

    private void ApplyThemeResult(AppVisualTheme theme, long version)
    {
        if (_disposed)
        {
            return;
        }

        lock (_readGate)
        {
            if (_disposed || version != _requestVersion)
            {
                return;
            }
        }

        var effectiveTheme = SystemParameters.HighContrast
            ? AppVisualTheme.HighContrast
            : theme;
        ApplyTheme(effectiveTheme);
    }

    private void ApplyTheme(AppVisualTheme theme)
    {
        if (_disposed)
        {
            return;
        }

        if (!_dispatcher.CheckAccess())
        {
            _ = _dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(() => ApplyTheme(theme)));
            return;
        }

        var changed = theme != _currentTheme;
        if (changed || !_paletteApplied)
        {
            ReplacePalette(theme);
            _paletteApplied = true;
        }

        _currentTheme = theme;
        if (changed)
        {
            ThemeChanged?.Invoke(this, theme);
        }
    }
}
