#!/usr/bin/env bash
# Checks the agent skills in the packed packages (skills/<name>/SKILL.md) the way consumers get
# them: restores, outside the repo, a project that references every package, then
#   - each package holds exactly the skills of its src/<Package>/skills folder,
#   - dotnet-inspect accepts them (the name matches the folder, the description is 1 to 1024
#     characters). One invalid skill fails that command for every project that references the
#     package. Only `project` validates: `package <nupkg> -S Skills` lists broken skills too.
#
# Usage: check-packed-skills.sh <directory holding the .nupkg files>
set -euo pipefail

inspect_version="0.28.0"

artifacts="$(cd "$1" && pwd)"
repo="$(cd "$(dirname "$0")/../.." && pwd)"
package="$(ls "$artifacts"/Hlibz.UseCases.[0-9]*.nupkg)"
version="$(basename "$package" .nupkg)"
version="${version#Hlibz.UseCases.}"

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
    <clear />
    <packageSource key="artifacts">
      <package pattern="Hlibz.UseCases" />
      <package pattern="Hlibz.UseCases.*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
XML

mkdir "$work/App"
cat > "$work/App/App.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Hlibz.UseCases" Version="$version" />
    <PackageReference Include="Hlibz.UseCases.Mcp" Version="$version" />
  </ItemGroup>
</Project>
XML

cd "$work/App"
dotnet restore --verbosity quiet
dotnet tool install dotnet-inspect --version "$inspect_version" --tool-path "$work/tools" > /dev/null

echo "Checking the skills of Hlibz.UseCases* $version from $artifacts"
for source in "$repo"/src/Hlibz.UseCases*/skills; do
  id="$(basename "$(dirname "$source")" | tr '[:upper:]' '[:lower:]')"
  diff -r "$source" "$NUGET_PACKAGES/$id/$version/skills"

  # dotnet-inspect reads the header leniently; a strict YAML parser fails on a second ": ".
  if grep -nE '^(name|description): .*(: | #)' "$source"/*/SKILL.md; then
    echo "Reword the value above: unquoted YAML can't hold ': ' or ' #'." >&2
    exit 1
  fi
done

"$work/tools/dotnet-inspect" project App.csproj -S Skills --columns Package,Name
