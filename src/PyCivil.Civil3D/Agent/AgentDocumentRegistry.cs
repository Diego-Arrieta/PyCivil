using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using PyCivil.Core.Agent;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace PyCivil.Civil3D.Agent;

/// <summary>
/// Tracks open AutoCAD/Civil 3D drawings with stable opaque keys (<c>doc-&lt;12hex&gt;-&lt;seq&gt;</c>)
/// and records user edits and document switches between agent requests (<c>since_last_call</c>).
/// </summary>
internal sealed class AgentDocumentRegistry : IDisposable
{
    private readonly AgentSessionState _session;
    private readonly object _lock = new();
    private readonly Dictionary<Document, DocEntry> _byDoc = [];
    private readonly Dictionary<string, DocEntry> _byKey = new(StringComparer.Ordinal);
    private readonly HashSet<Database> _attachedDbs = [];
    private readonly HashSet<Database> _suppressedDbs = [];
    private readonly List<JsonObject> _joined = [];
    private readonly List<JsonObject> _left = [];
    private readonly Dictionary<string, EditCounts> _userEdits = new(StringComparer.Ordinal);
    private string? _lastActiveKey;
    private int _sequence;
    private bool _hooked;

    public AgentDocumentRegistry(AgentSessionState session)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    public void Attach()
    {
        if (_hooked)
            return;

        _hooked = true;
        try
        {
            DocumentCollection docs = AcadApp.DocumentManager;
            docs.DocumentCreated += OnDocumentCreated;
            docs.DocumentActivated += OnDocumentActivated;
            docs.DocumentToBeDestroyed += OnDocumentToBeDestroyed;

            foreach (Document doc in docs)
                RegisterDocument(doc, recordJoin: false);

            Document? active = docs.MdiActiveDocument;
            if (active is not null)
                _lastActiveKey = GetOrRegisterKey(active);
        }
        catch
        {
            // Headless hosts may not support DocumentManager events.
        }
    }

    public void Dispose()
    {
        if (!_hooked)
            return;
        _hooked = false;

        try
        {
            DocumentCollection docs = AcadApp.DocumentManager;
            docs.DocumentCreated -= OnDocumentCreated;
            docs.DocumentActivated -= OnDocumentActivated;
            docs.DocumentToBeDestroyed -= OnDocumentToBeDestroyed;
        }
        catch
        {
            // Ignore shutdown errors.
        }

        lock (_lock)
        {
            foreach (Database db in _attachedDbs.ToArray())
                DetachDatabase(db);
            _attachedDbs.Clear();
            _suppressedDbs.Clear();
            _byDoc.Clear();
            _byKey.Clear();
        }
    }

    public IDisposable SuspendUserTracking(Database db)
    {
        lock (_lock)
            _suppressedDbs.Add(db);

        return new TrackScope(this, db);
    }

    public IReadOnlyList<string> GetOpenDocumentKeys()
    {
        SyncOpenDocuments();
        lock (_lock)
            return _byKey.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
    }

    public string? GetActiveDocumentKey()
    {
        SyncOpenDocuments();
        Document? active = TryGetActiveDocument();
        if (active is null)
            return null;

        return GetOrRegisterKey(active);
    }

    public string GetOrRegisterKey(Document doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        lock (_lock)
        {
            if (_byDoc.TryGetValue(doc, out DocEntry? existing))
                return existing.Key;
        }

        return RegisterDocument(doc, recordJoin: false).Key;
    }

    public (Document Document, string Key) ResolveDocument(string? key, bool requireActive = false)
    {
        SyncOpenDocuments();

        if (string.IsNullOrWhiteSpace(key))
        {
            Document? active = TryGetActiveDocument()
                ?? throw new AgentException(AgentErrorCodes.NoActiveDocument, "No drawing is currently open in Civil 3D.", AgentOutcome.NotRun);
            return (active, GetOrRegisterKey(active));
        }

        string trimmed = key.Trim();
        DocEntry? entry;
        lock (_lock)
        {
            if (!_byKey.TryGetValue(trimmed, out entry))
            {
                DocEntry[] titleMatches = _byKey.Values
                    .Where(e => string.Equals(e.Title, trimmed, StringComparison.OrdinalIgnoreCase)
                        || (!string.IsNullOrEmpty(e.FilePath) && string.Equals(e.FilePath, trimmed, StringComparison.OrdinalIgnoreCase)))
                    .ToArray();

                string hint = titleMatches.Length == 1
                    ? $" Did you mean document key '{titleMatches[0].Key}'?"
                    : " Call get_context to list open_documents[].key.";
                throw new AgentException(
                    AgentErrorCodes.UnknownDocument,
                    $"No open drawing has key '{trimmed}'.{hint}",
                    AgentOutcome.NotRun);
            }
        }

        if (requireActive)
        {
            Document? active = TryGetActiveDocument();
            if (!ReferenceEquals(active, entry.Document))
            {
                throw new AgentException(
                    AgentErrorCodes.WrongDocument,
                    $"Drawing '{entry.Title}' ({entry.Key}) must be the active drawing for this operation.",
                    AgentOutcome.NotRun);
            }
        }

        return (entry.Document, entry.Key);
    }

