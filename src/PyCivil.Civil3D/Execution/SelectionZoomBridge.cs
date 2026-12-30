using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using PyCivil.Core.Diagnostics;
using PyCivil.UI.Output;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace PyCivil.Civil3D.Execution;

/// <summary>
/// Handles <c>pycivil://</c> link clicks from the output console and dispatches entity selection
/// and zoom safely into AutoCAD's Document Context (<c>PYCIVILNAV</c>).
/// </summary>
internal static class SelectionZoomBridge
{
    private static readonly ConcurrentQueue<OutputLinkUri> s_pending = new();

    public static void HandleLinkClick(OutputLinkUri link)
    {
        try
        {
            switch (link.Action)
            {
                case OutputLinkAction.ExternalUrl when !string.IsNullOrWhiteSpace(link.TargetUrl):
                    Process.Start(new ProcessStartInfo(link.TargetUrl) { UseShellExecute = true });
                    break;

                case OutputLinkAction.OpenPath when !string.IsNullOrWhiteSpace(link.TargetPath):
                    if (File.Exists(link.TargetPath))
                    {
                        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{link.TargetPath}\"")
                        {
                            UseShellExecute = true,
                        });
                    }
                    else if (Directory.Exists(link.TargetPath))
                    {
                        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{link.TargetPath}\"")
                        {
                            UseShellExecute = true,
                        });
                    }
                    break;

                case OutputLinkAction.Select:
                case OutputLinkAction.Zoom:
                {
                    Document? doc = AcadApp.DocumentManager.MdiActiveDocument;
                    if (doc is null)
                    {
                        PyCivilApp.WriteToEditor("Open a drawing to select objects from the output console.");
                        return;
                    }

                    s_pending.Enqueue(link);
                    doc.SendStringToExecute("_.PYCIVILNAV ", activate: true, wrapUpInactiveDoc: false, echoCommand: false);
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            PyCivilLog.Error("Output", "Failed to handle output console link click.", ex, notifyEditor: true);
        }
    }

    public static void ExecutePendingNavigation(Document doc)
    {
        while (s_pending.TryDequeue(out OutputLinkUri? link))
        {
            try
            {
                SelectAndMaybeZoom(doc, link);
            }
            catch (Exception ex)
            {
                PyCivilLog.Warn("Output", "Could not navigate to linked handles.", ex);
            }
        }
    }

    private static void SelectAndMaybeZoom(Document doc, OutputLinkUri link)
    {
        var objectIds = new List<ObjectId>();
        Extents3d? unionExtents = null;

        using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            foreach (string rawHandle in link.Handles)
            {
                string cleaned = rawHandle.Trim();
                if (!long.TryParse(cleaned, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long handleValue))
                    continue;

                if (!doc.Database.TryGetObjectId(new Handle(handleValue), out ObjectId id) ||
                    id.IsNull ||
                    id.IsErased)
                {
                    continue;
                }

                objectIds.Add(id);

                if (link.Zoom && tr.GetObject(id, OpenMode.ForRead, openErased: false) is Entity ent)
                {
                    try
                    {
                        Extents3d ext = ent.GeometricExtents;
                        if (unionExtents is null)
                        {
                            unionExtents = ext;
                        }
                        else
                        {
                            Extents3d combined = unionExtents.Value;
                            combined.AddExtents(ext);
                            unionExtents = combined;
                        }
                    }
                    catch
                    {
                        // Some non-graphical or empty entities do not expose GeometricExtents.
                    }
                }
            }

            tr.Commit();
        }

        if (objectIds.Count == 0)
        {
            doc.Editor.WriteMessage("\n[pyCivil] No matching live entities found for clicked link.");
            return;
        }

        doc.Editor.SetImpliedSelection(objectIds.ToArray());

        if (link.Zoom && unionExtents is { } extents)
            ZoomToExtents(doc.Editor, extents);

        doc.Editor.WriteMessage($"\n[pyCivil] Selected {objectIds.Count} object(s).");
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
