namespace Factory.Core.Runs;

/// <summary>Why another run holds files back (REQ-bzw6 AC1–AC3).</summary>
public enum LaneHold
{
  /// <summary>It is running.</summary>
  Running,

  /// <summary>Its factory pull request is open.</summary>
  OpenPullRequest,

  /// <summary>It was planned earlier and waits itself.</summary>
  PlannedBefore,
}

/// <summary>A run that holds the files of its approved plan.</summary>
/// <param name="PullRequestId">The open pull request, for <see cref="LaneHold.OpenPullRequest"/>.</param>
public sealed record LaneHolder(int RunId, string TicketKey, IReadOnlyCollection<string> Files, LaneHold Hold, int? PullRequestId = null);

/// <summary>Why a planned run waits: the run it waits for and one file both plans name.</summary>
public sealed record LaneWait(LaneHolder Holder, string File)
{
  /// <summary>The sentence on the run's page (REQ-bzw6 AC6).</summary>
  public string Reason => Holder.Hold switch
  {
    LaneHold.Running => $"Waits for run {Holder.RunId} ({Holder.TicketKey}) while it runs: both plans change {File}.",
    LaneHold.OpenPullRequest => $"Waits for run {Holder.RunId} ({Holder.TicketKey}) until its pull request #{Holder.PullRequestId} is merged or declined: both plans change {File}.",
    _ => $"Waits for run {Holder.RunId} ({Holder.TicketKey}), planned before it: both plans change {File}.",
  };
}

/// <summary>
/// Keeps runs whose approved plans change the same files apart (REQ-bzw6, ADR-c4wf): a run waits for another
/// ticket's run that holds one of its files. Pure code, decided again at every scheduler tick.
/// </summary>
public static class FileLanes
{
  /// <summary>A path as plans are compared: <c>/</c> as separator, no leading <c>./</c> (REQ-bzw6 business rules).</summary>
  public static string Normalize(string path)
  {
    var normal = path.Trim().Replace('\\', '/');
    while (normal.StartsWith("./", StringComparison.Ordinal))
    {
      normal = normal[2..];
    }

    return normal;
  }

  /// <summary>The files of a plan's tasks, each once, normalized.</summary>
  public static IReadOnlyCollection<string> FilesOf(IEnumerable<string> files) =>
    files.Select(Normalize).Where(f => f.Length > 0).ToHashSet(StringComparer.Ordinal);

  /// <summary>
  /// The first holder of another ticket that shares a file with <paramref name="files"/>, or <c>null</c> when the run
  /// may start (REQ-bzw6 AC1–AC5). Holders are tried in the order given.
  /// </summary>
  public static LaneWait? WaitsFor(string ticketKey, IReadOnlyCollection<string> files, IEnumerable<LaneHolder> holders)
  {
    if (files.Count == 0)
    {
      return null;
    }

    foreach (var holder in holders.Where(h => h.TicketKey != ticketKey))
    {
      var shared = files.Where(holder.Files.Contains).Order(StringComparer.Ordinal).FirstOrDefault();
      if (shared is not null)
      {
        return new LaneWait(holder, shared);
      }
    }

    return null;
  }
}
