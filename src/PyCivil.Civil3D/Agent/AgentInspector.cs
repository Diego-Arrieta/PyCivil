using System.Globalization;
using System.Reflection;
using System.Text.Json.Nodes;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using PyCivil.Core.Agent;

namespace PyCivil.Civil3D.Agent;

/// <summary>
/// Inspects AutoCAD and Civil 3D entities by hex handle inside a read-only transaction.
/// </summary>
internal static class AgentInspector
{
    public const int MaxHandles = 50;
    private const int MaxPropertiesPerObject = 80;

    public static JsonObject Inspect(Document doc, IReadOnlyList<string> rawHandles, bool includeParameters)
    {
        if (rawHandles.Count == 0)
            throw new AgentException(AgentErrorCodes.InvalidParams, "'handles' must contain at least one hex handle.", AgentOutcome.NotRun);
        if (rawHandles.Count > MaxHandles)
            throw new AgentException(AgentErrorCodes.InvalidParams, $"'handles' accepts at most {MaxHandles} handles.", AgentOutcome.NotRun);

        var elements = new JsonArray();
        var missing = new JsonArray();
        var seen = new HashSet<long>();

        using DocumentLock docLock = doc.LockDocument(DocumentLockMode.Read, "PYCIVIL_AGENT_INSPECT", "Agent Inspect", promptIfFails: false);
        using Transaction tr = doc.Database.TransactionManager.StartTransaction();

        foreach (string raw in rawHandles)
        {
            string cleaned = (raw ?? string.Empty).Trim();
            if (!long.TryParse(cleaned, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long handleValue))
            {
                missing.Add(raw);
                continue;
            }

            if (!seen.Add(handleValue))
                continue;

            if (!doc.Database.TryGetObjectId(new Handle(handleValue), out ObjectId id) || id.IsNull || id.IsErased)
            {
                missing.Add(cleaned.ToUpperInvariant());
                continue;
            }

            DBObject obj;
            try
            {
                obj = tr.GetObject(id, OpenMode.ForRead, openErased: false);
            }
            catch
            {
                missing.Add(cleaned.ToUpperInvariant());
                continue;
            }

            elements.Add(DescribeObject(obj, includeParameters));
        }

        tr.Abort();

        var response = new JsonObject
        {
            ["count"] = elements.Count,
            ["elements"] = elements,
        };
        if (missing.Count > 0)
            response["missing_handles"] = missing;

        return response;
    }

    private static JsonObject DescribeObject(DBObject obj, bool includeParameters)
    {
        var item = new JsonObject
        {
            ["handle"] = obj.Handle.ToString(),
            ["type"] = obj.GetType().FullName ?? obj.GetType().Name,
            ["short_type"] = obj.GetType().Name,
        };

        try
        {
            item["rx_class"] = obj.GetRXClass()?.Name;
        }
        catch
        {
        }

        TryCopyStringProperty(obj, item, "Name", "name");
        TryCopyStringProperty(obj, item, "Description", "description");
        TryCopyStringProperty(obj, item, "StyleName", "style");
        TryCopyStringProperty(obj, item, "DisplayName", "display_name");

        if (obj is Entity ent)
        {
            TryAddEntityInfo(ent, item);
        }

        if (includeParameters)
        {
            item["properties"] = ReadScalarProperties(obj);
            JsonArray? xdataApps = ReadXDataApps(obj);
            if (xdataApps is not null && xdataApps.Count > 0)
                item["xdata_apps"] = xdataApps;
        }

        return item;
    }

    private static void TryAddEntityInfo(Entity ent, JsonObject item)
    {
        try { item["layer"] = ent.Layer; } catch { }
        try { item["color"] = ent.Color?.ToString(); } catch { }
        try { item["linetype"] = ent.Linetype; } catch { }
        try { item["visible"] = ent.Visible; } catch { }

        try
        {
            Extents3d ext = ent.GeometricExtents;
            item["bounds"] = new JsonObject
            {
                ["min"] = new JsonArray { ext.MinPoint.X, ext.MinPoint.Y, ext.MinPoint.Z },
                ["max"] = new JsonArray { ext.MaxPoint.X, ext.MaxPoint.Y, ext.MaxPoint.Z },
            };
        }
        catch
        {
            // Non-graphical or empty entities may not expose GeometricExtents.
        }
    }

    private static JsonObject ReadScalarProperties(DBObject obj)
    {
        var props = new JsonObject();
        PropertyInfo[] infos = obj.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance);
        int added = 0;

        foreach (PropertyInfo prop in infos)
        {
            if (added >= MaxPropertiesPerObject)
                break;
            if (!prop.CanRead || prop.GetIndexParameters().Length > 0)
                continue;
            if (prop.Name is "Database" or "ExtensionDictionary" or "XData" or "Drawable" or "UnmanagedObject" or "ObjectId" or "OwnerId" or "BlockId")
                continue;
            if (!IsSupportedScalarType(prop.PropertyType))
                continue;

            try
            {
                object? value = prop.GetValue(obj);
                if (value is null)
                    continue;

                JsonNode? node = ConvertPropertyValue(value);
                if (node is not null)
                {
                    props[prop.Name] = node;
                    added++;
                }
            }
            catch
            {
                // Skip properties that throw on this object state.
            }
        }

        return props;
    }

    private static bool IsSupportedScalarType(Type type)
    {
        Type t = Nullable.GetUnderlyingType(type) ?? type;
        return t.IsPrimitive
            || t.IsEnum
            || t == typeof(string)
            || t == typeof(decimal)
            || t == typeof(Point3d)
            || t == typeof(Point2d)
            || t == typeof(Vector3d)
            || t == typeof(Vector2d)
            || t == typeof(Handle);
    }

    private static JsonNode? ConvertPropertyValue(object value) => value switch
    {
        string s => s,
        bool b => b,
        int i => i,
        long l => l,
        short s => s,
        byte b => b,
        double d => double.IsFinite(d) ? d : d.ToString(CultureInfo.InvariantCulture),
        float f => float.IsFinite(f) ? f : f.ToString(CultureInfo.InvariantCulture),
        decimal m => m,
        Point3d p => new JsonArray { p.X, p.Y, p.Z },
        Point2d p => new JsonArray { p.X, p.Y },
        Vector3d v => new JsonArray { v.X, v.Y, v.Z },
        Vector2d v => new JsonArray { v.X, v.Y },
        Handle h => h.ToString(),
        Enum e => e.ToString(),
        _ => value.ToString(),
    };

    private static JsonArray? ReadXDataApps(DBObject obj)
    {
        try
        {
            using ResultBuffer? xdata = obj.XData;
            if (xdata is null)
                return null;

            var apps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (TypedValue tv in xdata)
            {
                if (tv.TypeCode == (int)DxfCode.ExtendedDataRegAppName && tv.Value is string appName)
                    apps.Add(appName);
            }

            var arr = new JsonArray();
            foreach (string app in apps.OrderBy(a => a, StringComparer.OrdinalIgnoreCase))
                arr.Add(app);
            return arr;
        }
        catch
        {
            return null;
        }
    }

    private static void TryCopyStringProperty(DBObject obj, JsonObject target, string propertyName, string jsonKey)
    {
        try
        {
            PropertyInfo? prop = obj.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (prop?.CanRead == true && prop.PropertyType == typeof(string) && prop.GetIndexParameters().Length == 0)
            {
                string? val = prop.GetValue(obj) as string;
                if (!string.IsNullOrEmpty(val))
                    target[jsonKey] = val;
            }
        }
        catch
        {
            // Ignore missing or unreadable metadata properties.
        }
    }
}
