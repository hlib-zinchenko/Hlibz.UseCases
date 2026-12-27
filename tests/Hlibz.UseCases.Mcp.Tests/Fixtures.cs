using System.Text.Json.Serialization;

namespace Hlibz.UseCases.Mcp.Tests;

/// <summary>A city's id.</summary>
[JsonConverter(typeof(CityIdConverter))]
public readonly record struct CityId(Guid Value);

public sealed class CityIdConverter : JsonConverter<CityId>
{
    public override CityId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        new(reader.GetGuid());

    public override void Write(Utf8JsonWriter writer, CityId value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}

/// <summary>A two-letter country code.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class CountryCodeAttribute : ValidationAttribute, IDescribedRule
{
    public override bool IsValid(object? value) => value is not string code || code.Length == 2;

    public void Describe(RuleDescription rule)
    {
        rule.Pattern = "^[A-Z]{2}$";
        rule.AddText("A two-letter ISO country code.");
    }
}

/// <summary>A city as a tool returns it.</summary>
/// <param name="Id">The city's id.</param>
/// <param name="Name">The city's name.</param>
public sealed record CityDto(CityId Id, string Name);

/// <summary>A city to rename.</summary>
/// <param name="CityId">The city to rename.</param>
/// <param name="NewName">The name it gets.</param>
/// <param name="CountryCode">The country it is in.</param>
public sealed record RenameCityCommand(
    CityId CityId,
    [property: Required, MaxLength(40)] string NewName,
    [property: CountryCode] string? CountryCode) : IUseCase;

[Error("city_not_found", ResultStatus.NotFound, "The city doesn't exist.")]
public sealed record CityNotFound(CityId CityId) : Error;

public union RenameCityError(CityNotFound);

public interface IRenameCityCommandHandler : IUseCaseHandler<RenameCityCommand, CityDto, RenameCityError>;

internal sealed class RenameCityCommandHandler : IRenameCityCommandHandler
{
    public Task<Result<CityDto, RenameCityError>> HandleAsync(
        RenameCityCommand useCase,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<CityDto, RenameCityError>>(useCase.CityId.Value == Guid.Empty
            ? new CityNotFound(useCase.CityId)
            : new CityDto(useCase.CityId, useCase.NewName));
}

public sealed record PingQuery : IUseCase;

public interface IPingQueryHandler : IUseCaseHandler<PingQuery, string>;

internal sealed class PingQueryHandler : IPingQueryHandler
{
    public Task<Result<string>> HandleAsync(PingQuery useCase, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<string>>("pong");
}

/// <summary>A trip to plan.</summary>
public sealed record TripPlan
{
    /// <summary>Gets the trip's name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets how the trip is booked.</summary>
    public required TripOptions Options { get; init; }

    /// <summary>Gets the stops on the way.</summary>
    public IReadOnlyCollection<TripStop> Stops { get; init; } = [];

    /// <summary>Gets a note on the trip.</summary>
    public string? Note { get; init; }

    /// <summary>Gets what the trip may cost.</summary>
    public TripBudget? Budget { get; init; }

    /// <summary>Gets the days spent in each country, by its code.</summary>
    public IReadOnlyDictionary<string, TripOptions> OptionsByCountry { get; init; } =
        new Dictionary<string, TripOptions>();

    /// <summary>Gets the deposit, written as a text such as <c>5 EUR</c>.</summary>
    [JsonConverter(typeof(TripBudgetTextConverter))]
    public TripBudget Deposit { get; init; }

    /// <summary>Gets how the trip is paid.</summary>
    public TripPayment? Payment { get; init; }

    /// <summary>Gets a part whose converter reports a path of its own.</summary>
    public OddPath? Odd { get; init; }
}

/// <summary>How a trip is paid, under a name the naming policy wouldn't give.</summary>
public sealed record TripPayment
{
    /// <summary>Gets the method.</summary>
    [JsonPropertyName("payMethod")]
    public required string Method { get; init; }
}

/// <summary>What a trip may cost.</summary>
public readonly record struct TripBudget
{
    /// <summary>Gets the amount.</summary>
    public required decimal Amount { get; init; }

    /// <summary>Gets the currency.</summary>
    public required string Currency { get; init; }
}

/// <summary>Reads a budget from a text such as <c>5 EUR</c>.</summary>
public sealed class TripBudgetTextConverter : JsonConverter<TripBudget>
{
    public override TripBudget Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException();
        }

