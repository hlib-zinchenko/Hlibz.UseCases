using System.IO.Pipelines;

using Microsoft.Extensions.Hosting;

using ModelContextProtocol.Client;

namespace Hlibz.UseCases.Mcp.Tests;

/// <summary>An MCP server with <see cref="CityTools"/>, in memory, and a client connected to it.</summary>
internal sealed class McpTestServer : IAsyncDisposable
{
    public static readonly JsonSerializerOptions SnakeCase = new(McpJsonUtilities.DefaultOptions)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private readonly IHost _host;

    private McpTestServer(IHost host, McpClient client)
    {
        _host = host;
        Client = client;
    }

    public McpClient Client { get; }

    public static async Task<McpTestServer> StartAsync(Action<UseCaseToolOptions>? configure = null)
    {
        Pipe toServer = new();
        Pipe toClient = new();
        HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Services
            .AddUseCases([typeof(CityTools).Assembly])
            .AddConcurrencyConflictFilter(static exception => exception is System.Data.DBConcurrencyException)
            .AddUseCaseFilter<NoopFilter>(useCase =>
                useCase.UseCaseType == typeof(RenameCityCommand) ? [typeof(Forbidden)] : []);
        builder.Services
            .AddMcpServer()
            .WithStreamServerTransport(toServer.Reader.AsStream(), toClient.Writer.AsStream())
            .WithUseCaseTools(
                [typeof(CityTools).Assembly],
                options =>
                {
                    options.SerializerOptions = SnakeCase;
                    options.ParameterNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
                    configure?.Invoke(options);
                })
            .WithToolErrors(errors =>
            {
                errors.SerializerOptions = SnakeCase;
                errors
                    .Guide<CityNotFound>("No city has id {city_id}.")
                    .Guide<ValidationFailed>("Fix: {errors}")
                    .Guide<Forbidden>("Not allowed.")
                    .Guide<ConcurrencyConflict>("Try again.");
            });
        IHost host = builder.Build();
        await host.StartAsync(TestContext.Current.CancellationToken);
        McpClient client = await McpClient.CreateAsync(
            new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream()),
            cancellationToken: TestContext.Current.CancellationToken);
        return new McpTestServer(host, client);
    }

    public async Task<Tool> ToolAsync(string name)
    {
        IList<McpClientTool> tools = await Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        return tools.Single(tool => tool.ProtocolTool.Name == name).ProtocolTool;
    }

    public async Task<JsonObject> InputSchemaAsync(string name) =>
        (JsonObject)JsonNode.Parse((await ToolAsync(name)).InputSchema.GetRawText())!;

    public async Task<string[]> ErrorCodesAsync(string name) =>
        (await ToolAsync(name)).Meta?[ToolErrorOptions.MetaKey] is JsonArray errors
            ? [.. errors.Select(error => error!["code"]!.GetValue<string>())]
            : [];

    public Task<CallToolResult> CallAsync(string tool, Dictionary<string, object?> arguments) =>
        Client.CallToolAsync(tool, arguments, cancellationToken: TestContext.Current.CancellationToken).AsTask();

    public async ValueTask DisposeAsync()
    {
        await Client.DisposeAsync();
        await _host.StopAsync(TestContext.Current.CancellationToken);
        _host.Dispose();
    }
}
