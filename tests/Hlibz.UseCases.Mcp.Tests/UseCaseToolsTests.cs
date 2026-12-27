namespace Hlibz.UseCases.Mcp.Tests;

public sealed class UseCaseToolsTests
{
    private static readonly Guid Lviv = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public async Task InputSchema_WithNamingPolicy_NamesParametersByIt()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        JsonObject schema = await server.InputSchemaAsync("rename_city");

        Assert.Equal(
            ["city_id", "new_name", "country_code"],
            schema["properties"]!.AsObject().Select(property => property.Key));
        Assert.Equal(
            ["city_id", "new_name"],
            schema["required"]!.AsArray().Select(name => name!.GetValue<string>()));
    }

    [Fact]
    public async Task InputSchema_WithStronglyTypedIdParameter_DescribesItAsUuidWithItsDescription()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        JsonNode id = (await server.InputSchemaAsync("rename_city"))["properties"]!["city_id"]!;

        Assert.Equal("string", id["type"]!.GetValue<string>());
        Assert.Equal("uuid", id["format"]!.GetValue<string>());
        Assert.Equal("The city to rename.", id["description"]!.GetValue<string>());
    }

    [Fact]
    public async Task InputSchema_WithRuleOnToolParameter_WritesItsKeywordAndSentence()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        JsonNode code = (await server.InputSchemaAsync("rename_city"))["properties"]!["country_code"]!;

        Assert.Equal("^[A-Z]{2}$", code["pattern"]!.GetValue<string>());
        Assert.Equal("A two-letter ISO country code.", code["description"]!.GetValue<string>());
    }

    [Fact]
    public async Task InputSchema_WithRecordParameter_DescribesItsPropertiesBySummaryThenRule()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        JsonNode command = (await server.InputSchemaAsync("rename_city_from"))["properties"]!["command"]!;
        JsonNode code = command["properties"]!["country_code"]!;
        JsonNode id = command["properties"]!["city_id"]!;

        Assert.Equal("^[A-Z]{2}$", code["pattern"]!.GetValue<string>());
        Assert.Equal(
            "The country it is in.\n\nA two-letter ISO country code.",
            code["description"]!.GetValue<string>());
        Assert.Equal("uuid", id["format"]!.GetValue<string>());
        Assert.Equal("The city to rename.", id["description"]!.GetValue<string>());
        Assert.Equal(40, command["properties"]!["new_name"]!["maxLength"]!.GetValue<int>());
    }

    [Fact]
    public async Task OutputSchema_WithStronglyTypedId_DescribesItAsUuid()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        JsonNode output = JsonNode.Parse((await server.ToolAsync("rename_city")).OutputSchema!.Value.GetRawText())!;

        Assert.Equal("uuid", output["properties"]!["id"]!["format"]!.GetValue<string>());
        Assert.Equal("The city's id.", output["properties"]!["id"]!["description"]!.GetValue<string>());
    }

    [Fact]
    public async Task InputSchema_WithTransform_RunsItLast()
    {
        await using McpTestServer server = await McpTestServer.StartAsync(options =>
            options.TransformInputSchema = (method, schema) => schema["x-tool"] = method.Name);

        JsonObject schema = await server.InputSchemaAsync("rename_city");

        Assert.Equal(nameof(CityTools.RenameAsync), schema["x-tool"]!.GetValue<string>());
        Assert.True(schema["properties"]!.AsObject().ContainsKey("city_id"));
    }

    [Fact]
    public async Task Call_WithPublishedParameterNames_BindsThem()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync(
            "rename_city",
            new() { ["city_id"] = Lviv, ["new_name"] = "Lemberg" });

        Assert.NotEqual(true, result.IsError);
        Assert.Equal("Lemberg", result.StructuredContent!.Value.GetProperty("name").GetString());
    }

    [Fact]
    public async Task Call_WithUseCaseFailing_ReturnsItsErrorWithSnakeCaseDetails()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync(
            "rename_city",
            new() { ["city_id"] = Guid.Empty, ["new_name"] = "Nowhere" });

        Assert.True(result.IsError);
        Assert.Equal("city_not_found", result.StructuredContent!.Value.GetProperty("code").GetString());
        Assert.True(result.StructuredContent.Value.GetProperty("details").TryGetProperty("city_id", out _));
    }

    [Fact]
    public async Task Call_WithMalformedId_ReturnsValidationFailedKeyedByTheArgument()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync(
            "rename_city",
            new() { ["city_id"] = "not-a-guid", ["new_name"] = "Lemberg" });

        Assert.Equal(["Expected a string in the uuid format."], ValidationErrors(result)["city_id"]);
        Assert.Equal(
            "validation_failed: Fix: city_id: Expected a string in the uuid format.",
            Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text);
    }

    [Fact]
    public async Task Call_WithMissingRequiredArgument_ReturnsValidationFailed()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync("rename_city", new() { ["city_id"] = Lviv });

        Assert.Equal(["The argument is required."], ValidationErrors(result)["new_name"]);
    }

    [Fact]
    public async Task Call_WithSeveralMalformedArguments_ReportsEach()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync(
            "repeat",
            new() { ["text"] = 5, ["times"] = "twice", ["casing"] = "Loud" });

        Dictionary<string, string[]> errors = ValidationErrors(result);
        Assert.Equal(["Expected a string."], errors["text"]);
        Assert.Equal(["Expected an integer."], errors["times"]);
        Assert.Equal(["Expected one of: AsIs, Upper."], errors["casing"]);
    }

    [Fact]
    public async Task Call_WithMalformedNestedValue_KeysItByItsPath()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync(
            "rename_city_from",
            new() { ["command"] = new Dictionary<string, object?> { ["city_id"] = "nope", ["new_name"] = "Lemberg" } });

        Assert.Equal(["Expected a string in the uuid format."], ValidationErrors(result)["command.city_id"]);
    }

    [Fact]
    public async Task Call_WithMissingRequiredProperty_NamesIt()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync(
            "plan_trip",
            new() { ["plan"] = new Dictionary<string, object?> { ["name"] = "Carpathians" } });

        KeyValuePair<string, string[]> error = Assert.Single(ValidationErrors(result));
        Assert.Equal("plan.options", error.Key);
        Assert.Equal(["The property options is required."], error.Value);
    }

    [Fact]
    public async Task Call_WithSeveralMissingRequiredProperties_NamesEach()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync(
            "plan_trip",
            new() { ["plan"] = new Dictionary<string, object?> { ["note"] = "In May" } });

        Assert.Equal(["plan.name", "plan.options"], ValidationErrors(result).Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Call_WithMissingRequiredPropertyOfAnItem_KeysItByItsPath()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync(
            "plan_trip",
            new()
            {
                ["plan"] = new Dictionary<string, object?>
                {
                    ["name"] = "Carpathians",
                    ["options"] = new Dictionary<string, object?> { ["is_refundable"] = true },
                    ["stops"] = new object[]
                    {
                        new Dictionary<string, object?> { ["city_id"] = Lviv, ["nights"] = 1 },
                        new Dictionary<string, object?> { ["city_id"] = Lviv },
                    },
                },
            });

        KeyValuePair<string, string[]> error = Assert.Single(ValidationErrors(result));
        Assert.Equal("plan.stops[1].nights", error.Key);
        Assert.Equal(["The property nights is required."], error.Value);
    }

    [Fact]
    public async Task Call_WithPropertiesInAnotherCase_NamesOnlyTheMissingOne()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync(
            "plan_trip",
            new() { ["plan"] = Json("""{ "Name": "Carpathians" }""") });

        Assert.Equal("plan.options", Assert.Single(ValidationErrors(result)).Key);
    }

    [Fact]
    public async Task Call_WithMissingRequiredPropertyOfANullableStruct_NamesIt()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync("plan_trip", new() { ["plan"] = Plan("budget", new Dictionary<string, object?> { ["amount"] = 5 }) });

        Assert.Equal("plan.budget.currency", Assert.Single(ValidationErrors(result)).Key);
    }

    [Fact]
    public async Task Call_WithMissingRequiredPropertyOfADictionaryValue_KeysItByItsPath()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync("plan_trip", new() { ["plan"] = Plan("options_by_country", Json("""{ "UA": {} }""")) });

        Assert.Equal("plan.options_by_country.ua.is_refundable", Assert.Single(ValidationErrors(result)).Key);
    }

    [Fact]
    public async Task Call_WithAPropertyInAnotherCaseOnThePath_NamesTheMissingOneBelowIt()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        JsonElement plan = Json(
            """{ "name": "Carpathians", "options": { "is_refundable": true }, "Budget": { "amount": 5 } }""");
        CallToolResult result = await server.CallAsync("plan_trip", new() { ["plan"] = plan });

        Assert.Equal("plan.budget.currency", Assert.Single(ValidationErrors(result)).Key);
    }

    [Fact]
    public async Task Call_WithAPropertyItsOwnConverterRefuses_DoesNotNamePropertiesOfItsType()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync("plan_trip", new() { ["plan"] = Plan("deposit", new Dictionary<string, object?> { ["value"] = "5 EUR" }) });

        Assert.Equal("plan.deposit", Assert.Single(ValidationErrors(result)).Key);
    }

    [Fact]
    public async Task Call_WithAConverterReportingAHugeIndex_StillReturnsValidationFailed()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync("plan_trip", new() { ["plan"] = Plan("odd", new Dictionary<string, object?>()) });

        Assert.StartsWith("plan", Assert.Single(ValidationErrors(result)).Key, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Call_WithAConverterReportingANonAsciiIndex_StillReturnsValidationFailed()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync("plan_trip", new() { ["plan"] = Plan("odd", "$[\u0663]") });

        Assert.StartsWith("plan", Assert.Single(ValidationErrors(result)).Key, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Call_WithMissingRequiredPropertyNamedByAnAttribute_GivesItsExactName()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync("plan_trip", new() { ["plan"] = Plan("payment", new Dictionary<string, object?>()) });

        Assert.Equal(["The property payMethod is required."], Assert.Single(ValidationErrors(result)).Value);
    }

    [Fact]
    public async Task Call_WithATextForARecord_SaysItExpectsAnObject()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync("plan_trip", new() { ["plan"] = "Carpathians" });

        Assert.Equal(["Expected an object."], ValidationErrors(result)["plan"]);
    }

    [Fact]
    public async Task Call_WithNullForValueType_ReturnsValidationFailed()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync("repeat", new() { ["text"] = "a", ["times"] = null });

        Assert.Equal(["Expected an integer."], ValidationErrors(result)["times"]);
    }

    [Fact]
    public async Task Call_WithoutParameterNamingPolicy_KeysByTheCSharpName()
    {
        await using McpTestServer server = await McpTestServer.StartAsync(options => options.ParameterNamingPolicy = null);

        CallToolResult result = await server.CallAsync("repeat", new() { ["text"] = "a", ["times"] = "x" });

        Assert.True(ValidationErrors(result).ContainsKey("times"));
    }

    [Fact]
    public async Task Call_WithValidArguments_BindsThem()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        CallToolResult result = await server.CallAsync(
            "repeat",
            new() { ["text"] = "ab", ["times"] = 2, ["casing"] = "Upper" });

        Assert.NotEqual(true, result.IsError);
        Assert.Equal("ABAB", Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text);
    }

    [Fact]
    public async Task Errors_OfToolRunningUseCase_ListItsSetValidationAndFiltersErrors()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        Assert.Equal(
            ["city_not_found", "validation_failed", "concurrency_conflict", "forbidden"],
            await server.ErrorCodesAsync("rename_city"));
    }

    [Fact]
    public async Task Errors_OfReadOnlyTool_StillListTheFiltersErrors()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        Assert.Equal(["concurrency_conflict"], await server.ErrorCodesAsync("ping"));
    }

    [Fact]
    public async Task Errors_OfToolRunningNoUseCase_AreItsArgumentsValidation()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        Assert.Equal(["validation_failed"], await server.ErrorCodesAsync("echo"));
    }

    [Fact]
    public async Task Errors_OfToolWithArgumentsAndUseCaseWithoutRules_ListValidationBeforeAmbientErrors()
    {
        await using McpTestServer server = await McpTestServer.StartAsync();

        Assert.Equal(["validation_failed", "concurrency_conflict"], await server.ErrorCodesAsync("ping_with"));
    }

    /// <summary>JSON sent as written. The errors come back keyed in snake_case all the same.</summary>
    private static JsonElement Json(string json) => JsonSerializer.Deserialize<JsonElement>(json);

    /// <summary>A plan with all it requires, and one more property.</summary>
    private static Dictionary<string, object?> Plan(string property, object? value) =>
        new()
        {
            ["name"] = "Carpathians",
            ["options"] = new Dictionary<string, object?> { ["is_refundable"] = true },
            [property] = value,
        };

    private static Dictionary<string, string[]> ValidationErrors(CallToolResult result)
    {
        Assert.True(result.IsError);
        JsonElement structured = result.StructuredContent!.Value;
        Assert.Equal("validation_failed", structured.GetProperty("code").GetString());
        return structured.GetProperty("details").GetProperty("errors").Deserialize<Dictionary<string, string[]>>()!;
    }

    [Fact]
    public void DefaultIdValueTypeOf_WithSingleValueStruct_IsItsValueType()
    {
        Assert.Equal(typeof(Guid), Internal.UseCaseToolSchemas.DefaultIdValueTypeOf(typeof(CityId)));
        Assert.Null(Internal.UseCaseToolSchemas.DefaultIdValueTypeOf(typeof(Guid)));
        Assert.Null(Internal.UseCaseToolSchemas.DefaultIdValueTypeOf(typeof(CityDto)));
        Assert.Null(Internal.UseCaseToolSchemas.DefaultIdValueTypeOf(typeof(DateTime)));
    }
}
