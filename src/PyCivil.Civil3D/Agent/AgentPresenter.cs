using System.Globalization;
using System.Text.Json.Nodes;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using PyCivil.Core.Agent;

namespace PyCivil.Civil3D.Agent;

/// <summary>
/// Presents entities to the user on the active drawing (select, highlight, unhighlight, reset, zoom)
/// without modifying the drawing database.
/// </summary>
internal sealed class AgentPresenter
{
    public const int MaxHandles = 20_000;
    public const int MaxLayers = 100;

    private readonly object _lock = new();
    private readonly Dictionary<Document, HashSet<ObjectId>> _highlighted = [];

    public JsonObject Show(
        Document doc,
        string action,
        IReadOnlyList<string> rawHandles,
        IReadOnlyList<string> layers,
        bool zoom)
    {
        string normalized = string.IsNullOrWhiteSpace(action) ? "select" : action.Trim().ToLowerInvariant();
        if (normalized is not ("select" or "highlight" or "unhighlight" or "reset"))
        {
            throw new AgentException(
                AgentErrorCodes.InvalidParams,
                $"Invalid action '{action}'. Use 'select', 'highlight', 'unhighlight', or 'reset'.",
                AgentOutcome.NotRun);
        }

        if (rawHandles.Count > MaxHandles)
            throw new AgentException(AgentErrorCodes.InvalidParams, $"'handles' accepts at most {MaxHandles} entries.", AgentOutcome.NotRun);
        if (layers.Count > MaxLayers)
            throw new AgentException(AgentErrorCodes.InvalidParams, $"'layers' accepts at most {MaxLayers} entries.", AgentOutcome.NotRun);

        using DocumentLock docLock = doc.LockDocument(DocumentLockMode.Read, "PYCIVIL_AGENT_SHOW", "Agent Show", promptIfFails: false);

        if (normalized == "reset")
            return ResetPresentation(doc);

        var missing = new JsonArray();
        var ids = new List<ObjectId>();
        var idSet = new HashSet<ObjectId>();
        Extents3d? unionExtents = null;

        using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            foreach (string raw in rawHandles)
            {
                string cleaned = (raw ?? string.Empty).Trim();
                if (!long.TryParse(cleaned, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long handleValue))
                {
                    missing.Add(raw);
                    continue;
                }

                if (!doc.Database.TryGetObjectId(new Handle(handleValue), out ObjectId oid) || oid.IsNull || oid.IsErased)
                {
                    missing.Add(cleaned.ToUpperInvariant());
                    continue;
                }

                if (idSet.Add(oid))
                    ids.Add(oid);
            }

            if (layers.Count > 0)
            {
                var layerSet = new HashSet<string>(layers.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Trim()), StringComparer.OrdinalIgnoreCase);
                if (layerSet.Count > 0)
                {
                    var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    foreach (ObjectId oid in ms)
                    {
                        if (ids.Count >= MaxHandles)
                            break;
                        if (oid.IsNull || oid.IsErased || idSet.Contains(oid))
                            continue;
                        if (tr.GetObject(oid, OpenMode.ForRead, openErased: false) is Entity ent && layerSet.Contains(ent.Layer))
                        {
                            idSet.Add(oid);
                            ids.Add(oid);
                        }
                    }
                }
            }

            foreach (ObjectId oid in ids)
            {
                if (tr.GetObject(oid, OpenMode.ForRead, openErased: false) is not Entity ent)
                    continue;

                if (normalized == "highlight")
                {
                    ent.Highlight();
                    TrackHighlight(doc, oid);
                }
                else if (normalized == "unhighlight")
                {
                    ent.Unhighlight();
                    UntrackHighlight(doc, oid);
                }

                if (zoom)
                    unionExtents = ExpandExtents(unionExtents, ent);
            }

