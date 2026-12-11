using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Factory.Core.Domain;
using Factory.Core.Ports;

namespace Factory.Core.Refinement;

/// <summary>
/// The rules for extra context of a refinement (REQ-037 AC1, AC2, AC5, AC6). Pure: reading the
/// issues and saving are the caller's job.
/// </summary>
public static partial class RefinementContext
{
  /// <summary>At most this many items per refinement.</summary>
  public const int MaxItems = 10;

  /// <summary>A file may hold at most this many characters; an issue's snapshot is cut here.</summary>
  public const int MaxCharacters = 100_000;

  private const int MaxFileName = 200;

  /// <summary>How an item is named in the chat, the audit log and the spec, e.g. <c>Jira ACME-103</c>.</summary>
  public static string Label(ContextItem item) => $"{KindName(item.Kind)} {item.Reference}";

  public static string KindName(ContextKind kind) => kind switch
  {
    ContextKind.File => "File",
    ContextKind.JiraIssue => "Jira",
    ContextKind.GitHubIssue => "GitHub",
    _ => kind.ToString(),
  };

  /// <summary>Adds <paramref name="item"/>, or refuses it with the reason.</summary>
  public static ReplyOutcome Add(Domain.Refinement refinement, ContextItem item)
  {
    if (refinement.State == RefinementState.Approved)
    {
      return ReplyOutcome.Refused("An approved refinement is read-only.");
    }

    if (refinement.Context.Count >= MaxItems)
    {
      return ReplyOutcome.Refused($"A refinement holds at most {MaxItems} items of context; remove one first.");
    }

    if (item.Kind == ContextKind.JiraIssue && item.Reference == refinement.TicketKey)
    {
      return ReplyOutcome.Refused($"{item.Reference} is the ticket being refined; the agent reads it already.");
    }

    if (refinement.Context.Any(c => c.Kind == item.Kind && string.Equals(c.Reference, item.Reference, StringComparison.OrdinalIgnoreCase)))
    {
      return ReplyOutcome.Refused($"{Label(item)} is already in the context.");
    }

    // A new list, so EF Core sees the JSON column change.
    refinement.Context = [.. refinement.Context, item];
    return ReplyOutcome.Ok;
  }

  /// <summary>Removes the item with this kind and reference; <c>false</c> when there is none.</summary>
  /// <exception cref="InvalidOperationException">The refinement is approved.</exception>
  public static bool Remove(Domain.Refinement refinement, ContextKind kind, string reference)
  {
    if (refinement.State == RefinementState.Approved)
    {
      throw new InvalidOperationException("An approved refinement is read-only");
    }

    var kept = refinement.Context.Where(c => !(c.Kind == kind && string.Equals(c.Reference, reference, StringComparison.OrdinalIgnoreCase))).ToList();
    if (kept.Count == refinement.Context.Count)
    {
      return false;
    }

    refinement.Context = kept;
    return true;
  }

  /// <summary>A text file from the user's computer, or the reason it is refused (REQ-037 AC5).</summary>
  public static (ContextItem? Item, string? Problem) File(string name, string content, string user, DateTimeOffset now)
  {
    var fileName = FileName(name);
    if (fileName is null)
    {
      return (null, "Give the file a name of at most 200 characters.");
    }

    if (content.Contains('\0'))
    {
      return (null, $"{fileName} is not a text file; add text files only (Markdown, plain text, code).");
    }

    if (content.Length > MaxCharacters)
    {
      return (null, $"{fileName} has more than {MaxCharacters.ToString("N0", CultureInfo.InvariantCulture)} characters; add the part that matters.");
    }

    if (content.Trim().Length == 0)
    {
      return (null, $"{fileName} is empty.");
    }

    return (new ContextItem { Kind = ContextKind.File, Reference = fileName, Title = fileName, Content = content, AddedBy = user, AddedAt = now }, null);
  }