    public JsonArray GetOpenDocumentsSummary(AgentSessionState session)
    {
        SyncOpenDocuments();
        Document? active = TryGetActiveDocument();
        var array = new JsonArray();

        lock (_lock)
        {
            foreach (DocEntry entry in _byKey.Values.OrderBy(e => e.Sequence))
            {
                bool isActive = ReferenceEquals(entry.Document, active);
                bool isReadOnly = false;
                try { isReadOnly = entry.Document.IsReadOnly; } catch { }

                array.Add(new JsonObject
                {
                    ["key"] = entry.Key,
                    ["title"] = entry.Title,
                    ["path"] = entry.FilePath,
                    ["is_active"] = isActive,
                    ["is_readonly"] = isReadOnly,
                    ["in_session"] = session.ContainsDocument(entry.Key),
                });
            }
        }

        return array;
    }

    public JsonObject? DrainSinceLastCall()
    {
        SyncOpenDocuments();
        string? currentActiveKey = GetActiveDocumentKey();

        lock (_lock)
        {
            JsonObject? delta = null;
            void EnsureDelta() => delta ??= new JsonObject();

            if (_joined.Count > 0 || _left.Count > 0)
            {
                EnsureDelta();
                var docs = new JsonObject();
                if (_joined.Count > 0)
                {
                    var j = new JsonArray();
                    foreach (JsonObject item in _joined)
                        j.Add(item.DeepClone());
                    docs["joined"] = j;
                    _joined.Clear();
                }
                if (_left.Count > 0)
                {
                    var l = new JsonArray();
                    foreach (JsonObject item in _left)
                        l.Add(item.DeepClone());
                    docs["left"] = l;
                    _left.Clear();
                }

                delta!["documents"] = docs;
            }

            if (currentActiveKey != _lastActiveKey)
            {
                _lastActiveKey = currentActiveKey;
                EnsureDelta();
                delta!["active_document"] = currentActiveKey is not null && _byKey.TryGetValue(currentActiveKey, out DocEntry? activeEntry)
                    ? new JsonObject { ["key"] = activeEntry.Key, ["title"] = activeEntry.Title }
                    : null;
            }

            if (_userEdits.Count > 0)
            {
                EnsureDelta();
                var edits = new JsonArray();
                foreach (KeyValuePair<string, EditCounts> kvp in _userEdits)
                {
                    if (!kvp.Value.HasAny)
                        continue;
                    string title = _byKey.TryGetValue(kvp.Key, out DocEntry? e) ? e.Title : kvp.Key;
                    edits.Add(new JsonObject
                    {
                        ["document"] = kvp.Key,
                        ["document_title"] = title,
                        ["added_count"] = kvp.Value.Added,
                        ["modified_count"] = kvp.Value.Modified,
                        ["erased_count"] = kvp.Value.Erased,
                    });
                }

                _userEdits.Clear();
                if (edits.Count > 0)
                    delta!["edits"] = edits;
            }

            return delta;
        }
    }

    private void SyncOpenDocuments()
    {
        try
        {
            foreach (Document doc in AcadApp.DocumentManager)
                _ = GetOrRegisterKey(doc);
        }
        catch
        {
            // Ignore when DocumentManager is unavailable.
        }
    }

    private DocEntry RegisterDocument(Document doc, bool recordJoin)
    {
        lock (_lock)
        {
            if (_byDoc.TryGetValue(doc, out DocEntry? existing))
                return existing;

            int seq = ++_sequence;
            string key = $"doc-{Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant()}-{seq}";
            string filePath = TryGetFilePath(doc);
            string title = !string.IsNullOrWhiteSpace(filePath)
                ? Path.GetFileName(filePath)
                : SafeDocName(doc);

            var entry = new DocEntry(doc, key, seq, title, filePath);
            _byDoc[doc] = entry;
            _byKey[key] = entry;

            Database? db = TryGetDatabase(doc);
            if (db is not null && _attachedDbs.Add(db))
                AttachDatabase(db);

            if (recordJoin)
                _joined.Add(new JsonObject { ["key"] = key, ["title"] = title });

            return entry;
        }
    }

