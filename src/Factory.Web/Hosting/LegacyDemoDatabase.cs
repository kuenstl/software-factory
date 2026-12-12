using System.Globalization;
using Factory.Connectors.Fakes;
using Microsoft.Data.Sqlite;

namespace Factory.Web.Hosting;

/// <summary>
/// A data folder that ran the demo before ADR-0064 holds the demo's tickets, runs and audit entries in
/// <c>&lt;DataDirectory&gt;/factory.db</c>, real mode's file (REQ-001 AC8, ADR-0072). Before real mode
/// opens that file, this moves it, with its context bundles, into <c>&lt;DataDirectory&gt;/demo</c>, so
/// real mode starts clean and nothing is deleted.
/// </summary>
public static class LegacyDemoDatabase
{
  /// <summary>The audit log's action when the file was moved.</summary>
  public const string AuditAction = "demo.data.moved";

  private const string Database = "factory.db";

  /// <summary>
  /// Moves <c>factory.db</c> (and its <c>-wal</c>, <c>-shm</c> files and <c>bundles/</c>) into
  /// <c>demo/</c> when it holds the demo's seeded tickets. Answers the database's new path, or null
  /// when nothing was moved.
  /// </summary>
  public static string? MoveAside(string dataDirectory)
  {
    var database = Path.Combine(dataDirectory, Database);
    if (!File.Exists(database) || !HoldsTheDemo(database))
    {
      return null;
    }

    var demo = Path.Combine(dataDirectory, "demo");
    Directory.CreateDirectory(demo);
    // A demo started after ADR-0064 may have its own database already: keep both.
    var suffix = File.Exists(Path.Combine(demo, Database)) ? $".before-{DateTime.UtcNow:yyyyMMddHHmmss}" : "";
    var target = Path.Combine(demo, $"factory{suffix}.db");
    foreach (var extra in new[] { "-wal", "-shm" })
    {
      if (File.Exists(database + extra))
      {
        File.Move(database + extra, target + extra);
      }
    }

    File.Move(database, target);
    // Bundles are named by run number, which real mode's new database counts from 1 again.
    var bundles = Path.Combine(dataDirectory, "bundles");
    if (Directory.Exists(bundles))
    {
      Directory.Move(bundles, Path.Combine(demo, $"bundles{suffix}"));
    }

    return target;
  }

  /// <summary>
  /// Whether every demo ticket (<see cref="DemoData.Issues"/>) is in the file with the demo's summary:
  /// a real project only by chance called <c>ACME</c> does not match.
  /// </summary>
  public static bool HoldsTheDemo(string database)
  {
    var tickets = new Dictionary<string, string>(StringComparer.Ordinal);
    using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
    {
      connection.Open();
      using var exists = connection.CreateCommand();
      exists.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'Tickets'";
      if (Convert.ToInt64(exists.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
      {
        return false;
      }

      using var command = connection.CreateCommand();
      command.CommandText = "SELECT Key, Summary FROM Tickets";
      using var reader = command.ExecuteReader();
      while (reader.Read())
      {
        tickets[reader.GetString(0)] = reader.GetString(1);
      }
    }

    return DemoData.Issues.All(i => tickets.TryGetValue(i.Key, out var summary) && summary == i.Summary);
  }
}

/// <summary>Where <see cref="LegacyDemoDatabase.MoveAside"/> put the demo's old database at this start, or null.</summary>
public sealed record LegacyDemoMove(string? MovedTo);
