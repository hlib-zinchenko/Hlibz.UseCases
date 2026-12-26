---
name: hlibz-usecases
description: Write use cases and their handlers with Hlibz.UseCases (IUseCase records, IUseCaseHandler, DataAnnotations validation, IUseCaseFilter). Use when adding or changing a use case, its validation rules or its errors, calling one from an endpoint, tool or job, writing a filter, testing a handler, or fixing an HUC001 to HUC007 build error.
---

# Hlibz.UseCases

A use case is a record with its validation rules on it. Its handler returns a Hlibz.Results
`Result<T, TError>`. Clients call the handler through **its own interface**, which runs validation,
then the filters, then the handler.

```csharp
using System.ComponentModel.DataAnnotations;
using Hlibz.Results;
using Hlibz.UseCases;

public sealed record RenameCityCommand(Guid CityId, [Required, MaxLength(60)] string Name) : IUseCase;

[Error("cities_1001", ResultStatus.NotFound, "There's no city with this id.")]
public sealed record CityNotFound(Guid CityId) : Error;

public union RenameCityError(CityNotFound);

public interface IRenameCityCommandHandler : IUseCaseHandler<RenameCityCommand, CityDto, RenameCityError>;

internal sealed class RenameCityCommandHandler(ICityStore cities) : IRenameCityCommandHandler
{
    public async Task<Result<CityDto, RenameCityError>> HandleAsync(
        RenameCityCommand useCase,
        CancellationToken cancellationToken = default)
    {
        if (await cities.FindAsync(useCase.CityId, cancellationToken) is not { } city)
        {
            return new CityNotFound(useCase.CityId);
        }

        city.Rename(useCase.Name);
        return new CityDto(city.Id, city.Name);
    }
}
```

Errors and error sets are the `hlibz-results` skill. If it isn't installed, look in
`hlibz.results/<version>/` in the NuGet packages folder (`dotnet nuget locals global-packages --list`)
for `skills/hlibz-results/SKILL.md`, or `README.md` in versions before 3.2.

## Adding a use case

1. **Write the record**: ids and plain values, with the rules a value can be checked by alone.
2. **Declare its errors** and their union. A handler that fails only with ambient errors implements
   `IUseCaseHandler<TUseCase, TResult>`; `TResult` is `Unit` when there's no value to return.
3. **Declare the handler's interface**, with no members of its own, and the handler. Rules that need
   data (the title is taken) go in the handler, as errors.
4. **Check its assembly is in `AddUseCases([...])`.** Nothing else registers a handler, and one from an
   assembly that isn't listed fails only when it's resolved.
5. **Call it through the interface** from each client, and send the result as that client does.

## Call the interface, never the class

Injecting `RenameCityCommandHandler`, or creating it with `new`, compiles and runs the handler with
**no validation and no filters**, authorization filters included. The class is registered for the
pipeline's own use. The same goes for tests: resolve the interface from a container with
`AddUseCases`, unless the test is about the handler alone.

## Validation

Rules are DataAnnotations on the record's parameters or properties, nested records and list items
included. An invalid use case fails with the ambient `ValidationFailed`, keyed by path
(`Districts[0].Name`), and never reaches the handler, so don't check again there.

**These never run, and nothing warns about it:**

| Rule on | Instead |
|---|---|
| A subtype, in a property or list typed as its base | Put the rule on the base type, or check it in the use case's `IValidatableObject` |
| The values of a dictionary, or an `object` property | A list of records, or `IValidatableObject` |
| Nothing: a non-nullable `string Name` is not checked for null | `[Required]` |
| `[Required]` on an `int`, a `Guid` or another value type, whose default passes | `[Range]`, or make it nullable |

`IValidatableObject` runs only once every property rule passed. Give a custom `ValidationAttribute`
`IDescribedRule`, and a rule with no attribute `[RuleSummary("...")]`, so OpenAPI documents and MCP
schemas publish it.

## Filters

An `IUseCaseFilter` (`AddUseCaseFilter<T>()`) runs for every use case, after validation, in the order
registered. It returns `await next(context)`, or an ambient failure such as
`Result.Failure(new Forbidden())`; an error the handler doesn't declare throws. Register what it can
fail with, or documentation misses it:

```csharp
builder.Services.AddUseCaseFilter<AdminOnlyFilter>(useCase =>
    useCase.UseCaseType.IsDefined(typeof(AdminOnlyAttribute), inherit: false) ? [typeof(Forbidden)] : []);
```

For a lost race between two writers, use `AddConcurrencyConflictFilter(exception => ...)` rather than a
filter of your own, registered before the others.

## A test project's fake handlers

The generator runs there too, so a fake for a use case with another handler in the project is HUC005.
If nothing in it calls `AddUseCases` for its own assembly, turn the generator off in the project file:
`<HlibzUseCasesGenerator>false</HlibzUseCasesGenerator>`.

Options, the catalog and the rest: https://github.com/hlib-zinchenko/Hlibz.UseCases
