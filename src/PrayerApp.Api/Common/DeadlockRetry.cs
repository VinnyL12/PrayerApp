using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PrayerApp.Api.Data;

namespace PrayerApp.Api.Common;

/// <summary>
/// Reruns a short transaction when SQL Server picks it as a deadlock victim (error 1205).
/// Careful statement ordering makes deadlocks rare, but under heavy concurrency SQL Server
/// can still choose one, and its own advice is "Rerun the transaction". The victim's
/// transaction is rolled back in full first, so running it again is safe.
/// </summary>
public static class DeadlockRetry
{
    private const int DeadlockVictim = 1205;
    private const int MaxAttempts = 3;

    public static async Task<T> RunAsync<T>(AppDbContext db, Func<Task<T>> work, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await work();
            }
            catch (Exception ex) when (attempt < MaxAttempts && IsDeadlock(ex))
            {
                // Forget anything the failed attempt tracked, then back off briefly (with
                // jitter) so the two transactions don't collide again in lockstep.
                db.ChangeTracker.Clear();
                await Task.Delay(Random.Shared.Next(10, 40) * attempt, ct);
            }
        }
    }

    // EF wraps the SqlException (in an InvalidOperationException from its execution
    // strategy, or a DbUpdateException), so look down the whole chain.
    private static bool IsDeadlock(Exception? ex)
    {
        for (; ex is not null; ex = ex.InnerException)
        {
            if (ex is SqlException { Number: DeadlockVictim })
            {
                return true;
            }
        }

        return false;
    }
}
