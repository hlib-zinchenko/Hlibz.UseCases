---
name: hlibz-usecases-mcp
description: Serve Hlibz.UseCases use cases as MCP tools with Hlibz.UseCases.Mcp (WithUseCaseTools). Use when adding or changing an MCP tool that runs a use case, wiring the MCP server, naming tool parameters, writing guidance for a tool's errors, or when the server doesn't start because an error has no guidance.
---

# Hlibz.UseCases.Mcp

```csharp
using System.ComponentModel;
using Hlibz.Results.Mcp;
using ModelContextProtocol.Server;

[McpServerToolType]
public static class CityTools
{
    [McpServerTool(Name = "rename_city", UseStructuredContent = true)]
    [Description("Renames a city.")]
    public static async Task<CityDto> RenameAsync(
        IRenameCityCommandHandler handler,
        Guid cityId,
        string name,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(new RenameCityCommand(cityId, name), cancellationToken)).ValueOrThrow();
}
```

## Adding a tool

1. **Take the handler's own interface** as a parameter. The first one names the use case whose errors
   the tool lists; the handler's class would skip validation and filters.
2. **Give it a `Name`** and a description of when to use it.
3. **End with `ValueOrThrow()`**, or `ThrowIfFailed()` for a result without a value. A returned
   `Result` reports failures to the model as successes.
4. **Leave out `[ToolErrors]` and `[ToolError]`.** The errors come from the use case: its error set,
   `ValidationFailed`, and what the filters declare. A tool that runs a second use case declares that
   one's errors itself.
5. **Guide each new error** in `WithToolErrors`: what the model should do next. Placeholders are the
   error's details in camelCase (`{cityId}`), whatever `ParameterNamingPolicy` is, unless
   `errors.SerializerOptions` names them another way.
6. **Start the server.** It refuses to start while a tool's error has no guidance, naming it. Every
   tool with arguments needs guidance for `ValidationFailed`.

## Wiring the server

```csharp
using System.Text.Json;
using Hlibz.Results;
using Hlibz.Results.Mcp;
using Hlibz.UseCases;
using Hlibz.UseCases.Mcp;

builder.Services.AddUseCases([typeof(RenameCityCommand).Assembly]);
builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithUseCaseTools([typeof(CityTools).Assembly], tools =>
        tools.ParameterNamingPolicy = JsonNamingPolicy.SnakeCaseLower)   // city_id, not cityId
    .WithToolErrors(errors => errors
        .Guide<CityNotFound>("No city has id {cityId}. Call list_cities to find it.")
        .Guide<ValidationFailed>("Fix these arguments and call the tool again: {errors}"));
```

`WithUseCaseTools` replaces `WithToolsFromAssembly` for those assemblies. With the latter, tools still
work, but their errors, rules and parameter names are not published.

A rule reaches the tool's schema from where it is written: on a type the tool takes, or on the tool's
own parameter. A rule on the use case record alone is still checked, but a tool that takes loose
parameters doesn't show it, so repeat it there (`[MaxLength(60)] string name`).
