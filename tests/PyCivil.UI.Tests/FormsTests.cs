using System.Windows;
using System.Windows.Controls;
using PyCivil.UI.Forms;
using Xunit;

namespace PyCivil.UI.Tests;

public sealed class FormsTests
{
    [Fact]
    public void SelectListFilter_FiltersByQueryAndGroupCaseInsensitively()
    {
        SelectListItem[] items =
        [
            new() { Label = "EG_Surface", Group = "Surfaces", Value = 1 },
            new() { Label = "FG_Surface", Group = "Surfaces", Value = 2 },
            new() { Label = "Main_Alignment", Group = "Alignments", Value = 3 },
        ];

        IReadOnlyList<SelectListItem> byQuery = SelectListFilter.Filter(items, "fg_");
        Assert.Single(byQuery);
        Assert.Equal("FG_Surface", byQuery[0].Label);

        IReadOnlyList<SelectListItem> byGroup = SelectListFilter.Filter(items, null, "alignments");
        Assert.Single(byGroup);
        Assert.Equal("Main_Alignment", byGroup[0].Label);

        IReadOnlyList<SelectListItem> combined = SelectListFilter.Filter(items, "surface", "Surfaces");
        Assert.Equal(2, combined.Count);
    }

    [Fact]
    public void XamlWindowLoader_StripsXClassAndFindsNamedElements()
    {
        RunOnSta(() =>
        {
            const string xaml = """
                <Window x:Class="Designer.SampleWindow"
                        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                        Title="Sample" Width="300" Height="200">
                  <StackPanel>
                    <TextBox x:Name="InputBox" Text="hello" />
                    <Button x:Name="RunBtn" Content="Run" />
                  </StackPanel>
                </Window>
                """;

            object loaded = XamlWindowLoader.ParseXaml(xaml, isLiteralString: true);
            Window window = Assert.IsType<Window>(loaded);
            IReadOnlyDictionary<string, object> named = XamlWindowLoader.FindNamedElements(window);

            Assert.True(named.ContainsKey("InputBox"));
            Assert.IsType<TextBox>(named["InputBox"]);
            Assert.True(named.ContainsKey("RunBtn"));
            Assert.IsType<Button>(named["RunBtn"]);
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
            throw captured;
    }
}
