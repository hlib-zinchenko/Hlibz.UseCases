#!/usr/bin/env bash
# Checks the packed package the way consumers get it, which the tests can't: they reference the
# source generator as a project analyzer. Builds, outside the repo, two projects:
#   Shared  a class library referencing Hlibz.UseCases, holding one use case and its handler,
#   App     a console app referencing only Shared (so the package only indirectly),
#   Fakes   a test-like library referencing only Shared, opted out of the generator
#           (HlibzUseCasesGenerator=false), with a fake handler nested privately in a test class:
#           the generator would reject it (HUC002), so it builds only when the opt-out works,
# then runs App: AddUseCases must register Shared's handler wrapped in its pipeline, and an
# invalid use case must fail validation before the handler runs, and the handler's declared
# error must come back as its error set's case. AddUseCases throws for an
# assembly the generator didn't run on, so a generator that is missing from the package, doesn't
# load or doesn't reach a consumer fails the check.
#
# Usage: check-packed-generator.sh <directory holding the .nupkg files>
set -euo pipefail

artifacts="$(cd "$1" && pwd)"
package="$(ls "$artifacts"/Hlibz.UseCases.[0-9]*.nupkg)"
version="$(basename "$package" .nupkg)"
version="${version#Hlibz.UseCases.}"

# The physical path: restore drops a project reference reached through a symlink (macOS /var).
work="$(cd "$(mktemp -d)" && pwd -P)"
trap 'rm -rf "$work"' EXIT
# Its own package cache: the packed version must never land in the machine-wide one.
export NUGET_PACKAGES="$work/packages"

cat > "$work/nuget.config" <<XML
<configuration>
  <packageSources>
    <clear />
    <add key="artifacts" value="$artifacts" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="artifacts">
      <package pattern="Hlibz.UseCases" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
XML

mkdir "$work/Shared" "$work/App" "$work/Fakes"

cat > "$work/Shared/Shared.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Hlibz.UseCases" Version="$version" />
  </ItemGroup>
</Project>
XML

cat > "$work/Shared/Ping.cs" <<'CS'
using System.ComponentModel.DataAnnotations;
using Hlibz.Results;
using Hlibz.UseCases;

namespace Shared;

public sealed record PingCommand([Required, MaxLength(4)] string Text) : IUseCase;

[Error("ping_1001", ResultStatus.Conflict, "The text is taken.")]
public sealed record TextTaken(string Text) : Error;

public union PingError(TextTaken);

public interface IPingCommandHandler : IUseCaseHandler<PingCommand, string, PingError>;

internal sealed class PingCommandHandler : IPingCommandHandler
{
    public Task<Result<string, PingError>> HandleAsync(PingCommand useCase, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<string, PingError>>(
            useCase.Text == "busy" ? new TextTaken(useCase.Text) : $"pong {useCase.Text}");
}
CS

cat > "$work/App/App.csproj" <<'XML'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net11.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.Extensions.DependencyInjection" Version="11.0.0" />
    <ProjectReference Include="../Shared/Shared.csproj" />
  </ItemGroup>
</Project>
XML

cat > "$work/App/Program.cs" <<'CS'
using Hlibz.Results;
using Hlibz.UseCases;
using Microsoft.Extensions.DependencyInjection;
using Shared;

ServiceCollection services = new();
services.AddUseCases([typeof(PingCommand).Assembly]);
using ServiceProvider provider = services.BuildServiceProvider();
using IServiceScope scope = provider.CreateScope();
IPingCommandHandler handler = scope.ServiceProvider.GetRequiredService<IPingCommandHandler>();

Result<string, PingError> valid = await handler.HandleAsync(new PingCommand("ok"));
Result<string, PingError> invalid = await handler.HandleAsync(new PingCommand("too long"));
Result<string, PingError> taken = await handler.HandleAsync(new PingCommand("busy"));
Console.WriteLine($"valid: {valid}; invalid: {invalid}; taken: {taken}");
return valid.IsSuccess
       && invalid.Error is ValidationFailed { Errors: var errors } && errors.ContainsKey("Text")
       && taken.DeclaredError is TextTaken { Text: "busy" }
    ? 0
    : 1;
CS

cat > "$work/Fakes/Fakes.csproj" <<'XML'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <HlibzUseCasesGenerator>false</HlibzUseCasesGenerator>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../Shared/Shared.csproj" />
  </ItemGroup>
</Project>
XML

cat > "$work/Fakes/PingTests.cs" <<'CS'
using Hlibz.Results;
using Shared;

namespace Fakes;

public static class PingTests
{
    public static Task<Result<string, PingError>> PingAsync() => new FakePingHandler().HandleAsync(new PingCommand("ok"));

    private sealed class FakePingHandler : IPingCommandHandler
    {
        public Task<Result<string, PingError>> HandleAsync(PingCommand useCase, CancellationToken cancellationToken = default) =>
            Task.FromResult<Result<string, PingError>>("fake");
    }
}
CS

echo "Checking Hlibz.UseCases $version from $artifacts"
dotnet run --project "$work/App/App.csproj"
echo "Checking HlibzUseCasesGenerator=false"
dotnet build "$work/Fakes/Fakes.csproj"
