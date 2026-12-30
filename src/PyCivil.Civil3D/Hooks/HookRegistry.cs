using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using PyCivil.Core.Diagnostics;
using PyCivil.Core.Extensions;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace PyCivil.Civil3D.Hooks;

/// <summary>
/// Manages lazy AutoCAD / Civil 3D event subscriptions for discovered PyCivil hook scripts.
/// Guarantees clean teardown on reload so handlers are never duplicated.
/// </summary>
internal sealed class HookRegistry
{
    private static readonly TimeSpan IdleThrottleInterval = TimeSpan.FromMilliseconds(1000);

    private sealed class DocChangeCounts
    {
        public int Added;
        public int Modified;
        public int Erased;

        public bool HasChanges => Added > 0 || Modified > 0 || Erased > 0;

        public void Reset()
        {
            Added = 0;
            Modified = 0;
            Erased = 0;
        }
    }

    private readonly HookDispatcher _dispatcher = new();
    private readonly List<ParsedHook> _hooks = [];
    private readonly List<string> _libraryPaths = [];
    private readonly Dictionary<string, string> _extensionRoots = new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<Document> _attachedDocs = [];
    private readonly HashSet<Database> _attachedDbs = [];
    private readonly Dictionary<Database, DocChangeCounts> _changeCounts = [];

    private bool _idleSubscribed;
    private bool _sysVarSubscribed;
    private bool _docMgrSubscribed;

    private bool _needDocClosing;
    private bool _needCommandWillStart;
    private bool _needCommandEnded;
    private bool _needCommandCancelled;
    private bool _needDocSaving;
    private bool _needDocSaved;
    private bool _needDocChanged;

    private DateTime _lastIdleDispatchUtc = DateTime.MinValue;

    public void Register(
        IReadOnlyList<ParsedHook> hooks,
        IReadOnlyList<string> libraryPaths,
        IReadOnlyDictionary<string, string> extensionRoots)
    {
        UnregisterAll();

        _libraryPaths.AddRange(libraryPaths);
        foreach (KeyValuePair<string, string> kvp in extensionRoots)
            _extensionRoots[kvp.Key] = kvp.Value;

        foreach (ParsedHook hook in hooks)
        {
            if (!HookCatalog.IsKnownEvent(hook.EventName))
            {
                PyCivilLog.Warn(
                    "Hooks",
                    $"Ignoring hook '{hook.UniqueId}' with unknown event '{hook.EventName}'.");
                continue;
            }

            _hooks.Add(hook);
        }

        if (_hooks.Count == 0)
            return;

        bool needAppIdle = HasEvent(HookCatalog.AppIdling);
        bool needSysVar = HasEvent(HookCatalog.SysVarChanged);
        bool needDocCreated = HasEvent(HookCatalog.DocCreated);
        bool needDocOpened = HasEvent(HookCatalog.DocOpened);
        bool needDocActivated = HasEvent(HookCatalog.DocActivated);

        _needDocClosing = HasEvent(HookCatalog.DocClosing);
        _needCommandWillStart = HasEvent(HookCatalog.CommandWillStart);
        _needCommandEnded = HasEvent(HookCatalog.CommandEnded);
        _needCommandCancelled = HasEvent(HookCatalog.CommandCancelled);
        _needDocSaving = HasEvent(HookCatalog.DocSaving);
        _needDocSaved = HasEvent(HookCatalog.DocSaved);
        _needDocChanged = HasEvent(HookCatalog.DocChanged);

        bool needPerDoc = _needDocClosing || _needCommandWillStart || _needCommandEnded || _needCommandCancelled || _needDocChanged;
        bool needPerDb = _needDocSaving || _needDocSaved || _needDocChanged;
        bool needDocMgr = needDocCreated || needDocOpened || needDocActivated || needPerDoc || needPerDb;

        if (needAppIdle)
            SubscribeIdle();

        if (needSysVar)
            SubscribeSysVar();

        if (needDocMgr)
        {
            SubscribeDocManager();
            AttachExistingDocuments();
        }

        PyCivilLog.Info("Hooks", $"Registered {_hooks.Count} hook(s).");

        // Fire app-init after subscriptions are active.
        if (HasEvent(HookCatalog.AppInit))
        {
            Document? activeDoc = TryGetActiveDocument();
            var context = new HookEventContext
            {
                EventName = HookCatalog.AppInit,
                DocumentName = activeDoc?.Name,
            };
            _dispatcher.Dispatch(_hooks, _libraryPaths, _extensionRoots, context, sender: this, rawEventArgs: EventArgs.Empty, document: activeDoc);
        }
    }

