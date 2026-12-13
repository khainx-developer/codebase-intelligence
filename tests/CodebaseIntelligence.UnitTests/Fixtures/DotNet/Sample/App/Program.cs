using Core;
using Core.Domain;

namespace App;

public static class Program
{
    public static void Main()
    {
        var repository = new CustomerRepository();
        Console.WriteLine(Formatter.Format(repository.Find(1)?.ToString() ?? string.Empty));
    }
}