        string[] parts = reader.GetString()!.Split(' ');
        return new TripBudget
        {
            Amount = decimal.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture),
            Currency = parts[1],
        };
    }

    public override void Write(Utf8JsonWriter writer, TripBudget value, JsonSerializerOptions options) =>
        writer.WriteStringValue($"{value.Amount} {value.Currency}");
}

/// <summary>A value whose converter reports a path of its own.</summary>
[JsonConverter(typeof(OddPathConverter))]
public sealed record OddPath;

/// <summary>Always fails, at the path the value gives, or else at an index no array has.</summary>
public sealed class OddPathConverter : JsonConverter<OddPath>
{
    public override OddPath Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        throw new JsonException(
            "Odd.",
            reader.TokenType == JsonTokenType.String ? reader.GetString() : "$[99999999999]",
            0,
            0);

    public override void Write(Utf8JsonWriter writer, OddPath value, JsonSerializerOptions options) =>
        writer.WriteNullValue();
}

/// <summary>How a trip is booked.</summary>
public sealed record TripOptions
{
    /// <summary>Gets a value indicating whether the trip can be refunded.</summary>
    public required bool IsRefundable { get; init; }
}

/// <summary>One stop of a trip.</summary>
public sealed record TripStop
{
    /// <summary>Gets the city to stop in.</summary>
    public required CityId CityId { get; init; }

    /// <summary>Gets how many nights to stay.</summary>
    public required int Nights { get; init; }
}

[McpServerToolType]
public static class CityTools
{
    [McpServerTool(Name = "plan_trip", ReadOnly = true)]
    [Description("Plans a trip.")]
    public static string PlanTrip(TripPlan plan) => $"{plan.Name}: {plan.Stops.Count}";

    [McpServerTool(Name = "rename_city", UseStructuredContent = true)]
    [Description("Renames a city.")]
    public static async Task<CityDto> RenameAsync(
        IRenameCityCommandHandler handler,
        [Description("The city to rename.")] CityId cityId,
        string newName,
        [CountryCode] string? countryCode = null,
        CancellationToken cancellationToken = default) =>
        (await handler.HandleAsync(new RenameCityCommand(cityId, newName, countryCode), cancellationToken))
        .ValueOrThrow();

    [McpServerTool(Name = "rename_city_from", UseStructuredContent = true)]
    [Description("Renames a city from a command.")]
    public static async Task<CityDto> RenameFromAsync(
        IRenameCityCommandHandler handler,
        RenameCityCommand command,
        CancellationToken cancellationToken = default) =>
        (await handler.HandleAsync(command, cancellationToken)).ValueOrThrow();

    [McpServerTool(Name = "ping", ReadOnly = true)]
    [Description("Answers.")]
    public static async Task<string> PingAsync(IPingQueryHandler handler, CancellationToken cancellationToken = default) =>
        (await handler.HandleAsync(new PingQuery(), cancellationToken)).ValueOrThrow();

    [McpServerTool(Name = "ping_with", ReadOnly = true)]
    [Description("Answers, with a note nobody reads.")]
    public static async Task<string> PingWithAsync(
        IPingQueryHandler handler,
        string note,
        CancellationToken cancellationToken = default) =>
        note + (await handler.HandleAsync(new PingQuery(), cancellationToken)).ValueOrThrow();

    [McpServerTool(Name = "echo", ReadOnly = true)]
    [Description("Echoes without a use case.")]
    public static string Echo(string text) => text;

    [McpServerTool(Name = "repeat", ReadOnly = true)]
    [Description("Repeats a text.")]
    public static string Repeat(string text, int times, Casing casing = Casing.AsIs)
    {
        string repeated = string.Concat(Enumerable.Repeat(text, times));
        return casing == Casing.Upper ? repeated.ToUpperInvariant() : repeated;
    }
}

[JsonConverter(typeof(JsonStringEnumConverter<Casing>))]
public enum Casing
{
    AsIs,
    Upper,
}

internal sealed class NoopFilter : IUseCaseFilter
{
    public ValueTask<Result> InvokeAsync(UseCaseContext context, UseCaseFilterDelegate next) => next(context);
}
