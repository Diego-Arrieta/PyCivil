using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;

namespace PyCivil.Civil3D.Execution;

/// <summary>
/// Reads the implied AutoCAD selection and resolves distinct entity type names for context rules.
/// </summary>
internal static class SelectionContextProvider
{
    public static IReadOnlyList<string> GetSelectedEntityTypeNames(Document? doc)
    {
        if (doc is null)
            return [];

        try
        {
            PromptSelectionResult implied = doc.Editor.SelectImplied();
            if (implied.Status != PromptStatus.OK || implied.Value is null || implied.Value.Count == 0)
                return [];

            var typeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using Transaction tr = doc.Database.TransactionManager.StartTransaction();
            foreach (SelectedObject? item in implied.Value)
            {
                if (item is null || item.ObjectId.IsNull || item.ObjectId.IsErased)
                    continue;

                DBObject obj = tr.GetObject(item.ObjectId, OpenMode.ForRead, openErased: false);
                typeNames.Add(obj.GetType().Name);
            }

            tr.Commit();
            return typeNames.ToArray();
        }
        catch
        {
            return [];
        }
    }
}
