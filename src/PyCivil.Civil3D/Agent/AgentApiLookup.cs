using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PyCivil.Core.Agent;

namespace PyCivil.Civil3D.Agent;

/// <summary>
/// Answers <c>lookup_api</c> by reflecting over loaded AutoCAD and Civil 3D host assemblies.
/// Pure CLR reflection only: safe to run on pipe threads without blocking Civil 3D.
/// </summary>
internal static class AgentApiLookup
{
    private const int MaxMembers = 400;
    private const int MaxMatches = 40;
    private const int MaxEnumValues = 600;
    private const int MaxSuggestions = 10;
    private const int MaxQueryChars = 256;

    private static readonly HashSet<string> TargetAssemblies = new(StringComparer.OrdinalIgnoreCase)
    {
        "accoremgd",
        "acdbmgd",
        "acmgd",
        "AeccDbMgd",
        "AeccPressurePipesMgd",
        "AecBaseMgd",
        "AecPropDataMgd",
        "PyCivil.Core",
    };

    private static readonly Lazy<Type[]> PublicTypes = new(LoadPublicTypes);

    public static JsonObject Lookup(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
            throw new AgentException(AgentErrorCodes.InvalidParams, "'name' is required.");

        string needle = query.Trim();
        if (needle.Length > MaxQueryChars)
            throw new AgentException(AgentErrorCodes.InvalidParams, $"'name' must be at most {MaxQueryChars} characters.");

        List<Type> types = FindTypes(needle);
        string? memberName = null;
        if (types.Count == 0)
        {
            int lastDot = needle.LastIndexOf('.');
            if (lastDot > 0)
            {
                types = FindTypes(needle[..lastDot]);
                memberName = needle[(lastDot + 1)..];
            }
        }

        if (types.Count == 0)
        {
            string shortNeedle = needle.Split('.').Last();
            var suggestions = new JsonArray();
            foreach (string fullName in PublicTypes.Value
                .Where(t => t.Name.Contains(shortNeedle, StringComparison.OrdinalIgnoreCase))
                .Select(t => t.FullName ?? t.Name)
                .OrderBy(n => n.Length)
                .Take(MaxMatches))
            {
                suggestions.Add(fullName);
            }

            return new JsonObject
            {
                ["found"] = false,
                ["query"] = needle,
                ["suggestions"] = suggestions,
            };
        }

        if (types.Count > 1)
        {
            var matches = new JsonArray();
            foreach (string fullName in types.Select(t => t.FullName ?? t.Name).Take(MaxMatches))
                matches.Add(fullName);

            return new JsonObject
            {
                ["found"] = true,
                ["ambiguous"] = true,
                ["matches"] = matches,
            };
        }

        return DescribeType(types[0], memberName);
    }