    public void UnregisterAll()
    {
        if (_idleSubscribed)
        {
            TryIgnore(() => AcadApp.Idle -= OnAppIdle);
            _idleSubscribed = false;
        }

        if (_sysVarSubscribed)
        {
            TryIgnore(() => AcadApp.SystemVariableChanged -= OnSystemVariableChanged);
            _sysVarSubscribed = false;
        }

        if (_docMgrSubscribed)
        {
            TryIgnore(() =>
            {
                DocumentCollection docs = AcadApp.DocumentManager;
                docs.DocumentCreated -= OnDocumentCreated;
                docs.DocumentActivated -= OnDocumentActivated;
                docs.DocumentToBeDestroyed -= OnDocumentToBeDestroyed;
            });
            _docMgrSubscribed = false;
        }

        foreach (Document doc in _attachedDocs.ToArray())
            DetachDocumentEvents(doc);

        foreach (Database db in _attachedDbs.ToArray())
            DetachDatabaseEvents(db);

        _attachedDocs.Clear();
        _attachedDbs.Clear();
        _changeCounts.Clear();

        _needDocClosing = false;
        _needCommandWillStart = false;
        _needCommandEnded = false;
        _needCommandCancelled = false;
        _needDocSaving = false;
        _needDocSaved = false;
        _needDocChanged = false;
        _lastIdleDispatchUtc = DateTime.MinValue;

        _hooks.Clear();
        _libraryPaths.Clear();
        _extensionRoots.Clear();
        _dispatcher.ResetStats();
    }

    public IReadOnlyList<HookDiagnosticEntry> GetDiagnostics() =>
        _hooks.Select(_dispatcher.ToDiagnostic).ToArray();

    private bool HasEvent(string eventName) =>
        _hooks.Any(h => string.Equals(h.EventName, eventName, StringComparison.OrdinalIgnoreCase));

    private void SubscribeIdle()
    {
        try
        {
            AcadApp.Idle += OnAppIdle;
            _idleSubscribed = true;
        }
        catch (Exception ex)
        {
            PyCivilLog.Warn("Hooks", $"Could not subscribe to Idle event: {ex.Message}");
        }
    }

    private void SubscribeSysVar()
    {
        try
        {
            AcadApp.SystemVariableChanged += OnSystemVariableChanged;
            _sysVarSubscribed = true;
        }
        catch (Exception ex)
        {
            PyCivilLog.Warn("Hooks", $"Could not subscribe to SystemVariableChanged event: {ex.Message}");
        }
    }

    private void SubscribeDocManager()
    {
        try
        {
            DocumentCollection docs = AcadApp.DocumentManager;
            docs.DocumentCreated += OnDocumentCreated;
            docs.DocumentActivated += OnDocumentActivated;
            docs.DocumentToBeDestroyed += OnDocumentToBeDestroyed;
            _docMgrSubscribed = true;
        }
        catch (Exception ex)
        {
            PyCivilLog.Warn("Hooks", $"Could not subscribe to DocumentManager events: {ex.Message}");
        }
    }

    private void AttachExistingDocuments()
    {
        try
        {
            foreach (Document doc in AcadApp.DocumentManager)
                AttachDocumentAndDatabase(doc);
        }
        catch
        {
            // Headless startup may have zero open documents.
        }
    }

    private void AttachDocumentAndDatabase(Document? doc)
    {
        if (doc is null)
            return;

        if (_attachedDocs.Add(doc))
        {
            TryIgnore(() =>
            {
                if (_needDocClosing)
                    doc.BeginDocumentClose += OnBeginDocumentClose;
                if (_needCommandWillStart)
                    doc.CommandWillStart += OnCommandWillStart;
                if (_needCommandEnded || _needDocChanged)
                    doc.CommandEnded += OnCommandEnded;
                if (_needCommandCancelled)
                    doc.CommandCancelled += OnCommandCancelled;
            });
        }

        Database? db = TryGetDatabase(doc);
        if (db is not null && _attachedDbs.Add(db))
        {
            if (_needDocChanged && !_changeCounts.ContainsKey(db))
                _changeCounts[db] = new DocChangeCounts();

            TryIgnore(() =>
            {
                if (_needDocSaving)
                    db.BeginSave += OnDatabaseBeginSave;
                if (_needDocSaved)
                    db.SaveComplete += OnDatabaseSaveComplete;
                if (_needDocChanged)
                {
                    db.ObjectAppended += OnDatabaseObjectAppended;
                    db.ObjectModified += OnDatabaseObjectModified;
                    db.ObjectErased += OnDatabaseObjectErased;
                }
            });
        }
    }

    private void DetachDocumentEvents(Document doc)
    {
        TryIgnore(() =>
        {
            doc.BeginDocumentClose -= OnBeginDocumentClose;
            doc.CommandWillStart -= OnCommandWillStart;
            doc.CommandEnded -= OnCommandEnded;
            doc.CommandCancelled -= OnCommandCancelled;
        });
    }

