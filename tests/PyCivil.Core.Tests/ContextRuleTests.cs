using PyCivil.Core.Extensions;
using Xunit;

namespace PyCivil.Core.Tests;

public sealed class ContextRuleTests
{
    [Fact]
    public void ZeroDoc_AllowsExecutionWithoutOpenDocument()
    {
        IReadOnlyList<ContextRule> rules = [new ContextRule(ContextRuleType.ZeroDoc, [])];

        Assert.True(ContextRule.EvaluateAll(rules, [], hasActiveDocument: false));
        Assert.True(ContextRule.EvaluateAll(rules, [], hasActiveDocument: true));
        Assert.False(ContextRule.EvaluateAll([], [], hasActiveDocument: false));
        Assert.True(ContextRule.EvaluateAll([], [], hasActiveDocument: true));
    }

    [Theory]
    [InlineData(ContextRuleType.Any, new[] { "Alignment", "Corridor" }, new[] { "Corridor" }, true)]
    [InlineData(ContextRuleType.Any, new[] { "Alignment", "Corridor" }, new[] { "Line" }, false)]
    [InlineData(ContextRuleType.All, new[] { "Alignment", "Corridor" }, new[] { "Alignment", "Corridor", "Line" }, true)]
    [InlineData(ContextRuleType.All, new[] { "Alignment", "Corridor" }, new[] { "Alignment" }, false)]
    [InlineData(ContextRuleType.Exact, new[] { "Alignment", "Profile" }, new[] { "profile", "alignment" }, true)]
    [InlineData(ContextRuleType.Exact, new[] { "Alignment", "Profile" }, new[] { "Alignment", "Profile", "Line" }, false)]
    [InlineData(ContextRuleType.NotAny, new[] { "Hatch" }, new[] { "Alignment" }, true)]
    [InlineData(ContextRuleType.NotAny, new[] { "Hatch" }, new[] { "Hatch" }, false)]
    [InlineData(ContextRuleType.NotAll, new[] { "Alignment", "Corridor" }, new[] { "Alignment" }, true)]
    [InlineData(ContextRuleType.NotAll, new[] { "Alignment", "Corridor" }, new[] { "Alignment", "Corridor" }, false)]
    [InlineData(ContextRuleType.NotExact, new[] { "Line" }, new[] { "Line", "Polyline" }, true)]
    [InlineData(ContextRuleType.NotExact, new[] { "Line" }, new[] { "line" }, false)]
    public void Evaluate_MatchesExpectedRuleSemantics(
        ContextRuleType ruleType,
        string[] targets,
        string[] selected,
        bool expected)
    {
        var rule = new ContextRule(ruleType, targets);
        Assert.Equal(expected, rule.Evaluate(selected, hasActiveDocument: true));
        Assert.False(rule.Evaluate(selected, hasActiveDocument: false));
    }
}
