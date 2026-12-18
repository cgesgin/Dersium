using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace SchoolPlatform.Infrastructure.Persistence;

/// <summary>A module DbContext that can take part in a cross-module transaction.</summary>
public interface ITransactionParticipant
{
    DbContext Context { get; }
}

internal sealed class TransactionParticipant<TContext>(TContext context) : ITransactionParticipant
    where TContext : DbContext
{
    public DbContext Context => context;
}

/// <summary>
/// Runs work that spans several module DbContexts (e.g. creating an account in "auth" and a
/// membership in "schools") in ONE database transaction. All module contexts use the same
/// database, so they are attached to one connection and one transaction; with retry-on-failure
/// enabled the whole unit is retried by the execution strategy.
/// </summary>
public sealed class PlatformTransaction(IEnumerable<ITransactionParticipant> participants)
{
    public async Task<T> ExecuteAsync<T>(Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var contexts = participants.Select(p => p.Context).Distinct().ToList();
        var primary = contexts[0];
        var strategy = primary.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            foreach (var context in contexts)
            {
                context.ChangeTracker.Clear();
            }

            await using var transaction = await primary.Database.BeginTransactionAsync().ConfigureAwait(false);
            var connection = primary.Database.GetDbConnection();
            foreach (var context in contexts.Skip(1))
            {
                if (!ReferenceEquals(context.Database.GetDbConnection(), connection))
                {
                    context.Database.SetDbConnection(connection);
                }

                await context.Database.UseTransactionAsync(transaction.GetDbTransaction()).ConfigureAwait(false);
            }

            try
            {
                var result = await work().ConfigureAwait(false);
                await transaction.CommitAsync().ConfigureAwait(false);
                return result;
            }
            finally
            {
                foreach (var context in contexts.Skip(1))
                {
                    await context.Database.UseTransactionAsync(null).ConfigureAwait(false);
                }
            }
        }).ConfigureAwait(false);
    }

    public Task ExecuteAsync(Func<Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        return ExecuteAsync(async () =>
        {
            await work().ConfigureAwait(false);
            return true;
        });
    }
}

public static class TransactionParticipantExtensions
{
    public static IServiceCollection AddTransactionParticipant<TContext>(this IServiceCollection services)
        where TContext : DbContext
    {
        services.AddScoped<ITransactionParticipant, TransactionParticipant<TContext>>();
        services.TryAddScoped<PlatformTransaction>();
        return services;
    }
}
