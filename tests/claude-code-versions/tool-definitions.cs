#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true
using System.Reflection; using System.Text.Json.Nodes; using System.Runtime.Loader;
var dir = args[0];
AssemblyLoadContext.Default.Resolving += (c, n) => { var f = Path.Combine(dir, n.Name + ".dll"); return File.Exists(f) ? c.LoadFromAssemblyPath(f) : null; };
var a = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(dir, "WarRoom.dll")); var seen = new HashSet<string>(); var all = new JsonArray();
Type[] types; try { types = a.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray()!; }
foreach (var t in types.Where(t => t.Name is "RouteTool" or "PastTalk"))
    foreach (var m in t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Where(m => m.Name.Contains("Definition") && typeof(JsonNode).IsAssignableFrom(m.ReturnType)))
        try { var ps = m.GetParameters().Select(p => p.HasDefaultValue ? p.DefaultValue : p.ParameterType == typeof(bool) ? true : (object?)null).ToArray(); var o = m.Invoke(null, ps) as JsonObject; if (o != null && seen.Add((string)o["name"]!)) all.Add(JsonNode.Parse(o.ToJsonString())); }
        catch (Exception e) { Console.Error.WriteLine(t.Name + "." + m.Name + ": " + (e.InnerException ?? e).Message); }
File.WriteAllText(args[1], all.ToJsonString()); Console.WriteLine(string.Join(", ", seen));
