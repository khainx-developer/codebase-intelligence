namespace Core.Domain;

public sealed class CustomerRepository : IRepository<Customer>
{
    private readonly List<Customer> _items = new();

    public Customer? Find(int id) => _items.FirstOrDefault(c => c.Id == id);
}