  /// <summary>
  /// The text read from a PDF or Word file (REQ-037 AC11), cut at <see cref="MaxCharacters"/> like an
  /// issue's snapshot; or the reason it is refused.
  /// </summary>
  public static (ContextItem? Item, string? Problem) Document(string name, string text, string user, DateTimeOffset now)
  {
    var fileName = FileName(name);
    if (fileName is null)
    {
      return (null, "Give the file a name of at most 200 characters.");
    }

    // Text a parser found in a binary file may still carry NUL characters; they mean nothing to the agent.
    var clean = text.Replace("\0", "");
    return clean.Trim().Length == 0
      ? (null, $"{fileName} has no text the factory can read.")
      : (Snapshot(ContextKind.File, fileName, fileName, clean, user, now), null);
  }

  /// <summary>The file name without a path, or <c>null</c> when it is empty, too long or has control characters.</summary>
  private static string? FileName(string name)
  {
    var fileName = Path.GetFileName(name.Replace('\\', '/')).Trim();
    return fileName.Length == 0 || fileName.Length > MaxFileName || fileName.Any(char.IsControl) ? null : fileName;
  }

  /// <summary>A snapshot of a Jira issue: summary, description, acceptance criteria and comments.</summary>
  public static ContextItem Jira(Issue issue, string user, DateTimeOffset now)
  {
    var text = new StringBuilder();
    text.Append(issue.Key).Append(" (").Append(issue.IssueType).Append(", ").Append(issue.Status).Append("): ").Append(issue.Summary).Append("\n\n");
    text.Append(issue.Description.Trim()).Append('\n');
    if (issue.AcceptanceCriteria.Count > 0)
    {
      text.Append("\nAcceptance criteria:\n");
      foreach (var criterion in issue.AcceptanceCriteria)
      {
        text.Append("- ").Append(criterion).Append('\n');
      }
    }

    AppendComments(text, issue.Comments);
    return Snapshot(ContextKind.JiraIssue, issue.Key, issue.Summary, text.ToString(), user, now);
  }

  /// <summary>A snapshot of a GitHub issue: title, body and comments.</summary>
  public static ContextItem GitHub(GitHubIssue issue, string user, DateTimeOffset now)
  {
    var reference = GitHubReference(issue.Repository, issue.Number);
    var text = new StringBuilder();
    text.Append(reference).Append(" (").Append(issue.State).Append("): ").Append(issue.Title).Append("\n\n");
    text.Append(issue.Body.Trim()).Append('\n');
    AppendComments(text, issue.Comments);
    return Snapshot(ContextKind.GitHubIssue, reference, issue.Title, text.ToString(), user, now);
  }

  /// <summary>Whether <paramref name="key"/> looks like a Jira issue key, e.g. <c>ACME-103</c>.</summary>
  public static bool IsJiraKey(string key) => JiraKey().IsMatch(key);

