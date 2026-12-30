using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace PyCivil.UI.Output;

/// <summary>
/// Modeless WPF output console backed by WebView2 with automatic FlowDocument fallback.
/// </summary>
public partial class OutputWindow : Window
{
    private readonly OutputDocumentBuilder _builder;
    private readonly string _userDataFolder;
    private readonly Action<OutputLinkUri>? _linkHandler;
    private bool _darkTheme;
    private bool _webViewReady;
    private bool _webViewInitializing;
    private bool _webViewFailed;
    private bool _allowClose;

    /// <summary>
    /// Initializes a new instance of <see cref="OutputWindow"/>.
    /// </summary>
    public OutputWindow(
        OutputDocumentBuilder builder,
        string userDataFolder,
        bool darkTheme = true,
        Action<OutputLinkUri>? linkHandler = null)
    {
        InitializeComponent();
        _builder = builder;
        _userDataFolder = userDataFolder;
        _darkTheme = darkTheme;
        _linkHandler = linkHandler;

        ApplyWindowChromeTheme(_darkTheme);
        Loaded += OnLoaded;
    }

    /// <summary>Updates the active theme and refreshes rendered content.</summary>
    public void SetTheme(bool darkTheme)
    {
        _darkTheme = darkTheme;
        ApplyWindowChromeTheme(darkTheme);
        RefreshView();
    }

    /// <summary>Updates the window progress bar (hides when max &lt;= 0).</summary>
    public void UpdateProgress(double current, double max)
    {
        if (max <= 0)
        {
            OutputProgress.Visibility = Visibility.Collapsed;
            return;
        }

        OutputProgress.Visibility = Visibility.Visible;
        OutputProgress.Maximum = max;
        OutputProgress.Value = Math.Clamp(current, 0, max);
    }

    /// <summary>Re-renders the active page from <see cref="OutputDocumentBuilder"/>.</summary>
    public void RefreshView()
    {
        PageIndicator.Text = $"{_builder.CurrentPageIndex + 1} / {_builder.PageCount}";
        BackButton.IsEnabled = _builder.CurrentPageIndex > 0;
        ForwardButton.IsEnabled = _builder.CurrentPageIndex < _builder.PageCount - 1;

        if (_webViewReady && WebView.CoreWebView2 is not null)
        {
            string html = _builder.BuildFullHtml(_darkTheme, Title);
            WebView.NavigateToString(html);
            WebView.Visibility = Visibility.Visible;
            FallbackViewer.Visibility = Visibility.Collapsed;
            StatusText.Text = "WebView2";
            return;
        }

        RenderFallbackFlowDocument();
        if (!_webViewFailed && !_webViewInitializing && IsLoaded)
            _ = EnsureWebViewInitializedAsync();
    }

    /// <summary>Allows the window to truly close instead of hiding to background.</summary>
    public void ForceClose()
    {
        _allowClose = true;
        Close();
    }

    /// <inheritdoc />
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnClosing(e);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!_webViewReady && !_webViewFailed && !_webViewInitializing)
            await EnsureWebViewInitializedAsync();
    }

    private async Task EnsureWebViewInitializedAsync()
    {
        if (_webViewInitializing || _webViewReady || _webViewFailed)
            return;

        _webViewInitializing = true;
        try
        {
            Directory.CreateDirectory(_userDataFolder);
            CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: _userDataFolder);

            await WebView.EnsureCoreWebView2Async(env);
            WebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            WebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
            WebView.CoreWebView2.NavigationStarting += OnNavigationStarting;
            WebView.CoreWebView2.NewWindowRequested += OnNewWindowRequested;

            _webViewReady = true;
            RefreshView();
        }
        catch
        {
            _webViewFailed = true;
            StatusText.Text = "Modo WPF";
            RenderFallbackFlowDocument();
        }
        finally
        {
            _webViewInitializing = false;
        }
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(e.Uri) ||
            e.Uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
            e.Uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (OutputLinkUri.TryParse(e.Uri, out OutputLinkUri? parsed) && parsed is not null)
        {
            e.Cancel = true;
            _linkHandler?.Invoke(parsed);
        }
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        if (OutputLinkUri.TryParse(e.Uri, out OutputLinkUri? parsed) && parsed is not null)
        {
            e.Handled = true;
            _linkHandler?.Invoke(parsed);
        }
    }

    private void RenderFallbackFlowDocument()
    {
        var doc = new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13,
            Foreground = _darkTheme
                ? new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD4))
                : new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E)),
            Background = _darkTheme
                ? new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E))
                : Brushes.White,
        };

        string raw = _builder.GetPlainText();
        if (string.IsNullOrWhiteSpace(raw))
            raw = StripHtmlTags(_builder.GetBodyHtml());

        foreach (string line in raw.Replace("\r\n", "\n").Split('\n'))
            doc.Blocks.Add(new Paragraph(new Run(line)) { Margin = new Thickness(0, 1, 0, 1) });

        FallbackViewer.Document = doc;
        FallbackViewer.Visibility = Visibility.Visible;
        WebView.Visibility = Visibility.Collapsed;
    }

    private void ApplyWindowChromeTheme(bool dark)
    {
        Background = new SolidColorBrush(dark ? Color.FromRgb(0x1E, 0x1E, 0x1E) : Colors.White);
        Foreground = new SolidColorBrush(dark ? Color.FromRgb(0xD4, 0xD4, 0xD4) : Color.FromRgb(0x1E, 0x1E, 0x1E));
        ToolbarBorder.Background = new SolidColorBrush(dark ? Color.FromRgb(0x25, 0x25, 0x26) : Color.FromRgb(0xF3, 0xF3, 0xF5));
        ToolbarBorder.BorderBrush = new SolidColorBrush(dark ? Color.FromRgb(0x3C, 0x3C, 0x3C) : Color.FromRgb(0xD5, 0xD5, 0xDA));
        Brush muted = new SolidColorBrush(dark ? Color.FromRgb(0x9A, 0x9A, 0x9A) : Color.FromRgb(0x66, 0x66, 0x6E));
        StatusText.Foreground = muted;
        PageIndicator.Foreground = muted;
    }

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        if (_builder.TryNavigateBack())
            RefreshView();
    }

    private void ForwardButton_Click(object sender, RoutedEventArgs e)
    {
        if (_builder.TryNavigateForward())
            RefreshView();
    }

    private void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_builder.BuildFullHtml(_darkTheme, Title));
            StatusText.Text = "Copiado";
        }
        catch
        {
            StatusText.Text = "No se pudo copiar";
        }
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Guardar salida de pyCivil",
            Filter = "HTML (*.html)|*.html|Todos (*.*)|*.*",
            FileName = "pycivil-output.html",
        };

        if (dialog.ShowDialog(this) == true)
        {
            File.WriteAllText(dialog.FileName, _builder.BuildFullHtml(_darkTheme, Title));
            StatusText.Text = "Guardado";
        }
    }

    private void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        _builder.Clear();
        RefreshView();
    }

    private void TopmostToggle_Click(object sender, RoutedEventArgs e)
    {
        Topmost = TopmostToggle.IsChecked == true;
    }

    private static string StripHtmlTags(string html) =>
        Regex.Replace(html ?? string.Empty, "<.*?>", string.Empty);
}