    private static List<Type> FindTypes(string name)
    {
        var exact = PublicTypes.Value.Where(t => string.Equals(t.FullName, name, StringComparison.Ordinal)).ToList();
        if (exact.Count > 0)
            return exact;

        return PublicTypes.Value
            .Where(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)
                || string.Equals(t.FullName, name, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private static JsonObject DescribeType(Type type, string? memberName)
    {
        var description = new JsonObject
        {
            ["found"] = true,
            ["full_name"] = type.FullName ?? type.Name,
            ["kind"] = KindOf(type),
            ["base_type"] = type.BaseType is not null && type.BaseType != typeof(object) ? type.BaseType.FullName : null,
            ["assembly"] = type.Assembly.GetName().Name,
            ["namespace"] = type.Namespace,
            ["python_import"] = type.IsNested || type.Namespace is null ? null : $"from {type.Namespace} import {type.Name}",
            ["obsolete"] = ObsoleteMessage(type),
        };

        if (type.IsEnum && memberName is null)
        {
            var values = new JsonArray();
            foreach (string v in Enum.GetNames(type).Take(MaxEnumValues))
                values.Add(v);
            description["values"] = values;
            return description;
        }

        if (type.IsEnum && memberName is not null)
        {
            string? value = Enum.GetNames(type).FirstOrDefault(n => string.Equals(n, memberName, StringComparison.OrdinalIgnoreCase));
            if (value is not null)
            {
                description["member"] = value;
                description["members"] = new JsonArray { $"{FormatType(type)}.{value}" };
                return description;
            }

            return MemberNotFound(type, memberName, Enum.GetNames(type));
        }

        BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
        if (memberName is null)
            flags |= BindingFlags.DeclaredOnly;

        List<string> members = type.GetMembers(flags)
            .Where(m => memberName is null || string.Equals(m.Name, memberName, StringComparison.OrdinalIgnoreCase))
            .Where(IsListed)
            .Select(DescribeMember)
            .Where(s => s is not null)
            .Select(s => s!)
            .Distinct()
            .ToList();

        if (memberName is not null)
        {
            if (members.Count == 0)
            {
                IEnumerable<string> candidates = type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
                    .Where(IsListed)
                    .Select(m => m.Name)
                    .Distinct();
                return MemberNotFound(type, memberName, candidates);
            }

            description["member"] = memberName;
        }
        else
        {
            description["members_note"] = "Declared members only; see base_type for inherited ones.";
        }

        description["members_truncated"] = members.Count > MaxMembers;
        var memberArray = new JsonArray();
        foreach (string m in members.Take(MaxMembers))
            memberArray.Add(m);
        description["members"] = memberArray;
        return description;
    }

    private static JsonObject MemberNotFound(Type type, string memberName, IEnumerable<string> candidates)
    {
        List<string> tokens = NameTokens(memberName);
        var suggestions = new JsonArray();
        foreach (string name in RankByTokens(candidates, tokens).Take(MaxSuggestions))
            suggestions.Add($"{FormatType(type)}.{name}");

        var result = new JsonObject
        {
            ["found"] = false,
            ["type_found"] = true,
            ["full_name"] = type.FullName ?? type.Name,
            ["member"] = memberName,
            ["message"] = $"{FormatType(type)} has no member named '{memberName}'.",
            ["suggestions"] = suggestions,
        };

        if (type.IsEnum)
        {
            var otherEnums = PublicTypes.Value
                .Where(other => other.IsEnum && other != type && (other.Namespace?.StartsWith("Autodesk.", StringComparison.Ordinal) == true))
                .SelectMany(other => Enum.GetNames(other).Select(name => (Type: other, Name: name)))
                .Select(entry => (entry.Type, entry.Name, Score: TokenScore(entry.Name, tokens)))
                .Where(entry => entry.Score > 0)
                .OrderByDescending(entry => entry.Score)
                .ThenBy(entry => entry.Name.Length)
                .Take(MaxSuggestions)
                .ToList();

            if (otherEnums.Count > 0)
            {
                var otherArr = new JsonArray();
                foreach ((Type otherType, string otherName, _) in otherEnums)
                    otherArr.Add($"{FormatType(otherType)}.{otherName}");
                result["in_other_enums"] = otherArr;
            }
        }

        return result;
    }

    private static IEnumerable<string> RankByTokens(IEnumerable<string> candidates, List<string> tokens) =>
        candidates
            .Select(name => (Name: name, Score: TokenScore(name, tokens)))
            .Where(entry => entry.Score > 0)
            .OrderByDescending(entry => entry.Score)
            .ThenBy(entry => entry.Name.Length)
            .Select(entry => entry.Name);

    private static int TokenScore(string name, List<string> tokens)
    {
        List<string> nameTokens = NameTokens(name);
        return tokens.Count(t => nameTokens.Contains(t)) * 10
            + tokens.Count(t => name.Contains(t, StringComparison.OrdinalIgnoreCase));
    }

    private static List<string> NameTokens(string name)
    {
        string spaced = Regex.Replace(name, "([a-z0-9])([A-Z])", "$1_$2");
        return spaced.Split(['_', '.'], StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.ToLowerInvariant())
            .Where(t => t.Length > 1 && t is not ("get" or "set"))
            .Distinct()
            .ToList();
    }

    private static bool IsListed(MemberInfo member)
    {
        if (member is MethodInfo method)
            return !method.IsSpecialName;
        return member is ConstructorInfo or PropertyInfo or FieldInfo or EventInfo;
    }

    private static string? DescribeMember(MemberInfo member)
    {
        string? obsolete = ObsoleteMessage(member);
        string prefix = obsolete is not null ? $"[Obsolete: {obsolete}] " : string.Empty;

        return member switch
        {
            ConstructorInfo ctor => $"{prefix}new {FormatType(ctor.DeclaringType)}({FormatParameters(ctor)})",
            MethodInfo method => $"{prefix}{(method.IsStatic ? "static " : string.Empty)}{FormatType(method.ReturnType)} {method.Name}({FormatParameters(method)})",
            PropertyInfo prop => DescribeProperty(prefix, prop),
            FieldInfo field => $"{prefix}{(field.IsStatic ? "static " : string.Empty)}{FormatType(field.FieldType)} {field.Name}",
            EventInfo ev => $"{prefix}event {FormatType(ev.EventHandlerType)} {ev.Name}",
            _ => null,
        };
    }

    private static string DescribeProperty(string prefix, PropertyInfo prop)
    {
        MethodInfo? getter = prop.GetGetMethod();
        MethodInfo? setter = prop.GetSetMethod();
        string accessors = (prop.CanRead && getter is not null ? "get; " : string.Empty)
            + (prop.CanWrite && setter is not null ? "set; " : string.Empty);
        bool isStatic = (getter ?? setter)?.IsStatic == true;
        ParameterInfo[] indexParams = prop.GetIndexParameters();
        string name = indexParams.Length > 0
            ? $"{prop.Name}[{string.Join(", ", indexParams.Select(FormatParameter))}]"
            : prop.Name;
        return $"{prefix}{(isStatic ? "static " : string.Empty)}{FormatType(prop.PropertyType)} {name} {{ {accessors}}}";
    }

    private static string FormatParameters(MethodBase method) =>
        string.Join(", ", method.GetParameters().Select(FormatParameter));

    private static string FormatParameter(ParameterInfo param)
    {
        string type = FormatType(param.ParameterType);
        return param.HasDefaultValue ? $"{type} {param.Name} = {param.DefaultValue ?? "null"}" : $"{type} {param.Name}";
    }

    private static string FormatType(Type? type)
    {
        if (type is null)
            return "void";
        if (type == typeof(void)) return "void";
        if (type == typeof(string)) return "string";
        if (type == typeof(int)) return "int";
        if (type == typeof(long)) return "long";
        if (type == typeof(double)) return "double";
        if (type == typeof(float)) return "float";
        if (type == typeof(bool)) return "bool";
        if (type == typeof(object)) return "object";
        if (type.IsByRef) return "ref " + FormatType(type.GetElementType());
        if (type.IsArray) return FormatType(type.GetElementType()) + "[]";
        if (type.IsGenericType)
        {
            string baseName = type.Name.Split('`')[0];
            string args = string.Join(", ", type.GetGenericArguments().Select(FormatType));
            return $"{baseName}<{args}>";
        }
        return type.Name;
    }

    private static string KindOf(Type type)
    {
        if (type.IsEnum) return "enum";
        if (type.IsInterface) return "interface";
        if (type.IsValueType) return "struct";
        return "class";
    }

    private static string? ObsoleteMessage(MemberInfo member)
    {
        try
        {
            var attr = member.GetCustomAttribute<ObsoleteAttribute>();
            return attr is null ? null : (string.IsNullOrWhiteSpace(attr.Message) ? "deprecated" : attr.Message);
        }
        catch
        {
            return null;
        }
    }

    private static Type[] LoadPublicTypes()
    {
        var types = new List<Type>();
        foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            string? name = asm.GetName().Name;
            if (name is null || !TargetAssemblies.Contains(name))
                continue;

            try
            {
                types.AddRange(asm.GetExportedTypes());
            }
            catch (ReflectionTypeLoadException ex)
            {
                types.AddRange(ex.Types.Where(t => t is not null && t.IsPublic)!);
            }
            catch
            {
                // Skip assemblies that cannot enumerate exported types.
            }
        }

        return types.ToArray();
    }
}
