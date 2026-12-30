using System.Windows;
using Microsoft.Win32;

namespace PyCivil.UI.Forms;

/// <summary>
/// Non-GUI <see cref="IFormsHost"/> for headless hosts (<c>accoreconsole.exe</c>) and unit tests.
/// </summary>
public sealed class HeadlessFormsHost : IFormsHost
{
    private readonly Action<string>? _messageSink;

    /// <summary>Initializes a new instance of <see cref="HeadlessFormsHost"/>.</summary>
    public HeadlessFormsHost(Action<string>? messageSink = null)
    {
        _messageSink = messageSink;
    }

    /// <inheritdoc />
    public bool IsInteractive => false;

    /// <inheritdoc />
    public string Alert(
        string message,
        string title = "pyCivil",
        string? subMessage = null,
        bool ok = true,
        bool cancel = false,
        bool yes = false,
        bool no = false)
    {
        _messageSink?.Invoke($"[{title}] {message}");
        return ok ? "ok" : (yes ? "yes" : "cancel");
    }

    /// <inheritdoc />
    public string? AskForString(string defaultValue = "", string prompt = "", string title = "pyCivil") => defaultValue;

    /// <inheritdoc />
    public double? AskForNumberSlider(
        double defaultValue = 0,
        double min = 0,
        double max = 100,
        double interval = 1,
        string prompt = "",
        string title = "pyCivil") => defaultValue;

    /// <inheritdoc />
    public IReadOnlyList<SelectListItem>? SelectFromList(
        IEnumerable<SelectListItem> items,
        string title = "Seleccionar",
        double width = 460,
        double height = 520,
        string buttonName = "Seleccionar",
        bool multiselect = false) => null;

    /// <inheritdoc />
    public string? CommandSwitch(
        IEnumerable<string> options,
        string message = "Seleccionar opción",
        string title = "pyCivil") => null;

    /// <inheritdoc />
    public IReadOnlyList<string>? PickFiles(
        string title = "Seleccionar archivo",
        string filter = "Todos (*.*)|*.*",
        string initialDir = "",
        bool multiselect = false) => null;

    /// <inheritdoc />
    public string? SaveFile(
        string title = "Guardar archivo",
        string filter = "Todos (*.*)|*.*",
        string initialDir = "",
        string defaultName = "") => null;

    /// <inheritdoc />
    public string? PickFolder(string title = "Seleccionar carpeta", string initialDir = "") => null;

    /// <inheritdoc />
    public IProgressBarHandle CreateProgressBar(string title = "Procesando...", bool cancellable = true) =>
        new NoOpProgressBar();

    /// <inheritdoc />
    public void ShowToast(string message, string title = "pyCivil", double durationSeconds = 4.0) =>
        _messageSink?.Invoke($"[TOAST:{title}] {message}");

    /// <inheritdoc />
    public object LoadXaml(string xamlSource, bool isLiteralString = false) =>
        XamlWindowLoader.ParseXaml(xamlSource, isLiteralString);

    /// <inheritdoc />
    public IReadOnlyDictionary<string, object> GetNamedElements(object rootElement) =>
        rootElement is DependencyObject dep ? XamlWindowLoader.FindNamedElements(dep) : new Dictionary<string, object>();

    /// <inheritdoc />
    public void ApplyWindowHost(object window)
    {
        // No owner window in headless mode.
    }

    /// <inheritdoc />
    public bool RegisterDockablePalette(string paletteId, string title, object visualContent) => false;

    /// <inheritdoc />
    public bool ShowDockablePalette(string paletteId) => false;

    /// <inheritdoc />
    public bool HideDockablePalette(string paletteId) => false;

    private sealed class NoOpProgressBar : IProgressBarHandle
    {
        public bool IsCancelled => false;
        public void UpdateProgress(double current, double max, string? status = null) { }
        public void Close() { }
        public void Dispose() { }
    }
}

/// <summary>
/// Full WPF implementation of <see cref="IFormsHost"/> for Civil 3D 2026 GUI sessions.
/// </summary>
public sealed class WpfFormsHost : IFormsHost
{
    private readonly Func<IntPtr>? _ownerProvider;
    private readonly Func<bool>? _darkThemeProvider;
    private readonly Func<string, string, object, bool>? _registerPalette;
    private readonly Func<string, bool>? _showPalette;
    private readonly Func<string, bool>? _hidePalette;

    /// <summary>Initializes a new instance of <see cref="WpfFormsHost"/>.</summary>
    public WpfFormsHost(
        Func<IntPtr>? ownerProvider = null,
        Func<bool>? darkThemeProvider = null,
        Func<string, string, object, bool>? registerPalette = null,
        Func<string, bool>? showPalette = null,
        Func<string, bool>? hidePalette = null)
    {
        _ownerProvider = ownerProvider;
        _darkThemeProvider = darkThemeProvider;
        _registerPalette = registerPalette;
        _showPalette = showPalette;
        _hidePalette = hidePalette;
    }

