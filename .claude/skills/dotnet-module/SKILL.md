---
name: dotnet-module
description: Add a new project (module) to the CodebaseIntelligence solution with correct references, packages, and test project. Use when creating any new src/ or tests/ project.
---

# Add a .NET module

1. Check the dependency rules in AGENTS.md. Decide the allowed references before creating anything.
2. Create the project (net10.0, class library unless it is a host):
   `dotnet new classlib -n CodebaseIntelligence.<Name> -o src/CodebaseIntelligence.<Name>`
3. Add to the solution: `dotnet sln CodebaseIntelligence.slnx add src/CodebaseIntelligence.<Name>`
4. Do NOT put versions in the csproj. Add `<PackageVersion>` entries to `Directory.Packages.props` and bare `<PackageReference Include="..."/>` in the project.
5. Shared settings (TargetFramework, Nullable, ImplicitUsings, TreatWarningsAsErrors, LangVersion) come from `Directory.Build.props`; do not duplicate them.
6. Add project references only inward (toward Domain/Abstractions). Never add a reference that creates a cycle or links two connectors/analyzers.
7. Expose DI registration through one `Add<Name>(this IServiceCollection)` extension in the module; hosts call it.
8. Mark implementation types `internal sealed`; make only contracts public.
9. Add a matching test project or folder in `tests/` and a smoke test.
10. Run `dotnet build` and `dotnet test`; confirm no warnings.
