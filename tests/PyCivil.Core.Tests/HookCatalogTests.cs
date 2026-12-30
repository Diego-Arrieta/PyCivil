using PyCivil.Core.Extensions;
using Xunit;

namespace PyCivil.Core.Tests;

public sealed class HookCatalogTests
{
    [Theory]
    [InlineData("app-init", true)]
    [InlineData("APP-IDLING", true)]
    [InlineData("sysvar-changed", true)]
    [InlineData("doc-created", true)]
    [InlineData("doc-opened", true)]
    [InlineData("doc-closing", true)]
    [InlineData("doc-activated", true)]
    [InlineData("doc-saving", true)]
    [InlineData("doc-saved", true)]
    [InlineData("doc-changed", true)]
    [InlineData("command-will-start", true)]
    [InlineData("command-ended", true)]
    [InlineData("command-cancelled", true)]
    [InlineData("unknown-event", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    public void IsKnownEvent_ClassifiesSupportedEvents(string eventName, bool expected)
    {
        Assert.Equal(expected, HookCatalog.IsKnownEvent(eventName));
    }

    [Fact]
    public void SupportedEvents_ContainsAllThirteenEvents()
    {
        Assert.Equal(13, HookCatalog.SupportedEvents.Count);
    }

    [Fact]
    public void Matches_NoFilter_MatchesAnyTargetIncludingNull()
    {
        ParsedHook hook = CreateHook(HookCatalog.DocSaved, filter: null);

        Assert.True(HookCatalog.Matches(hook, HookCatalog.DocSaved, null));
        Assert.True(HookCatalog.Matches(hook, HookCatalog.DocSaved, "road.dwg"));
        Assert.False(HookCatalog.Matches(hook, HookCatalog.DocSaving, "road.dwg"));
    }

    [Theory]
    [InlineData("LINE", "LINE", true)]
    [InlineData("LINE", "line", true)]
    [InlineData("LINE,PLINE", "PLINE", true)]
    [InlineData("LINE, PLINE , CIRCLE", "circle", true)]
    [InlineData("LINE,PLINE", "ARC", false)]
    [InlineData("PYCIVIL*", "PYCIVILINFO", true)]
    [InlineData("PYCIVIL*", "pycivilreload", true)]
    [InlineData("PYCIVIL*", "LINE", false)]
    [InlineData("*SAVE*", "QSAVE", true)]
    [InlineData("*SAVE*", "SAVEAS", true)]
    [InlineData("*SAVE*", "OPEN", false)]
    [InlineData("LINE, PYCIVIL*", "PYCIVILHOOKS", true)]
    public void Matches_FilterPatterns_EvaluateCaseInsensitively(string filter, string target, bool expected)
    {
        ParsedHook hook = CreateHook(HookCatalog.CommandEnded, filter);

        Assert.Equal(expected, HookCatalog.Matches(hook, HookCatalog.CommandEnded, target));
        Assert.False(HookCatalog.Matches(hook, HookCatalog.CommandEnded, null));
    }

    [Fact]
    public void Matches_EventName_IsCaseInsensitive()
    {
        ParsedHook hook = CreateHook("command-ended", "QSAVE");

        Assert.True(HookCatalog.Matches(hook, "COMMAND-ENDED", "qsave"));
    }

    private static ParsedHook CreateHook(string eventName, string? filter) =>
        new()
        {
            UniqueId = $"test.hooks.{eventName}",
            EventName = eventName,
            TargetFilter = filter,
            ScriptPath = @"C:\temp\hook.py",
            ExtensionName = "test",
        };
}
