namespace CodebaseIntelligence.IntegrationTests.Fixtures;

internal static class SemanticFixtures
{
    public const string LatePaymentQuestion = "where is late payment pricing handled?";
    public const string CalculateFeeIdentifier = "PaymentService.CalculateFee";
    public const string LatePaymentQualifiedName = "Payments.LatePaymentPricing";

    public static void WritePaymentsRepository(Support.GitFixtureRepo repo)
    {
        repo.Write(
            "Payments.csproj",
            """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
            </Project>
            """);
        repo.Write(
            "PaymentService.cs",
            """
            namespace Payments;

            public class PaymentService
            {
                public decimal CalculateFee(decimal amount) => amount * 0.02m;

                public void AssessOverdueInvoice() => LatePaymentPricing.ApplyLatePaymentPenalty();
            }
            """);
        repo.Write(
            "LatePaymentPricing.cs",
            """
            namespace Payments;

            public static class LatePaymentPricing
            {
                public static void ApplyLatePaymentPenalty()
                {
                    // Handles late payment pricing when invoices are overdue.
                }
            }
            """);
        repo.Write(
            "docs/billing.md",
            """
            # Billing

            ## Late payment fees

            When a customer pays late, late payment pricing rules determine penalties.
            """);
    }
}
