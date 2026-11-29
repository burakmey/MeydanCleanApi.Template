using System.Linq.Expressions;
using MeydanCleanApi.Template.Application.Abstractions.Repositories;
using MeydanCleanApi.Template.Application.Common.Models.Pagination;
using MeydanCleanApi.Template.Domain.Entities.Base;
using MeydanCleanApi.Template.Domain.Exceptions;

namespace MeydanCleanApi.Template.UnitTests.Common;

/// <summary>
/// A read repository backed by a plain list.
/// </summary>
/// <remarks>
/// <para>
/// The project carries no mocking library, and these two interfaces are wide enough that stubbing
/// them inside every test file would bury the test in boilerplate. So they are stubbed once here,
/// over a list: a test hands in the rows it wants and the handler sees them through the same methods
/// it would use against the database.
/// </para>
/// <para>
/// Every member is virtual, so a test that needs one to misbehave — throw, return nothing, record
/// how it was called — overrides just that one.
/// </para>
/// </remarks>
public class StubReadRepository<T, TKey>(params T[] rows) : IReadRepository<T, TKey>
    where T : BaseEntity<TKey>
{
    /// <summary>Gets the rows this repository answers from. A test may add to it mid-test.</summary>
    public List<T> Rows { get; } = [.. rows];

    /// <inheritdoc />
    public virtual Task<T?> GetByIdAsync(TKey id, bool enableTracking = false,
        IReadOnlyList<Expression<Func<T, object>>>? includes = null, CancellationToken ct = default)
        => Task.FromResult(Rows.FirstOrDefault(row => EqualityComparer<TKey>.Default.Equals(row.Id, id)));

    /// <inheritdoc />
    public virtual async Task<T> GetByIdOrThrowAsync(TKey id, bool enableTracking = false,
        IReadOnlyList<Expression<Func<T, object>>>? includes = null, CancellationToken ct = default)
        => await GetByIdAsync(id, enableTracking, includes, ct) ?? throw IdNotFoundException.For<T>();

    /// <inheritdoc />
    public virtual Task<T?> FirstOrDefaultAsync(Expression<Func<T, bool>> predicate, bool enableTracking = false,
        IReadOnlyList<Expression<Func<T, object>>>? includes = null, CancellationToken ct = default)
        => Task.FromResult(Rows.FirstOrDefault(Compile(predicate)));

    /// <inheritdoc />
    public virtual Task<List<T>> FindAsync(Expression<Func<T, bool>> predicate, bool enableTracking = false,
        IReadOnlyList<Expression<Func<T, object>>>? includes = null, CancellationToken ct = default)
        => Task.FromResult(Rows.Where(Compile(predicate)).ToList());

    /// <inheritdoc />
    public virtual Task<List<T>> GetAllAsync(
        IReadOnlyList<Expression<Func<T, object>>>? includes = null, CancellationToken ct = default)
        => Task.FromResult(Rows.ToList());

    /// <inheritdoc />
    public virtual Task<List<T>> GetByIdsAsync(IEnumerable<TKey> ids, bool enableTracking = false,
        IReadOnlyList<Expression<Func<T, object>>>? includes = null, CancellationToken ct = default)
    {
        var wanted = ids.ToHashSet();
        return Task.FromResult(Rows.Where(row => wanted.Contains(row.Id)).ToList());
    }

    /// <inheritdoc />
    public virtual Task<PagedResponse<T>> GetPagedAsync(PagedRequest request,
        Expression<Func<T, bool>>? predicate = null,
        IReadOnlyList<Expression<Func<T, object>>>? includes = null,
        Func<IQueryable<T>, IQueryable<T>>? configureQuery = null, CancellationToken ct = default)
        => throw new NotSupportedException("Paging is covered against the real database instead.");

    /// <inheritdoc />
    public virtual Task<bool> AnyAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default)
        => Task.FromResult(Rows.Any(Compile(predicate)));

    /// <inheritdoc />
    public virtual Task<int> CountAsync(Expression<Func<T, bool>>? predicate = null, CancellationToken ct = default)
        => Task.FromResult(predicate is null ? Rows.Count : Rows.Count(Compile(predicate)));

    private static Func<T, bool> Compile(Expression<Func<T, bool>> predicate) => predicate.Compile();
}

/// <summary>
/// A write repository that records what it was asked to do instead of writing anything.
/// </summary>
/// <remarks>
/// The handlers under test say what should happen to a row but never save it themselves, so what a
/// test can check is which call was made against which row. Keeping the calls in order also makes
/// the sequence assertable, which matters where one step must not run before another.
/// </remarks>
public class StubWriteRepository<T, TKey> : IWriteRepository<T, TKey>
    where T : BaseEntity<TKey>
{
    /// <summary>Gets the rows passed to <see cref="AddAsync"/>, in order.</summary>
    public List<T> Added { get; } = [];

    /// <summary>Gets the rows passed to <see cref="HardDelete"/>, in order.</summary>
    public List<T> HardDeleted { get; } = [];

    /// <summary>Gets the rows passed to <see cref="SoftDelete"/>, in order.</summary>
    public List<T> SoftDeleted { get; } = [];

    /// <summary>Gets the rows passed to <see cref="Update"/>, in order.</summary>
    public List<T> Updated { get; } = [];

    /// <inheritdoc />
    public virtual Task AddAsync(T entity, CancellationToken ct = default)
    {
        Added.Add(entity);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public virtual Task AddRangeAsync(IEnumerable<T> entities, CancellationToken ct = default)
    {
        Added.AddRange(entities);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public virtual void Update(T entity) => Updated.Add(entity);

    /// <inheritdoc />
    public virtual void SoftDelete(T entity) => SoftDeleted.Add(entity);

    /// <inheritdoc />
    public virtual void SoftDeleteRange(IEnumerable<T> entities) => SoftDeleted.AddRange(entities);

    /// <inheritdoc />
    public virtual void HardDelete(T entity) => HardDeleted.Add(entity);

    /// <inheritdoc />
    public virtual void HardDeleteRange(IEnumerable<T> entities) => HardDeleted.AddRange(entities);
}

/// <summary>
/// A unit of work that counts saves and runs a transaction body straight through.
/// </summary>
/// <remarks>
/// Running the body inline is what lets a test see what happens inside a transaction. It cannot
/// show that a rollback really rolls back — only a database can — but it does show whether the
/// handler put the irreversible step after the recoverable one, which is the part that lives in the
/// handler and can regress there.
/// </remarks>
public class StubUnitOfWork : IUnitOfWork
{
    /// <summary>Gets how many times the handler asked to save.</summary>
    public int SaveCount { get; private set; }

    /// <summary>Gets how many times the handler opened a transaction.</summary>
    public int TransactionCount { get; private set; }

    /// <inheritdoc />
    public virtual Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        SaveCount++;
        return Task.FromResult(1);
    }

    /// <inheritdoc />
    public virtual async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        TransactionCount++;
        await operation(ct);
    }
}
