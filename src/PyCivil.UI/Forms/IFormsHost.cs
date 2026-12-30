namespace PyCivil.UI.Forms;

/// <summary>
/// Handle returned by <see cref="IFormsHost.CreateProgressBar"/>.
/// </summary>
public interface IProgressBarHandle : IDisposable
{
    /// <summary>True if the user clicked Cancel.</summary>
    bool IsCancelled { get; }

    /// <summary>Updates the progress bar value and optional status text.</summary>
    void UpdateProgress(double current, double max, string? status = null);

    /// <summary>Closes the progress bar window.</summary>
    void Close();
}

/// <summary>
/// Host abstraction injected into IronPython scripts as <c>__forms__</c>.
/// </summary>
public interface IFormsHost
{
    /// <summary>True when interactive WPF dialogs can be shown.</summary>
    bool IsInteractive { get; }

    /// <summary>Shows a modal alert dialog and returns <c>"ok"</c>, <c>"yes"</c>, <c>"no"</c>, or <c>"cancel"</c>.</summary>
    string Alert(
        string message,
        string title = "PyCivil",
        string? subMessage = null,
        bool ok = true,
        bool cancel = false,
        bool yes = false,
        bool no = false);

    /// <summary>Prompts for a string value.</summary>
    string? AskForString(string defaultValue = "", string prompt = "", string title = "PyCivil");

    /// <summary>Prompts for a numeric value using a slider.</summary>
    double? AskForNumberSlider(
        double defaultValue = 0,
        double min = 0,
        double max = 100,
        double interval = 1,
        string prompt = "",
        string title = "PyCivil");

    /// <summary>Shows a searchable single- or multi-select list dialog.</summary>
    IReadOnlyList<SelectListItem>? SelectFromList(
        IEnumerable<SelectListItem> items,
        string title = "Seleccionar",
        double width = 460,
        double height = 520,
        string buttonName = "Seleccionar",
        bool multiselect = false);

    /// <summary>Shows a searchable button list command-switch dialog.</summary>
    string? CommandSwitch(
        IEnumerable<string> options,
        string message = "Seleccionar opción",
        string title = "PyCivil");

    /// <summary>Opens a file picker dialog.</summary>
    IReadOnlyList<string>? PickFiles(
        string title = "Seleccionar archivo",
        string filter = "Todos (*.*)|*.*",
        string initialDir = "",
        bool multiselect = false);

    /// <summary>Opens a save-file dialog.</summary>
    string? SaveFile(
        string title = "Guardar archivo",
        string filter = "Todos (*.*)|*.*",
        string initialDir = "",
        string defaultName = "");

    /// <summary>Opens a folder picker dialog.</summary>
    string? PickFolder(string title = "Seleccionar carpeta", string initialDir = "");

    /// <summary>Creates and displays a cancellable progress bar handle.</summary>
    IProgressBarHandle CreateProgressBar(string title = "Procesando...", bool cancellable = true);

    /// <summary>Shows a non-intrusive toast notification.</summary>
    void ShowToast(string message, string title = "PyCivil", double durationSeconds = 4.0);

    /// <summary>Parses a XAML file or literal string into a WPF object tree.</summary>
    object LoadXaml(string xamlSource, bool isLiteralString = false);

    /// <summary>Returns all named <c>FrameworkElement</c> descendants keyed by <c>Name</c>.</summary>
    IReadOnlyDictionary<string, object> GetNamedElements(object rootElement);

    /// <summary>Applies the host owner window handle and default theme to a WPF <c>Window</c>.</summary>
    void ApplyWindowHost(object window);

    /// <summary>Registers a dockable palette backed by AutoCAD <c>PaletteSet</c>.</summary>
    bool RegisterDockablePalette(string paletteId, string title, object visualContent);

    /// <summary>Shows a registered dockable palette.</summary>
    bool ShowDockablePalette(string paletteId);

    /// <summary>Hides a registered dockable palette.</summary>
    bool HideDockablePalette(string paletteId);
}
