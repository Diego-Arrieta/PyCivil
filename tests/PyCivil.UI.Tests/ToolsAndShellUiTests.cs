using PyCivil.Core.Config;
using PyCivil.UI.Shell;
using PyCivil.UI.Tools;
using Xunit;

namespace PyCivil.UI.Tests;

public sealed class ToolsAndShellUiTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PythonShellWindow_InstantiatesAndClosesOnSta(bool darkTheme)
    {
        RunOnSta(() =>
        {
            var window = new PythonShellWindow(
                executeCallback: code => new ShellExecutionResult(true, code, string.Empty),
                resetCallback: () => { },
                completionCallback: _ => ["print", "pycivil"],
                darkTheme: darkTheme,
                banner: "PyCivil Shell Test");

            Assert.Contains("Python Shell", window.Title);
            window.AppendOutput("hello");
            window.Close();
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SettingsDialog_ClonesAndPreservesConfig(bool darkTheme)
    {
        RunOnSta(() =>
        {
            var original = new PyCivilConfig
            {
                Locale = "es_es",
                Theme = "Dark",
                LogLevel = PyCivilLogLevel.Debug,
                MaxLogRetentionDays = 21,
                DebugMode = true,
                PersistentEngine = false,
                ExtensionDirectories = [@"C:\CustomExt"],
            };

            var dialog = new SettingsDialog(original, darkTheme);
            PyCivilConfig copy = dialog.GetWorkingCopy();
            Assert.NotSame(original, copy);
            Assert.Equal("es_es", copy.Locale);
            Assert.Equal(21, copy.MaxLogRetentionDays);
            Assert.Contains(@"C:\CustomExt", copy.ExtensionDirectories);
            dialog.Close();
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExtensionsManagerDialog_LoadsModelsAndFolders(bool darkTheme)
    {
        RunOnSta(() =>
        {
            var items = new[]
            {
                new ExtensionItemModel
                {
                    Name = "PyCivilCore.extension",
                    DisplayName = "PyCivil Core",
                    Kind = "Extension",
                    DirectoryPath = @"C:\ext\PyCivilCore.extension",
                    TabCount = 1,
                    HookCount = 0,
                    IsEnabled = true,
                },
                new ExtensionItemModel
                {
                    Name = "PyCivilTools.extension",
                    DisplayName = "PyCivil Tools",
                    Kind = "Extension",
                    DirectoryPath = @"C:\ext\PyCivilTools.extension",
                    TabCount = 1,
                    HookCount = 0,
                    IsEnabled = false,
                },
            };

            var dialog = new ExtensionsManagerDialog(items, [@"C:\ext"], darkTheme);
            Assert.Equal(2, dialog.Items.Count);
            Assert.True(dialog.Items[0].IsEnabled);
            Assert.False(dialog.Items[1].IsEnabled);
            dialog.Close();
        });
    }

    [Fact]
    public void CommandPaletteItem_Filter_SupportsMultiTokenAndRecents()
    {
        var items = new[]
        {
            new CommandPaletteItem
            {
                UniqueId = "ext.qa.preflight",
                DisplayName = "Preflight QA/QC",
                TabName = "PyCivil Tools",
                PanelName = "QA_QC",
                Tooltip = "Ejecuta validaciones QA/QC",
                Kind = "PushButton",
            },
            new CommandPaletteItem
            {
                UniqueId = "ext.data.cogo_export",
                DisplayName = "Exportar COGO CSV",
                TabName = "PyCivil Tools",
                PanelName = "Datos",
                Tooltip = "Exporta puntos COGO",
                Kind = "PushButton",
            },
            new CommandPaletteItem
            {
                UniqueId = "ext.core.reload",
                DisplayName = "Reload",
                TabName = "PyCivil",
                PanelName = "PyCivil",
                Tooltip = "Recarga extensiones",
                Kind = "LinkButton",
                CommandName = "PYCIVILRELOAD",
            },
        };

        IReadOnlyList<CommandPaletteItem> multi = CommandPaletteItem.Filter(items, "cogo csv");
        Assert.Single(multi);
        Assert.Equal("ext.data.cogo_export", multi[0].UniqueId);

        IReadOnlyList<CommandPaletteItem> ordered = CommandPaletteItem.Filter(items, "", ["ext.core.reload"]);
        Assert.Equal("ext.core.reload", ordered[0].UniqueId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CommandPaletteDialog_InstantiatesAndFiltersOnSta(bool darkTheme)
    {
        RunOnSta(() =>
        {
            var items = new[]
            {
                new CommandPaletteItem
                {
                    UniqueId = "a.b.search",
                    DisplayName = "Buscar",
                    TabName = "PyCivil",
                    PanelName = "PyCivil",
                    Kind = "LinkButton",
                    CommandName = "PYCIVILSEARCH",
                },
                new CommandPaletteItem
                {
                    UniqueId = "a.b.shell",
                    DisplayName = "Python Shell",
                    TabName = "PyCivil",
                    PanelName = "PyCivil",
                    Kind = "LinkButton",
                    CommandName = "PYCIVILSHELL",
                },
            };

            var dialog = new CommandPaletteDialog(items, darkTheme: darkTheme);
            Assert.Equal(2, dialog.VisibleItems.Count);
            dialog.ApplyFilter("shell");
            Assert.Single(dialog.VisibleItems);
            Assert.Equal("Python Shell", dialog.VisibleItems[0].DisplayLabel);
            dialog.Close();
        });
    }

    private static void RunOnSta(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (captured is not null)
            throw new AggregateException(captured);
    }
}
