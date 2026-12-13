using Core.Domain;

namespace Core;

public static class NameofSample
{
    public static string Describe(Customer customer) => nameof(customer) + nameof(Customer);
}
