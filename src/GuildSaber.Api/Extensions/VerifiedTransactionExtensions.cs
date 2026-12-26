using System.Data;
using System.Runtime.CompilerServices;
using GuildSaber.Database.Contexts.Server;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace GuildSaber.Api.Extensions;

internal static class VerifiedTransactionExtensions
{
    /// <summary>
    /// Preserve the write result if PostgreSQL committed before the connection failed.
    /// The verification callback waits on the same lock as the write before checking its transaction ID.
    /// </summary>
    internal static Task<T> ExecuteVerifiedTransactionAsync<TState, T>(
        this ServerDbContext db, TState state, Func<TState, CancellationToken, Task<T>> operation,
        Func<ServerDbContext, TState, CancellationToken, Task> waitForCommit,
        IsolationLevel isolationLevel, CancellationToken token)
        => db.Database.CreateExecutionStrategy().ExecuteInTransactionAsync(
            (db, state, operation, waitForCommit, transactionId: new StrongBox<string?>()),
            operation: static async (args, token) =>
            {
                var result = await args.operation(args.state, token);

                args.transactionId.Value = await args.db.Database.SqlQuery<string?>(
                    $"""
                     SELECT pg_current_xact_id_if_assigned()::text AS "Value"
                     """).SingleAsync(token);

                return result;
            },
            verifySucceeded: static async (args, token) =>
            {
                if (args.transactionId.Value is not { } transactionId) return true;

                await args.waitForCommit(args.db, args.state, token);
                var status = await args.db.Database.SqlQuery<string?>(
                    $"""
                     SELECT pg_xact_status(CAST({transactionId} AS xid8)) AS "Value"
                     """).SingleAsync(token);

                return status switch
                {
                    "committed" => true,
                    "aborted" => false,
                    _ => throw new InvalidOperationException("The write transaction outcome is unknown.")
                };
            }, isolationLevel, token);
}