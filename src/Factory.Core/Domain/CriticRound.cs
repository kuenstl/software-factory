namespace Factory.Core.Domain;

/// <summary>One critic round of a run before its pull request (REQ-mj26 AC8); round 0 is the critics' first review.</summary>
public class CriticRound
{
  public int Round { get; set; }

  /// <summary>The findings both critic passes agreed on.</summary>
  public int Kept { get; set; }

  /// <summary>The findings sent to the next fix round.</summary>
  public int SentToFix { get; set; }

  /// <summary>What happened, e.g. "reviewed", "fixed", "changed nothing" or "discarded: the tests failed".</summary>
  public string Outcome { get; set; } = "";

  /// <summary>The open questions of the round's agent, one per line, e.g. why it left a finding unchanged: untrusted text.</summary>
  public string AgentNotes { get; set; } = "";
}

/// <summary>
/// Something of a run that a person must decide (REQ-mj26 AC3, AC5 to AC7): a finding with its file, line and
/// category, or, with an empty <see cref="FilePath"/>, the run as a whole.
/// </summary>
public class Escalation
{
  /// <summary>The finding's file; empty for an escalation of the run.</summary>
  public string FilePath { get; set; } = "";

  public int Line { get; set; }

  public string Category { get; set; } = "";

  /// <summary>The finding's reason, as the critics wrote it: untrusted text.</summary>
  public string Finding { get; set; } = "";

  /// <summary>Why a person must decide it.</summary>
  public string Why { get; set; } = "";
}
