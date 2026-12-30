using PyCivil.Core.Agent;
using PyCivil.Core.Config;
using Xunit;

namespace PyCivil.Core.Tests;

public sealed class AgentSessionStateTests
{
    [Fact]
    public void ManualMode_RequiresUserGrant_AndEnforcesDocumentMembership()
    {
        var session = new AgentSessionState(AgentSessionStartMode.Manual);
        Assert.Equal(SessionStatus.Inactive, session.Status);

        AgentException inactiveEx = Assert.Throws<AgentException>(
            () => session.EnsureDocumentAllowed("doc-1", allowNoDocument: false, ["doc-1"]));
        Assert.Equal(AgentErrorCodes.SessionInactive, inactiveEx.Code);
        Assert.Equal(AgentOutcome.NotRun, inactiveEx.Outcome);

        var grant = AgentUserGrant.CreateForUserAction();
        session.StartByUser(grant, ["doc-1"]);
        Assert.Equal(SessionStatus.Active, session.Status);
        Assert.NotNull(session.SessionId);
        Assert.True(session.ContainsDocument("doc-1"));

        session.EnsureDocumentAllowed("doc-1", allowNoDocument: false, ["doc-1", "doc-2"]);

        AgentException outsideEx = Assert.Throws<AgentException>(
            () => session.EnsureDocumentAllowed("doc-2", allowNoDocument: false, ["doc-1", "doc-2"]));
        Assert.Equal(AgentErrorCodes.DocumentNotInSession, outsideEx.Code);

        session.AddDocumentByUser(grant, "doc-2");
        session.EnsureDocumentAllowed("doc-2", allowNoDocument: false, ["doc-1", "doc-2"]);

        session.RemoveDocumentByUser(grant, "doc-1");
        Assert.Equal(SessionStatus.Active, session.Status);
        session.RemoveDocumentByUser(grant, "doc-2");
        Assert.Equal(SessionStatus.Inactive, session.Status);
    }

    [Fact]
    public void PauseStates_ReportDistinctErrors_AndOnlyUserResumes()
    {
        var session = new AgentSessionState(AgentSessionStartMode.Manual);
        var grant = AgentUserGrant.CreateForUserAction();
        session.StartByUser(grant, ["doc-1"]);

        session.PauseByUser();
        Assert.Equal(AgentErrorCodes.PausedByUser,
            Assert.Throws<AgentException>(() => session.EnsureDocumentAllowed("doc-1", false, ["doc-1"])).Code);
        session.ResumeByUser(grant);

        session.PauseByHost("Unexpected edit");
        Assert.Equal(AgentErrorCodes.PausedByHost,
            Assert.Throws<AgentException>(() => session.EnsureDocumentAllowed("doc-1", false, ["doc-1"])).Code);
        session.ResumeByUser(grant);

        session.PauseByAgent();
        Assert.Equal(AgentErrorCodes.PausedByAgent,
            Assert.Throws<AgentException>(() => session.EnsureDocumentAllowed("doc-1", false, ["doc-1"])).Code);
        session.ResumeByUser(grant);

        session.EnsureDocumentAllowed("doc-1", false, ["doc-1"]);
    }

    [Fact]
    public void AutoMode_ActivatesAutomatically_AndLocksEndByAgent()
    {
        var session = new AgentSessionState(AgentSessionStartMode.Auto);
        session.EnsureDocumentAllowed("doc-1", allowNoDocument: false, ["doc-1", "doc-2"]);
        Assert.Equal(SessionStatus.Active, session.Status);
        Assert.True(session.ContainsDocument("doc-2"));

        AgentException lockEx = Assert.Throws<AgentException>(() => session.EndByAgent());
        Assert.Equal(AgentErrorCodes.SessionLocked, lockEx.Code);

        session.OnDocumentClosed("doc-1");
        Assert.Equal(SessionStatus.Active, session.Status);
        session.OnDocumentClosed("doc-2");
        Assert.Equal(SessionStatus.Inactive, session.Status);
    }

    [Fact]
    public void RequestSession_RespectsCooldownWindow()
    {
        var session = new AgentSessionState(AgentSessionStartMode.Manual);
        DateTime t0 = new(2026, 12, 30, 10, 0, 0, DateTimeKind.Utc);
        Assert.True(session.TryRecordSessionRequest(t0, TimeSpan.FromMinutes(1)));
        Assert.False(session.TryRecordSessionRequest(t0.AddSeconds(30), TimeSpan.FromMinutes(1)));
        Assert.True(session.TryRecordSessionRequest(t0.AddSeconds(61), TimeSpan.FromMinutes(1)));
    }
}
