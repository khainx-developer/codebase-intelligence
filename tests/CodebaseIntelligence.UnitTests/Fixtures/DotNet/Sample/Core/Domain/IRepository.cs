namespace Core.Domain;

public interface IRepository<T>
{
    T? Find(int id);
}

public interface IReadRepository<T> : IRepository<T>
{
}
