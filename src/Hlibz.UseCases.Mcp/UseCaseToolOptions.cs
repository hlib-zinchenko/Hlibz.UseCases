using Hlibz.XmlDocs;

namespace Hlibz.UseCases.Mcp;

/// <summary>
/// How <see cref="UseCaseToolsBuilderExtensions.WithUseCaseTools"/> creates the tools.
/// </summary>
public sealed class UseCaseToolOptions
{
    /// <summary>
    /// Gets or sets the JSON options arguments are read and results written with, and that the
    /// schemas follow (names, enums). Defaults to the MCP SDK's own
    /// (<c>McpJsonUtilities.DefaultOptions</c>). Give Hlibz.Results.Mcp's
    /// <see cref="ToolErrorOptions.SerializerOptions"/> the same, so error details match.
    /// </summary>
    public JsonSerializerOptions? SerializerOptions { get; set; }

    /// <summary>
    /// Gets or sets the naming policy of the tools' own parameters. The MCP SDK names them as the
    /// C# method names them (<c>cityId</c>), and applies <see cref="SerializerOptions"/>' policy
    /// only inside them; with a policy here (<see cref="JsonNamingPolicy.SnakeCaseLower"/>), each
    /// tool's input schema names them by it (<c>city_id</c>) and each call's arguments are named
    /// back before they bind. Defaults to <see langword="null"/>: as C# names them.
    /// </summary>
    public JsonNamingPolicy? ParameterNamingPolicy { get; set; }

    /// <summary>
    /// Gets or sets which types are strongly-typed IDs, described as the value they wrap (a
    /// <see cref="Guid"/> ID as a <c>uuid</c> string) rather than as the object
    /// Microsoft.Extensions.AI sees, keeping their description and default: it returns the type
    /// an ID wraps, or <see langword="null"/> for a type that isn't an ID. Defaults to
    /// <see langword="null"/>, which matches a struct whose only public instance property is
    /// <c>Value</c>, as Hlibz.OpenApi's <c>StronglyTypedIdOptions.ValueTypeOf</c> does.
    /// </summary>
    public Func<Type, Type?>? IdValueTypeOf { get; set; }

    /// <summary>
    /// Gets or sets the schema options the tools start from; their
    /// <see cref="AIJsonSchemaCreateOptions.TransformSchemaNode"/> runs first. Defaults to
    /// <see cref="AIJsonSchemaCreateOptions.Default"/>.
    /// </summary>
    public AIJsonSchemaCreateOptions SchemaCreateOptions { get; set; } = AIJsonSchemaCreateOptions.Default;

    /// <summary>
    /// Gets or sets changes to how XML summaries describe the schemas (Hlibz.XmlDocs.AI), such as
    /// the accessor wording removed.
    /// </summary>
    public Action<XmlDocumentationSchemaOptions>? XmlDocumentation { get; set; }

    /// <summary>
    /// Gets or sets a last change to each tool's input schema, after everything above (the
    /// parameters already named by <see cref="ParameterNamingPolicy"/>): leaving out a value no
    /// use case accepts, say. It gets the tool's method and its input schema to change in place.
    /// </summary>
    public Action<MethodInfo, JsonObject>? TransformInputSchema { get; set; }
}