    private void OnDocumentCreated(object? sender, DocumentCollectionEventArgs e)
    {
        if (e.Document is null)
            return;

        DocEntry entry = RegisterDocument(e.Document, recordJoin: true);
        _session.EnsureAutoSession([entry.Key]);
    }

    private void OnDocumentActivated(object? sender, DocumentCollectionEventArgs e)
    {
        if (e.Document is null)
            return;

        _ = RegisterDocument(e.Document, recordJoin: false);
    }

    private void OnDocumentToBeDestroyed(object? sender, DocumentCollectionEventArgs e)
    {
        if (e.Document is null)
            return;

        string? closedKey = null;
        lock (_lock)
        {
            if (_byDoc.Remove(e.Document, out DocEntry? entry))
            {
                closedKey = entry.Key;
                _byKey.Remove(entry.Key);
                _userEdits.Remove(entry.Key);
                _left.Add(new JsonObject { ["key"] = entry.Key, ["title"] = entry.Title });
            }

            Database? db = TryGetDatabase(e.Document);
            if (db is not null && _attachedDbs.Remove(db))
                DetachDatabase(db);
        }

        if (closedKey is not null)
            _session.OnDocumentClosed(closedKey);
    }

    private void AttachDatabase(Database db)
    {
        try
        {
            db.ObjectAppended += OnObjectAppended;
            db.ObjectModified += OnObjectModified;
            db.ObjectErased += OnObjectErased;
        }
        catch
        {
            // Ignore database event subscription failures.
        }
    }

    private void DetachDatabase(Database db)
    {
        try
        {
            db.ObjectAppended -= OnObjectAppended;
            db.ObjectModified -= OnObjectModified;
            db.ObjectErased -= OnObjectErased;
        }
        catch
        {
            // Ignore teardown failures.
        }
    }

    private void OnObjectAppended(object? sender, ObjectEventArgs e) =>
        RecordUserEdit(sender as Database, EditKind.Added);

    private void OnObjectModified(object? sender, ObjectEventArgs e) =>
        RecordUserEdit(sender as Database, EditKind.Modified);

    private void OnObjectErased(object? sender, ObjectErasedEventArgs e) =>
        RecordUserEdit(sender as Database, e.Erased ? EditKind.Erased : EditKind.Added);

    private void RecordUserEdit(Database? db, EditKind kind)
    {
        if (db is null)
            return;

        lock (_lock)
        {
            if (_suppressedDbs.Contains(db))
                return;

            DocEntry? entry = _byDoc.Values.FirstOrDefault(d => ReferenceEquals(TryGetDatabase(d.Document), db));
            if (entry is null)
                return;

            if (!_userEdits.TryGetValue(entry.Key, out EditCounts? counts))
            {
                counts = new EditCounts();
                _userEdits[entry.Key] = counts;
            }

            if (kind == EditKind.Added) counts.Added++;
            else if (kind == EditKind.Modified) counts.Modified++;
            else counts.Erased++;
        }
    }

    private static Document? TryGetActiveDocument()
    {
        try { return AcadApp.DocumentManager.MdiActiveDocument; }
        catch { return null; }
    }

    private static Database? TryGetDatabase(Document? doc)
    {
        try { return doc?.Database; }
        catch { return null; }
    }

    private static string TryGetFilePath(Document doc)
    {
        try { return doc.Database?.Filename ?? string.Empty; }
        catch { return string.Empty; }
    }

    private static string SafeDocName(Document doc)
    {
        try { return doc.Name ?? "Drawing"; }
        catch { return "Drawing"; }
    }

    private enum EditKind { Added, Modified, Erased }

    private sealed class EditCounts
    {
        public int Added;
        public int Modified;
        public int Erased;
        public bool HasAny => Added > 0 || Modified > 0 || Erased > 0;
    }

    private sealed record DocEntry(Document Document, string Key, int Sequence, string Title, string FilePath);

    private sealed class TrackScope(AgentDocumentRegistry owner, Database db) : IDisposable
    {
        public void Dispose()
        {
            lock (owner._lock)
                owner._suppressedDbs.Remove(db);
        }
    }
}
