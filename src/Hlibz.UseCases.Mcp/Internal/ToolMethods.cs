namespace Hlibz.UseCases.Mcp.Internal;

/// <summary>
/// Finds tool methods: the public static <see cref="McpServerToolAttribute"/> methods of the
/// <see cref="McpServerToolTypeAttribute"/> classes.
/// </summary>
internal static class ToolMethods
{
    /// <summary>Gets the tool methods of some assemblies, each with its tool name.</summary>
    /// <param name="assemblies">The assemblies.</param>
    /// <returns>Each tool's name and method.</returns>
    /// <exception cref="InvalidOperationException">A tool has no name.</exception>
    public static IEnumerable<(string Name, MethodInfo Method)> In(IEnumerable<Assembly> assemblies)
    {
        IEnumerable<MethodInfo> methods = assemblies
            .Distinct()
            .SelectMany(static assembly => assembly.GetTypes())
            .Where(static type => type.IsDefined(typeof(McpServerToolTypeAttribute), inherit: false))
            .SelectMany(static type => type.GetMethods(
                BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly));
        foreach (MethodInfo method in methods)
        {
            if (method.GetCustomAttribute<McpServerToolAttribute>() is { } tool)
            {
                yield return (
                    tool.Name
                    ?? throw new InvalidOperationException(
                        $"{method.DeclaringType}.{method.Name} is a tool without a Name: give its "
                        + "[McpServerTool] a Name, which its errors are listed under."),
                    method);
            }
        }
    }
}