    /// <inheritdoc />
    public bool IsInteractive => true;

    private bool IsDark => _darkThemeProvider?.Invoke() ?? true;
    private IntPtr Owner => _ownerProvider?.Invoke() ?? IntPtr.Zero;

    /// <inheritdoc />
    public string Alert(
        string message,
        string title = "pyCivil",
        string? subMessage = null,
        bool ok = true,
        bool cancel = false,
        bool yes = false,
        bool no = false) =>
        AlertDialog.Show(message, title, subMessage, ok, cancel, yes, no, IsDark, Owner);

    /// <inheritdoc />
    public string? AskForString(string defaultValue = "", string prompt = "", string title = "pyCivil") =>
        TextInputDialog.AskForString(defaultValue, prompt, title, IsDark, Owner);

    /// <inheritdoc />
    public double? AskForNumberSlider(
        double defaultValue = 0,
        double min = 0,
        double max = 100,
        double interval = 1,
        string prompt = "",
        string title = "pyCivil") =>
        TextInputDialog.AskForNumberSlider(defaultValue, min, max, interval, prompt, title, IsDark, Owner);

    /// <inheritdoc />
    public IReadOnlyList<SelectListItem>? SelectFromList(
        IEnumerable<SelectListItem> items,
        string title = "Seleccionar",
        double width = 460,
        double height = 520,
        string buttonName = "Seleccionar",
        bool multiselect = false) =>
        SelectFromListWindow.Show(items, title, width, height, buttonName, multiselect, IsDark, Owner);

    /// <inheritdoc />
    public string? CommandSwitch(
        IEnumerable<string> options,
        string message = "Seleccionar opción",
        string title = "pyCivil") =>
        CommandSwitchDialog.Show(options, message, title, IsDark, Owner);

    /// <inheritdoc />
    public IReadOnlyList<string>? PickFiles(
        string title = "Seleccionar archivo",
        string filter = "Todos (*.*)|*.*",
        string initialDir = "",
        bool multiselect = false)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = filter,
            Multiselect = multiselect,
        };
        if (!string.IsNullOrWhiteSpace(initialDir) && Directory.Exists(initialDir))
            dialog.InitialDirectory = initialDir;

        return dialog.ShowDialog() == true ? dialog.FileNames : null;
    }

    /// <inheritdoc />
    public string? SaveFile(
        string title = "Guardar archivo",
        string filter = "Todos (*.*)|*.*",
        string initialDir = "",
        string defaultName = "")
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            Filter = filter,
            FileName = defaultName,
        };
        if (!string.IsNullOrWhiteSpace(initialDir) && Directory.Exists(initialDir))
            dialog.InitialDirectory = initialDir;

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    /// <inheritdoc />
    public string? PickFolder(string title = "Seleccionar carpeta", string initialDir = "")
    {
        var dialog = new OpenFolderDialog
        {
            Title = title,
        };
        if (!string.IsNullOrWhiteSpace(initialDir) && Directory.Exists(initialDir))
            dialog.InitialDirectory = initialDir;

        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    /// <inheritdoc />
    public IProgressBarHandle CreateProgressBar(string title = "Procesando...", bool cancellable = true) =>
        new ProgressBarWindow(title, cancellable, IsDark, Owner);

    /// <inheritdoc />
    public void ShowToast(string message, string title = "pyCivil", double durationSeconds = 4.0) =>
        ToastWindow.Show(message, title, durationSeconds, IsDark);

    /// <inheritdoc />
    public object LoadXaml(string xamlSource, bool isLiteralString = false) =>
        XamlWindowLoader.ParseXaml(xamlSource, isLiteralString);

    /// <inheritdoc />
    public IReadOnlyDictionary<string, object> GetNamedElements(object rootElement) =>
        rootElement is DependencyObject dep ? XamlWindowLoader.FindNamedElements(dep) : new Dictionary<string, object>();

    /// <inheritdoc />
    public void ApplyWindowHost(object window)
    {
        if (window is Window w)
            FormThemeHelper.ApplyOwner(w, Owner);
    }

    /// <inheritdoc />
    public bool RegisterDockablePalette(string paletteId, string title, object visualContent) =>
        _registerPalette?.Invoke(paletteId, title, visualContent) ?? false;

    /// <inheritdoc />
    public bool ShowDockablePalette(string paletteId) =>
        _showPalette?.Invoke(paletteId) ?? false;

    /// <inheritdoc />
    public bool HideDockablePalette(string paletteId) =>
        _hidePalette?.Invoke(paletteId) ?? false;
}
