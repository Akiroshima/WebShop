using MurketApi.Application.Abstractions;

namespace MurketApi.Infrastructure.Persistence.InMemory;

/// <summary>
/// Единица работы в памяти: операция от начала до конца выполняется под исключительным замком
/// хранилища — другие запросы не видят промежуточное состояние. Вложенная единица работы
/// присоединяется к уже удерживаемому замку. Отката при исключении нет (это транзакция даёт
/// только PostgreSQL — см. PostgresUnitOfWork).
/// </summary>
public sealed class InMemoryUnitOfWork(InMemoryDb db) : IUnitOfWork
{
    public Task<T> ExecuteAsync<T>(Func<Task<T>> operation) => db.ExclusiveAsync(operation);

    public Task ExecuteAsync(Func<Task> operation) => db.ExclusiveAsync(operation);
}
