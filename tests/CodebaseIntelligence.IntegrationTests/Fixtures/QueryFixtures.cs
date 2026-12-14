namespace CodebaseIntelligence.IntegrationTests.Fixtures;

internal static class QueryFixtures
{
    public static void WriteMinimalCSharp(Support.GitFixtureRepo repo)
    {
        repo.Write(
            "App.csproj",
            """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
            </Project>
            """);
        repo.Write(
            "Customer.cs",
            """
            class CustomerRepository {
              void Save(Customer c) { Formatter.Format(c); }
            }
            class Customer { }
            static class Formatter { public static string Format(Customer c) => c.ToString(); }
            """);
    }

    public static void WriteMinimalTypeScript(Support.GitFixtureRepo repo)
    {
        repo.Write(
            "customer.ts",
            """
            export class CustomerRepository {
              save(c: Customer) { return formatCustomer(c); }
            }
            export class Customer {}
            function formatCustomer(c: Customer): string { return String(c); }
            """);
    }
}
