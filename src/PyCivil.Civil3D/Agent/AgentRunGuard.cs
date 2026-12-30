using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using PyCivil.Core.Agent;
using PyCivil.Core.Config;

namespace PyCivil.Civil3D.Agent;

/// <summary>
/// Wraps every agent script run in a document lock, outer AutoCAD transaction, close/save guards,
/// change tracking, interactive approval prompt (under <c>policy = ask</c>), and run record persistence.
/// </summary>
internal sealed class AgentRunGuard
{
    private const int MaxRecordedChangesPerBucket = 50;
    private readonly AgentDispatcher _dispatcher;
    private readonly AgentDocumentRegistry _docs;
    private readonly AgentPresenter _presenter;
    private readonly AgentRunRecordStore _runs;
    private readonly Func<IntPtr> _mainWindowHandleProvider;

    public AgentRunGuard(
        AgentDispatcher dispatcher,
        AgentDocumentRegistry docs,
        AgentPresenter presenter,
        AgentRunRecordStore runs,
        Func<IntPtr> mainWindowHandleProvider)
    {
        _dispatcher = dispatcher;
        _docs = docs;
        _presenter = presenter;
        _runs = runs;
        _mainWindowHandleProvider = mainWindowHandleProvider;
    }

    public JsonObject ExecuteRun(
        Document doc,
        string docKey,
        string mode,
        string title,
        string? reason,
        string script,
        string inputsJson,
        double timeoutSeconds,
        string? workspace,
        string? requestId,
        CancellationToken callerGone,
        JsonObject? sinceLastCall)
    {
        string runId = Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
        string normalizedMode = (mode ?? "query").Trim().ToLowerInvariant();
        if (normalizedMode is not ("query" or "dry_run" or "modify"))
            throw new AgentException(AgentErrorCodes.InvalidParams, $"Invalid run mode '{mode}'.", AgentOutcome.NotRun);

        AgentConfig preConfig = ReadAgentConfig();
        AgentPolicy prePolicy = preConfig.Policy;
        bool reckless = preConfig.Reckless;

        if (normalizedMode == "modify" && prePolicy == AgentPolicy.ReadOnly)
        {
            var refused = new JsonObject
            {
                ["status"] = "error",
                ["run_id"] = runId,
                ["mode"] = normalizedMode,
                ["decision"] = "not_run",
                ["error"] = new JsonObject
                {
                    ["type"] = AgentErrorCodes.PolicyReadOnly,
                    ["message"] = "Agent policy is set to 'readonly'; modify runs are refused.",
                },
            };
            _runs.WriteRun(runId, requestId, normalizedMode, title, reason, docKey, script, refused);
            throw new AgentException(
                AgentErrorCodes.PolicyReadOnly,
                "Agent policy is set to 'readonly'; modify runs are refused.",
                AgentOutcome.NotRun,
                requestId,
                runId);
        }

        var stopwatch = Stopwatch.StartNew();
        var tracker = new ChangeTracker(doc.Database);
        var warnings = new JsonArray();
        var blocked = new JsonArray();

        void OnBeginClose(object sender, DocumentBeginCloseEventArgs e)
        {
            try
            {
                e.Veto();
                blocked.Add("document_close");
            }
            catch
            {
            }
        }

        void OnBeginSave(object sender, DatabaseIOEventArgs e)
        {
            warnings.Add($"Save attempted during agent run: {e.FileName}");
        }

        AgentScriptBridge bridge;
        bool txLeaked = false;
        string decision = "rolled_back";
        string status = "ok";
        string? approval = null;
        JsonObject? errorObj = null;
        JsonObject changesJson;

        using (DocumentLock docLock = doc.LockDocument(DocumentLockMode.Write, "PYCIVIL_AGENT", $"Agent: {title}", promptIfFails: false))
        using (_docs.SuspendUserTracking(doc.Database))
        {
            doc.BeginDocumentClose += OnBeginClose;
            doc.Database.BeginSave += OnBeginSave;
            tracker.Attach();

            using Transaction outerTr = doc.Database.TransactionManager.StartTransaction();
            int baseTxCount = GetActiveTransactionCount(doc.Database);

            try
            {
                using (_dispatcher.BeginScript(TimeSpan.FromSeconds(timeoutSeconds), runId, requestId))
                {
                    bridge = AgentScriptRunner.Execute(
                        doc,
                        script,
                        inputsJson,
                        timeoutSeconds,
                        reckless,
                        workspace,
                        $"agent.{normalizedMode}");
                }

                // Abort any inner transactions the script left open.
                int remaining = GetActiveTransactionCount(doc.Database);
                if (remaining > baseTxCount)
                {
                    txLeaked = true;
                    while (GetActiveTransactionCount(doc.Database) > baseTxCount)
                    {
                        Transaction? top = doc.Database.TransactionManager.TopTransaction;
                        if (top is null || ReferenceEquals(top, outerTr))
                            break;
                        top.Abort();
                        top.Dispose();
                    }
                }

                changesJson = tracker.BuildSummary(outerTr);

                if (bridge.TimedOut)
                {
                    outerTr.Abort();
                    status = "error";
                    decision = "rolled_back";
                    errorObj = new JsonObject
                    {
                        ["type"] = AgentErrorCodes.Timeout,
                        ["message"] = bridge.ErrorMessage ?? "Script exceeded its timeout limit.",
                        ["traceback"] = bridge.Traceback,
                    };
                }
                else if (!string.IsNullOrEmpty(bridge.ErrorType))
                {
                    outerTr.Abort();
                    status = "error";
                    decision = "rolled_back";
                    errorObj = new JsonObject
                    {
                        ["type"] = bridge.ErrorType,
                        ["message"] = bridge.ErrorMessage ?? "Script failed.",
                        ["traceback"] = bridge.Traceback,
                    };
                }
                else if (txLeaked)
                {
                    outerTr.Abort();
                    status = "error";
                    decision = "rolled_back";
                    errorObj = new JsonObject
                    {
                        ["type"] = AgentErrorCodes.TransactionLeftOpen,
                        ["message"] = "Script returned with one or more inner AutoCAD transactions still open. All changes were rolled back.",
                    };
                }
                else if (normalizedMode == "query")
                {
                    outerTr.Abort();
                    decision = "rolled_back";
                    if (tracker.HasChanges)
                    {
                        status = "error";
                        errorObj = new JsonObject
                        {
                            ["type"] = AgentErrorCodes.QueryModifiedModel,
                            ["message"] = "Read-only query modified the drawing database. All changes were rolled back.",
                        };
                    }
                }
                else if (normalizedMode == "dry_run")
                {
                    outerTr.Abort();
                    decision = "dry_run";
                }
                else
                {
                    AgentPolicy postPolicy = ReadAgentConfig().Policy;
                    AgentPolicy effective = Stricter(prePolicy, postPolicy);
                    if (effective == AgentPolicy.ReadOnly)
                    {
                        outerTr.Abort();
                        status = "error";
                        decision = "rolled_back";
                        errorObj = new JsonObject
                        {
                            ["type"] = AgentErrorCodes.PolicyReadOnly,
                            ["message"] = "Policy changed to 'readonly' before commit. All changes were rolled back.",
                        };
                    }
                    else if (effective == AgentPolicy.Auto)
                    {
                        outerTr.Commit();
                        decision = tracker.HasChanges ? "committed" : "no_changes";
                        approval = tracker.HasChanges ? "auto" : "none";
                    }
                    else
                    {
                        if (!tracker.HasChanges)
                        {
                            outerTr.Commit();
                            decision = "no_changes";
                            approval = "none";
                        }
                        else if (callerGone.IsCancellationRequested)
                        {
                            outerTr.Abort();
                            status = "rejected";
                            decision = "discarded_caller_gone";
                            approval = "rejected";
                        }
                        else
                        {
                            doc.Database.TransactionManager.QueueForGraphicsFlush();
                            ObjectId[] previewIds = tracker.ChangedObjectIds();
                            _presenter.HighlightTemporary(doc, previewIds);
                            AgentUser32.FlashWindow(_mainWindowHandleProvider());

                            string summary = changesJson["summary"]?.GetValue<string>() ?? "changes detected";
                            string promptText =
                                $"MCP agent wants to modify '{Path.GetFileName(doc.Name)}'.\n\n"
                                + $"Title: {title}\n"
                                + (string.IsNullOrWhiteSpace(reason) ? string.Empty : $"Reason: {reason}\n")
                                + $"Changes: {summary}\n\n"
                                + "Keep these changes? (Yes = Commit as one Undo, No = Roll back)";

                            System.Windows.Forms.DialogResult answer = System.Windows.Forms.MessageBox.Show(
                                promptText,
                                "PyCivil Agent — Approve Changes",
                                System.Windows.Forms.MessageBoxButtons.YesNo,
                                System.Windows.Forms.MessageBoxIcon.Question,
                                System.Windows.Forms.MessageBoxDefaultButton.Button2);

                            _presenter.UnhighlightTemporary(doc, previewIds);

                            if (answer == System.Windows.Forms.DialogResult.Yes && !callerGone.IsCancellationRequested)
                            {
                                outerTr.Commit();
                                decision = "committed";
                                approval = "user";
                            }
                            else
                            {
                                outerTr.Abort();
                                status = "rejected";
                                decision = callerGone.IsCancellationRequested ? "discarded_caller_gone" : "rejected";
                                approval = "rejected";
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                try { outerTr.Abort(); } catch { }
                status = "error";
                decision = "rolled_back";
                changesJson = tracker.BuildSummary(null);
                errorObj = new JsonObject
                {
                    ["type"] = ex.GetType().Name,
                    ["message"] = ex.Message,
                };
                bridge = new AgentScriptBridge();
            }
            finally
            {
                tracker.Detach();
                doc.BeginDocumentClose -= OnBeginClose;
                doc.Database.BeginSave -= OnBeginSave;
            }
        }

        stopwatch.Stop();

        var response = new JsonObject
        {
            ["status"] = status,
            ["run_id"] = runId,
            ["mode"] = normalizedMode,
            ["decision"] = decision,
            ["engine"] = PyCivilApp.ScriptEngine.EngineName,
            ["elapsed_ms"] = (long)stopwatch.Elapsed.TotalMilliseconds,
        };

        if (approval is not null)
            response["approval"] = approval;
        if (reckless)
            response["reckless"] = true;
        if (sinceLastCall is not null)
            response["since_last_call"] = sinceLastCall;
        if (errorObj is not null)
            response["error"] = errorObj;

        if (!string.IsNullOrEmpty(bridge.ResultJson))
        {
            try
            {
                response["result"] = JsonNode.Parse(bridge.ResultJson);
            }
            catch (JsonException)
            {
                response["result"] = bridge.ResultJson;
            }
        }

        if (!string.IsNullOrEmpty(bridge.Output))
        {
            response["output"] = bridge.Output;
            if (bridge.OutputTruncated)
                response["output_truncated"] = true;
        }

        response["changes"] = changesJson;
        if (warnings.Count > 0)
            response["warnings"] = warnings;
        if (blocked.Count > 0)
            response["blocked"] = blocked;

        _runs.WriteRun(runId, requestId, normalizedMode, title, reason, docKey, script, response);
        _runs.PruneOldRuns();
        return response;
    }

    private static AgentConfig ReadAgentConfig()
    {
        try
        {
            return PyCivilApp.ConfigStore.Load().Agent ?? new AgentConfig();
        }
        catch
        {
            return PyCivilApp.Config.Agent ?? new AgentConfig();
        }
    }

    private static AgentPolicy Stricter(AgentPolicy a, AgentPolicy b) => (AgentPolicy)Math.Min((int)a, (int)b);

    private static int GetActiveTransactionCount(Database db)
    {
        try
        {
            return db.TransactionManager.NumberOfActiveTransactions;
        }
        catch
        {
            return 0;
        }
    }

    private sealed class ChangeTracker
    {
        private readonly Database _db;
        private readonly HashSet<ObjectId> _added = [];
        private readonly HashSet<ObjectId> _modified = [];
        private readonly HashSet<ObjectId> _erased = [];

        public ChangeTracker(Database db)
        {
            _db = db;
        }

        public bool HasChanges => _added.Count > 0 || _modified.Count > 0 || _erased.Count > 0;

        public void Attach()
        {
            _db.ObjectAppended += OnAppended;
            _db.ObjectModified += OnModified;
            _db.ObjectErased += OnErased;
        }

        public void Detach()
        {
            _db.ObjectAppended -= OnAppended;
            _db.ObjectModified -= OnModified;
            _db.ObjectErased -= OnErased;
        }

        public ObjectId[] ChangedObjectIds()
        {
            var set = new HashSet<ObjectId>(_added);
            foreach (ObjectId id in _modified)
                set.Add(id);
            return set.ToArray();
        }

        public JsonObject BuildSummary(Transaction? tr)
        {
            var byType = new Dictionary<string, int>(StringComparer.Ordinal);
            JsonArray addedArr = DescribeIds(_added, tr, byType);
            JsonArray modifiedArr = DescribeIds(_modified.Except(_added), tr, byType);
            var erasedArr = new JsonArray();
            foreach (ObjectId id in _erased.Take(MaxRecordedChangesPerBucket))
                erasedArr.Add(id.Handle.ToString());

            var byTypeJson = new JsonObject();
            foreach (KeyValuePair<string, int> kvp in byType.OrderByDescending(k => k.Value))
                byTypeJson[kvp.Key] = kvp.Value;

            var parts = new List<string>();
            if (_added.Count > 0) parts.Add($"added {_added.Count}");
            if (_modified.Count > 0) parts.Add($"modified {_modified.Count}");
            if (_erased.Count > 0) parts.Add($"erased {_erased.Count}");

            return new JsonObject
            {
                ["summary"] = parts.Count > 0 ? string.Join(", ", parts) : "no changes",
                ["added_count"] = _added.Count,
                ["modified_count"] = _modified.Count,
                ["erased_count"] = _erased.Count,
                ["by_type"] = byTypeJson,
                ["added"] = addedArr,
                ["modified"] = modifiedArr,
                ["erased"] = erasedArr,
            };
        }

        private static JsonArray DescribeIds(IEnumerable<ObjectId> ids, Transaction? tr, Dictionary<string, int> byType)
        {
            var arr = new JsonArray();
            int count = 0;
            foreach (ObjectId id in ids)
            {
                string typeName = "DBObject";
                string layer = string.Empty;
                if (tr is not null && !id.IsNull && !id.IsErased)
                {
                    try
                    {
                        DBObject obj = tr.GetObject(id, OpenMode.ForRead, openErased: false);
                        typeName = obj.GetType().Name;
                        if (obj is Entity ent)
                            layer = ent.Layer;
                    }
                    catch
                    {
                    }
                }

                byType[typeName] = byType.TryGetValue(typeName, out int c) ? c + 1 : 1;

                if (count < MaxRecordedChangesPerBucket)
                {
                    var item = new JsonObject
                    {
                        ["handle"] = id.Handle.ToString(),
                        ["type"] = typeName,
                    };
                    if (!string.IsNullOrEmpty(layer))
                        item["layer"] = layer;
                    arr.Add(item);
                    count++;
                }
            }

            return arr;
        }

        private void OnAppended(object sender, ObjectEventArgs e)
        {
            if (e.DBObject is not null && !e.DBObject.ObjectId.IsNull)
                _added.Add(e.DBObject.ObjectId);
        }

        private void OnModified(object sender, ObjectEventArgs e)
        {
            if (e.DBObject is not null && !e.DBObject.ObjectId.IsNull)
                _modified.Add(e.DBObject.ObjectId);
        }

        private void OnErased(object sender, ObjectErasedEventArgs e)
        {
            if (e.DBObject is null || e.DBObject.ObjectId.IsNull)
                return;
            if (e.Erased)
                _erased.Add(e.DBObject.ObjectId);
            else
                _added.Add(e.DBObject.ObjectId);
        }
    }
}
