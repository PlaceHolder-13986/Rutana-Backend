namespace Rutana.API.Shared.Domain.Repositories;

public interface IUnitOfWork
{
    Task CompleteAsync();

    Task ExecuteInTransactionAsync(Func<Task> operation);
} 