    private void DetachDatabaseEvents(Database db)
    {
        TryIgnore(() =>
        {
            db.BeginSave -= OnDatabaseBeginSave;
            db.SaveComplete -= OnDatabaseSaveComplete;
            db.ObjectAppended -= OnDatabaseObjectAppended;
            db.ObjectModified -= OnDatabaseObjectModified;
            db.ObjectErased -= OnDatabaseObjectErased;
        });
    }

    private void OnAppIdle(object? sender, EventArgs e)
    {
        DateTime now = DateTime.UtcNow;
        if (now - _lastIdleDispatchUtc < IdleThrottleInterval)
            return;

        _lastIdleDispatchUtc = now;
        Document? doc = TryGetActiveDocument();
        var context = new HookEventContext
        {
            EventName = HookCatalog.AppIdling,
            DocumentName = doc?.Name,
        };
        _dispatcher.Dispatch(_hooks, _libraryPaths, _extensionRoots, context, sender, e, doc);
    }

    private void OnSystemVariableChanged(object? sender, Autodesk.AutoCAD.ApplicationServices.SystemVariableChangedEventArgs e)
    {
        Document? doc = TryGetActiveDocument();
        var context = new HookEventContext
        {
            EventName = HookCatalog.SysVarChanged,
            Target = e.Name,
            DocumentName = doc?.Name,
        };
        _dispatcher.Dispatch(_hooks, _libraryPaths, _extensionRoots, context, sender, e, doc);
    }

    private void OnDocumentCreated(object? sender, DocumentCollectionEventArgs e)
    {
        Document? doc = e.Document;
        AttachDocumentAndDatabase(doc);
        if (doc is null)
            return;

        string? filePath = TryGetDatabaseFilename(doc);
        bool isExistingFile = !string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath);
        string eventName = isExistingFile ? HookCatalog.DocOpened : HookCatalog.DocCreated;

