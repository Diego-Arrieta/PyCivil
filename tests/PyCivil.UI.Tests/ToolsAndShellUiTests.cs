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
