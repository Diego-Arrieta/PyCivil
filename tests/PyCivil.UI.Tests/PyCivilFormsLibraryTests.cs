using PyCivil.Runtime;
using PyCivil.Runtime.IronPython;
using PyCivil.UI.Forms;
using Xunit;

namespace PyCivil.UI.Tests;

public sealed class PyCivilFormsLibraryTests
{
    [Fact]
    public void IronPython_PyCivilForms_ExercisesAllDialogAndDockableContracts()
    {
        using var engine = new IronPythonEngine();
        var fakeHost = new FakeFormsHost();

        const string code = """
            from pycivil import forms

            assert forms.alert("Confirm?", yes=True, no=True) is True
            assert forms.ask_for_string("abc", "Name:") == "edited-abc"
            assert forms.ask_for_number_slider(5, 0, 10, 1) == 7.5
            assert forms.CommandSwitchWindow.show(["A", "B"]) == "B"

            class Obj(object):
                def __init__(self, name):
                    self.name = name

            picked = forms.SelectFromList.show(
                {"Group1": [Obj("One"), Obj("Two")]},
                name_attr="name",
                multiselect=True,
            )
            assert [x.name for x in picked] == ["One", "Two"]

            assert forms.pick_file() == r"C:\test\in.dwg"
            assert forms.save_file() == r"C:\test\out.csv"
            assert forms.pick_folder() == r"C:\test"

            with forms.ProgressBar("Working", cancellable=True) as pb:
                pb.update_progress(1, 2, "half")
                assert not pb.cancelled
                pb.update_progress(2, 2, "done")

            forms.toast("Done!", title="pyCivil")
            assert forms.dockable.register_palette("my_pal", "My Palette", object()) is True
            assert forms.dockable.show_palette("my_pal") is True
            assert forms.dockable.hide_palette("my_pal") is True
            print("FORMS_OK")
            """;

        ScriptExecutionResult result = engine.ExecuteCode(
            code,
            new ScriptExecutionContext
            {
                ScriptPath = "<forms-test>",
                CommandName = "FormsTest",
                ReferencedAssemblies = [typeof(IFormsHost).Assembly],
                BuiltinVariables = new Dictionary<string, object?> { ["__forms__"] = fakeHost },
            });

        Assert.True(result.Success, result.FormattedError);
        Assert.Contains("FORMS_OK", result.StandardOutput);
        Assert.Equal("Done!", fakeHost.LastToast);
        Assert.Equal(2, fakeHost.ProgressUpdates);
    }

    private sealed class FakeFormsHost : IFormsHost
    {
        public bool IsInteractive => true;
        public string? LastToast { get; private set; }
        public int ProgressUpdates { get; private set; }

        public string Alert(string message, string title = "pyCivil", string? subMessage = null, bool ok = true, bool cancel = false, bool yes = false, bool no = false) => "yes";
        public string? AskForString(string defaultValue = "", string prompt = "", string title = "pyCivil") => $"edited-{defaultValue}";
        public double? AskForNumberSlider(double defaultValue = 0, double min = 0, double max = 100, double interval = 1, string prompt = "", string title = "pyCivil") => 7.5;
        public IReadOnlyList<SelectListItem>? SelectFromList(IEnumerable<SelectListItem> items, string title = "Seleccionar", double width = 460, double height = 520, string buttonName = "Seleccionar", bool multiselect = false) => items.ToList();
        public string? CommandSwitch(IEnumerable<string> options, string message = "Seleccionar opción", string title = "pyCivil") => options.Last();
        public IReadOnlyList<string>? PickFiles(string title = "Seleccionar archivo", string filter = "Todos (*.*)|*.*", string initialDir = "", bool multiselect = false) => [@"C:\test\in.dwg"];
        public string? SaveFile(string title = "Guardar archivo", string filter = "Todos (*.*)|*.*", string initialDir = "", string defaultName = "") => @"C:\test\out.csv";
        public string? PickFolder(string title = "Seleccionar carpeta", string initialDir = "") => @"C:\test";
        public IProgressBarHandle CreateProgressBar(string title = "Procesando...", bool cancellable = true) => new FakeProgressBar(this);
        public void ShowToast(string message, string title = "pyCivil", double durationSeconds = 4.0) => LastToast = message;
        public object LoadXaml(string xamlSource, bool isLiteralString = false) => new object();
        public IReadOnlyDictionary<string, object> GetNamedElements(object rootElement) => new Dictionary<string, object>();
        public void ApplyWindowHost(object window) { }
        public bool RegisterDockablePalette(string paletteId, string title, object visualContent) => true;
        public bool ShowDockablePalette(string paletteId) => true;
        public bool HideDockablePalette(string paletteId) => true;

        private sealed class FakeProgressBar(FakeFormsHost owner) : IProgressBarHandle
        {
            public bool IsCancelled => false;
            public void UpdateProgress(double current, double max, string? status = null) => owner.ProgressUpdates++;
            public void Close() { }
            public void Dispose() { }
        }
    }
}