  /// <summary>
  /// Reads <c>owner/repo#123</c>, <c>#123</c> (in <paramref name="defaultRepository"/>) or
  /// <c>https://host/owner/repo/issues/123</c> (REQ-037 AC1).
  /// </summary>
  public static bool TryParseGitHub(string text, RepositoryRef? defaultRepository, out RepositoryRef repository, out int number)
  {
    repository = new RepositoryRef("", "");
    number = 0;
    var value = text.Trim();
    var match = GitHubUrl().Match(value);
    if (!match.Success)
    {
      match = GitHubShort().Match(value);
    }

    if (!match.Success || !int.TryParse(match.Groups["number"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out number) || number <= 0)
    {
      return false;
    }

    if (match.Groups["owner"].Success)
    {
      repository = new RepositoryRef(match.Groups["owner"].Value, match.Groups["repo"].Value);
      return true;
    }

    if (defaultRepository is null || defaultRepository.ProjectKey.Length == 0 || defaultRepository.Slug.Length == 0)
    {
      return false;
    }

    repository = defaultRepository;
    return true;
  }

  /// <summary>At most this many issues are taken from one text (REQ-037 AC12).</summary>
  public const int MaxMentions = 5;

  /// <summary>
  /// The issues <paramref name="text"/> names, in order and without repeats (REQ-037 AC12): Jira keys
  /// in upper case such as <c>ACME-103</c>, GitHub issues as <c>owner/repo#12</c> and issue addresses.
  /// A bare <c>#12</c> is left out: in prose it is too often something else.
  /// </summary>
  public static IReadOnlyList<(ContextKind Kind, string Reference)> Mentions(string text)
  {
    var found = new List<(int At, ContextKind Kind, string Reference)>();
    foreach (Match match in MentionedGitHub().Matches(text))
    {
      found.Add((match.Index, ContextKind.GitHubIssue, match.Value.TrimEnd('.', ',', ';', ':', ')', '!', '?')));
    }

    foreach (Match match in MentionedJira().Matches(text))
    {
      // A key inside a GitHub address or reference is part of it, not an issue of its own.
      if (!found.Any(f => match.Index >= f.At && match.Index < f.At + f.Reference.Length))
      {
        found.Add((match.Index, ContextKind.JiraIssue, match.Value));
      }
    }

    return found
      .OrderBy(f => f.At)
      .Select(f => (f.Kind, f.Reference))
      .DistinctBy(f => (f.Kind, f.Reference.ToUpperInvariant()))
      .Take(MaxMentions)
      .ToList();
  }

  /// <summary><c>owner/repo#123</c>.</summary>
  public static string GitHubReference(RepositoryRef repository, int number) => $"{repository.ProjectKey}/{repository.Slug}#{number}";

  private static void AppendComments(StringBuilder text, IReadOnlyList<IssueComment> comments)
  {
    if (comments.Count == 0)
    {
      return;
    }

    text.Append("\nComments:\n");
    foreach (var comment in comments)
    {
      text.Append("\n").Append(comment.Author).Append(", ").Append(comment.Created.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(":\n");
      text.Append(comment.Body.Trim()).Append('\n');
    }
  }

  private static ContextItem Snapshot(ContextKind kind, string reference, string title, string content, string user, DateTimeOffset now)
  {
    var truncated = content.Length > MaxCharacters;
    return new ContextItem
    {
      Kind = kind,
      Reference = reference,
      Title = title,
      Content = truncated ? content[..MaxCharacters] + $"\n[cut at {MaxCharacters} characters]\n" : content,
      Truncated = truncated,
      AddedBy = user,
      AddedAt = now,
    };
  }

  [GeneratedRegex("^[A-Z][A-Z0-9_]*-[1-9][0-9]*$")]
  private static partial Regex JiraKey();

  // A Jira key standing on its own in prose: not part of a longer word, a path or an address.
  [GeneratedRegex(@"(?<![\w/.#-])[A-Z][A-Z0-9_]*-[1-9][0-9]*(?![\w/-])")]
  private static partial Regex MentionedJira();

  [GeneratedRegex(@"https://[^/\s]+/(?:api/v3/repos/)?[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+/(?:issues|pull)/[0-9]{1,9}\S*|(?<![\w/.-])[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+#[0-9]{1,9}\b")]
  private static partial Regex MentionedGitHub();

  // GitHub owner and repository names: letters, digits, '-', '_' and '.'.
  [GeneratedRegex(@"^https://[^/\s]+/(?:api/v3/repos/)?(?<owner>[A-Za-z0-9_.-]+)/(?<repo>[A-Za-z0-9_.-]+)/(?:issues|pull)/(?<number>[0-9]{1,9})/?(?:[?#].*)?$")]
  private static partial Regex GitHubUrl();

  [GeneratedRegex(@"^(?:(?<owner>[A-Za-z0-9_.-]+)/(?<repo>[A-Za-z0-9_.-]+))?#(?<number>[0-9]{1,9})$")]
  private static partial Regex GitHubShort();
}
