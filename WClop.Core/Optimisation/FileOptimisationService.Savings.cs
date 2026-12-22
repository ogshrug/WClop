using Microsoft.Data.Sqlite;
using WClop.Core.Logging;
using WClop.Core.Storage;

namespace WClop.Core.Optimisation;

/// <summary>
/// The running total of space saved. Kept per original (its backup is named after its content), so redoing a result
/// at another level replaces what it counted for rather than counting it twice, and restoring takes it off again.
/// It's only a statistic: failing to record it never affects the result.
/// </summary>
public sealed partial class FileOptimisationService
{
    public void RecordSaving(FileOptimisationResult result)
    {
        try
        {
            _database.SetSaving(SavingKey(result.BackupPath), result.OldSize, result.NewSize);
        }
        catch (SqliteException e)
        {
            Log.Warn("Couldn't record the space saved: " + e.Message);
        }
    }

    public void ForgetSaving(FileOptimisationResult result)
    {
        try
        {
            _database.RemoveSaving(SavingKey(result.BackupPath));
        }
        catch (SqliteException e)
        {
            Log.Warn("Couldn't update the space saved: " + e.Message);
        }
    }

    public SavingsTotal TotalSavings()
    {
        try
        {
            return _database.TotalSavings();
        }
        catch (SqliteException e)
        {
            Log.Warn("Couldn't read the space saved: " + e.Message);
            return new SavingsTotal(0, 0);
        }
    }

    private static string SavingKey(string backupPath) => Path.GetFileNameWithoutExtension(backupPath);
}
