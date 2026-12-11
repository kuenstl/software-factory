using System.Globalization;
using System.Text;

namespace Factory.Connectors.GitHub;

/// <summary>
/// Ticket keys of GitHub issues (REQ-039, ADR-0053): issue <c>#42</c> of the repository is <c>flow-42</c>, where
/// <c>flow</c> is <see cref="GitHubOptions.IssueKeyPrefix"/> or else the repository's name, in lower case with
/// every character outside <c>a-z</c>, <c>0-9</c> and <c>-</c> made a <c>-</c>.
/// </summary>
public static class GitHubIssueKeys
{
  /// <summary>The key prefix: the configured one, else the repository name; normalised.</summary>
  /// <exception cref="InvalidOperationException">The prefix is empty or does not start with a letter once normalised.</exception>
  public static string Prefix(GitHubOptions options, string repositoryName)
  {
    var source = string.IsNullOrWhiteSpace(options.IssueKeyPrefix) ? repositoryName : options.IssueKeyPrefix;
    var prefix = Normalise(source);
    if (prefix.Length == 0 || !char.IsAsciiLetterLower(prefix[0]))
    {
      throw new InvalidOperationException(
        $"Factory:GitHub:IssueKeyPrefix must start with a letter (is '{prefix}', from '{source}'); set it to a board or team name such as 'flow'");
    }

    return prefix;
  }

  /// <summary>Lower case; runs of characters outside <c>a-z0-9</c> become one <c>-</c>; no <c>-</c> at either end.</summary>
  public static string Normalise(string text)
  {
    var result = new StringBuilder(text.Length);
    foreach (var c in text.Trim().ToLowerInvariant())
    {
      if (char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c))
      {
        result.Append(c);
      }
      else if (result.Length > 0 && result[^1] != '-')
      {
        result.Append('-');
      }
    }

    return result.ToString().TrimEnd('-');
  }

  public static string Key(string prefix, int number) => $"{prefix}-{number.ToString(CultureInfo.InvariantCulture)}";

  /// <summary>The issue number of <paramref name="key"/>, when it is <c>&lt;prefix&gt;-&lt;number&gt;</c> (case ignored).</summary>
  public static bool TryNumber(string prefix, string key, out int number)
  {
    number = 0;
    var start = prefix + "-";
    return key.StartsWith(start, StringComparison.OrdinalIgnoreCase)
      && key.Length > start.Length
      && key[start.Length] != '0'
      && key[start.Length..].All(char.IsAsciiDigit)
      && int.TryParse(key[start.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out number);
  }
}
