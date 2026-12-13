namespace Core.Domain;

public class Customer : Entity
{
    public Customer(string name) => Name = name;

    public string Name { get; set; } = string.Empty;

    public override string ToString() => Formatter.Format(Name);
}