        var context = new HookEventContext
        {
            EventName = eventName,
            Target = string.IsNullOrWhiteSpace(filePath) ? doc.Name : Path.GetFileName(filePath),
            DocumentName = doc.Name,
            FilePath = filePath,
        };
        _dispatcher.Dispatch(_hooks, _libraryPaths, _extensionRoots, context, sender, e, doc);
    }

    private void OnDocumentActivated(object? sender, DocumentCollectionEventArgs e)
    {
        Document? doc = e.Document;
        AttachDocumentAndDatabase(doc);

        var context = new HookEventContext
        {
            EventName = HookCatalog.DocActivated,
            Target = doc?.Name,
            DocumentName = doc?.Name,
            FilePath = TryGetDatabaseFilename(doc),
        };
        _dispatcher.Dispatch(_hooks, _libraryPaths, _extensionRoots, context, sender, e, doc);
    }

    private void OnDocumentToBeDestroyed(object? sender, DocumentCollectionEventArgs e)
    {
        Document? doc = e.Document;
        if (doc is null)
            return;

        if (_attachedDocs.Remove(doc))
            DetachDocumentEvents(doc);

        Database? db = TryGetDatabase(doc);
        if (db is not null)
        {
            if (_attachedDbs.Remove(db))
                DetachDatabaseEvents(db);
            _changeCounts.Remove(db);
        }
    }

    private void OnBeginDocumentClose(object? sender, DocumentBeginCloseEventArgs e)
    {
        var doc = sender as Document ?? TryGetActiveDocument();
        var context = new HookEventContext
        {
            EventName = HookCatalog.DocClosing,
            Target = doc?.Name,
            DocumentName = doc?.Name,
            FilePath = TryGetDatabaseFilename(doc),
        };

        _dispatcher.Dispatch(_hooks, _libraryPaths, _extensionRoots, context, sender, e, doc);

        if (context.Cancel)
        {
            try
            {
                e.Veto();
                if (!string.IsNullOrWhiteSpace(context.CancelReason))
                    PyCivilLog.Warn("Hooks", $"Document close vetoed: {context.CancelReason}", notifyEditor: true);
            }
            catch (Exception ex)
            {
                PyCivilLog.Warn("Hooks", $"Could not veto document close: {ex.Message}");
            }
        }
    }

    private void OnCommandWillStart(object? sender, CommandEventArgs e)
    {
        var doc = sender as Document ?? TryGetActiveDocument();
        var context = new HookEventContext
        {
            EventName = HookCatalog.CommandWillStart,
            Target = e.GlobalCommandName,
            DocumentName = doc?.Name,
        };
        _dispatcher.Dispatch(_hooks, _libraryPaths, _extensionRoots, context, sender, e, doc);
    }

    private void OnCommandEnded(object? sender, CommandEventArgs e)
    {
        var doc = sender as Document ?? TryGetActiveDocument();

        if (_needCommandEnded)
        {
            var context = new HookEventContext
            {
                EventName = HookCatalog.CommandEnded,
                Target = e.GlobalCommandName,
                DocumentName = doc?.Name,
            };
            _dispatcher.Dispatch(_hooks, _libraryPaths, _extensionRoots, context, sender, e, doc);
        }

        if (_needDocChanged && doc is not null)
            FlushDocumentChanges(doc, e.GlobalCommandName, sender, e);
    }

    private void OnCommandCancelled(object? sender, CommandEventArgs e)
    {
        var doc = sender as Document ?? TryGetActiveDocument();
        var context = new HookEventContext
        {
            EventName = HookCatalog.CommandCancelled,
            Target = e.GlobalCommandName,
            DocumentName = doc?.Name,
        };
        _dispatcher.Dispatch(_hooks, _libraryPaths, _extensionRoots, context, sender, e, doc);
    }

    private void OnDatabaseBeginSave(object? sender, DatabaseIOEventArgs e)
    {
        var db = sender as Database;
        Document? doc = FindDocumentByDatabase(db) ?? TryGetActiveDocument();
        var context = new HookEventContext
        {
            EventName = HookCatalog.DocSaving,
            Target = string.IsNullOrWhiteSpace(e.FileName) ? null : Path.GetFileName(e.FileName),
            DocumentName = doc?.Name,
            FilePath = e.FileName,
        };
        _dispatcher.Dispatch(_hooks, _libraryPaths, _extensionRoots, context, sender, e, doc);
    }

    private void OnDatabaseSaveComplete(object? sender, DatabaseIOEventArgs e)
    {
        var db = sender as Database;
        Document? doc = FindDocumentByDatabase(db) ?? TryGetActiveDocument();
        var context = new HookEventContext
        {
            EventName = HookCatalog.DocSaved,
            Target = string.IsNullOrWhiteSpace(e.FileName) ? null : Path.GetFileName(e.FileName),
            DocumentName = doc?.Name,
            FilePath = e.FileName,
        };
        _dispatcher.Dispatch(_hooks, _libraryPaths, _extensionRoots, context, sender, e, doc);
    }

    private void OnDatabaseObjectAppended(object? sender, ObjectEventArgs e)
    {
        if (sender is Database db && _changeCounts.TryGetValue(db, out DocChangeCounts? counts))
            counts.Added++;
    }

    private void OnDatabaseObjectModified(object? sender, ObjectEventArgs e)
    {
        if (sender is Database db && _changeCounts.TryGetValue(db, out DocChangeCounts? counts))
            counts.Modified++;
    }

    private void OnDatabaseObjectErased(object? sender, ObjectErasedEventArgs e)
    {
        if (sender is Database db && _changeCounts.TryGetValue(db, out DocChangeCounts? counts))
        {
            if (e.Erased)
                counts.Erased++;
            else
                counts.Added++;
        }
    }

    private void FlushDocumentChanges(Document doc, string commandName, object? sender, EventArgs rawEventArgs)
    {
        Database? db = TryGetDatabase(doc);
        if (db is null || !_changeCounts.TryGetValue(db, out DocChangeCounts? counts) || !counts.HasChanges)
            return;

        int added = counts.Added;
        int modified = counts.Modified;
        int erased = counts.Erased;
        counts.Reset();

        var context = new HookEventContext
        {
            EventName = HookCatalog.DocChanged,
            Target = commandName,
            DocumentName = doc.Name,
            FilePath = TryGetDatabaseFilename(doc),
            AddedCount = added,
            ModifiedCount = modified,
            ErasedCount = erased,
        };
        _dispatcher.Dispatch(_hooks, _libraryPaths, _extensionRoots, context, sender, rawEventArgs, doc);
    }

    private Document? FindDocumentByDatabase(Database? db)
    {
        if (db is null)
            return null;

        foreach (Document doc in _attachedDocs)
        {
            if (ReferenceEquals(TryGetDatabase(doc), db))
                return doc;
        }

        return null;
    }

    private static Document? TryGetActiveDocument()
    {
        try
        {
            return AcadApp.DocumentManager.MdiActiveDocument;
        }
        catch
        {
            return null;
        }
    }

    private static Database? TryGetDatabase(Document? doc)
    {
        try
        {
            return doc?.Database;
        }
        catch
        {
            return null;
        }
    }

    private static string? TryGetDatabaseFilename(Document? doc)
    {
        try
        {
            return doc?.Database?.Filename;
        }
        catch
        {
            return null;
        }
    }

    private static void TryIgnore(Action action)
    {
        try
        {
            action();
        }
        catch
        {
            // Keep host lifecycle resilient during teardown/reload.
        }
    }
}