            tr.Abort();
        }

        if (normalized == "select")
        {
            doc.Editor.SetImpliedSelection(ids.ToArray());
        }

        bool zoomed = false;
        string? zoomError = null;
        if (zoom && unionExtents is { } ext)
        {
            try
            {
                ZoomToExtents(doc.Editor, ext);
                zoomed = true;
            }
            catch (Exception ex)
            {
                zoomError = ex.Message;
            }
        }

        var response = new JsonObject
        {
            ["action"] = normalized,
            ["count"] = ids.Count,
            ["zoomed"] = zoomed,
        };
        if (missing.Count > 0)
            response["missing_handles"] = missing;
        if (zoomError is not null)
            response["zoom_error"] = zoomError;
        return response;
    }

    public void HighlightTemporary(Document doc, IEnumerable<ObjectId> objectIds)
    {
        try
        {
            using Transaction tr = doc.Database.TransactionManager.StartTransaction();
            var list = new List<ObjectId>();
            foreach (ObjectId oid in objectIds)
            {
                if (oid.IsNull || oid.IsErased)
                    continue;
                if (tr.GetObject(oid, OpenMode.ForRead, openErased: false) is Entity ent)
                {
                    ent.Highlight();
                    list.Add(oid);
                }
            }
            tr.Commit();
            if (list.Count > 0)
                doc.Editor.SetImpliedSelection(list.ToArray());
        }
        catch
        {
            // Preview highlighting is best-effort.
        }
    }

    public void UnhighlightTemporary(Document doc, IEnumerable<ObjectId> objectIds)
    {
        try
        {
            using Transaction tr = doc.Database.TransactionManager.StartTransaction();
            foreach (ObjectId oid in objectIds)
            {
                if (oid.IsNull || oid.IsErased)
                    continue;
                if (tr.GetObject(oid, OpenMode.ForRead, openErased: false) is Entity ent)
                    ent.Unhighlight();
            }
            tr.Commit();
            doc.Editor.SetImpliedSelection(Array.Empty<ObjectId>());
        }
        catch
        {
            // Preview cleanup is best-effort.
        }
    }

    private JsonObject ResetPresentation(Document doc)
    {
        ObjectId[] previous;
        lock (_lock)
        {
            if (_highlighted.TryGetValue(doc, out HashSet<ObjectId>? set))
            {
                previous = set.ToArray();
                set.Clear();
            }
            else
            {
                previous = [];
            }
        }

        int unhighlighted = 0;
        if (previous.Length > 0)
        {
            using Transaction tr = doc.Database.TransactionManager.StartTransaction();
            foreach (ObjectId oid in previous)
            {
                if (oid.IsNull || oid.IsErased)
                    continue;
                try
                {
                    if (tr.GetObject(oid, OpenMode.ForRead, openErased: false) is Entity ent)
                    {
                        ent.Unhighlight();
                        unhighlighted++;
                    }
                }
                catch
                {
                }
            }

            tr.Abort();
        }

        doc.Editor.SetImpliedSelection(Array.Empty<ObjectId>());
        return new JsonObject
        {
            ["action"] = "reset",
            ["unhighlighted"] = unhighlighted,
        };
    }

    private void TrackHighlight(Document doc, ObjectId oid)
    {
        lock (_lock)
        {
            if (!_highlighted.TryGetValue(doc, out HashSet<ObjectId>? set))
            {
                set = [];
                _highlighted[doc] = set;
            }
            set.Add(oid);
        }
    }

    private void UntrackHighlight(Document doc, ObjectId oid)
    {
        lock (_lock)
        {
            if (_highlighted.TryGetValue(doc, out HashSet<ObjectId>? set))
                set.Remove(oid);
        }
    }

    private static Extents3d? ExpandExtents(Extents3d? current, Entity ent)
    {
        try
        {
            Extents3d ext = ent.GeometricExtents;
            if (current is null)
                return ext;

            Extents3d combined = current.Value;
            combined.AddExtents(ext);
            return combined;
        }
        catch
        {
            return current;
        }
    }

    private static void ZoomToExtents(Editor editor, Extents3d extents)
    {
        double width = Math.Max(1.0, extents.MaxPoint.X - extents.MinPoint.X);
        double height = Math.Max(1.0, extents.MaxPoint.Y - extents.MinPoint.Y);
        double paddedWidth = width * 1.3;
        double paddedHeight = height * 1.3;

        using ViewTableRecord view = editor.GetCurrentView();
        double viewAspect = view.Height > 0 ? view.Width / view.Height : 1.6;
        if (paddedWidth / paddedHeight > viewAspect)
            paddedHeight = paddedWidth / viewAspect;
        else
            paddedWidth = paddedHeight * viewAspect;

        view.CenterPoint = new Point2d(
            (extents.MinPoint.X + extents.MaxPoint.X) * 0.5,
            (extents.MinPoint.Y + extents.MaxPoint.Y) * 0.5);
        view.Width = paddedWidth;
        view.Height = paddedHeight;
        editor.SetCurrentView(view);
    }
}
