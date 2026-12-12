namespace Factory.Connectors.Jira;

/// <summary>
/// Whether a Jira project takes the issues the factory creates, from its create metadata (REQ-jby9 AC7,
/// ADR-gcr8): the issue types exist and are or are not sub-task types, every required field without a
/// default is filled, and every field the factory sets is on the create screen.
/// </summary>
public static class JiraProjectCheck
{
  /// <summary>One issue type of the project's create metadata, with its fields when the factory creates it.</summary>
  public sealed record IssueTypeMeta(string Name, bool Subtask, IReadOnlyList<FieldMeta> Fields);

  /// <summary>A field on an issue type's create screen.</summary>
  public sealed record FieldMeta(string Id, string Name, bool Required, bool HasDefaultValue);

  // UNVERIFIED: Jira sets the reporter to the signed-in user when a create leaves it out, though createmeta
  // can list it as required without a default.
  private static readonly string[] JiraFills = ["project", "issuetype", "reporter"];

  /// <summary>The issue types the factory creates: the feature types, then the sub-task type.</summary>
  public static IReadOnlyList<string> CreatedTypes(JiraOptions options) =>
    [.. options.FeatureTypes(), .. options.FeatureTypes().Contains(options.SubTaskIssueType, StringComparer.OrdinalIgnoreCase) ? [] : new[] { options.SubTaskIssueType }];

  /// <summary>Every problem, in plain words naming the type, the field and the setting to change; empty when the project fits.</summary>
  public static IReadOnlyList<string> Problems(JiraOptions options, IReadOnlyList<IssueTypeMeta> types)
  {
    var problems = new List<string>();
    foreach (var name in options.FeatureTypes())
    {
      if (Find(types, name) is not { } type)
      {
        problems.Add($"issue type '{name}' (FeatureIssueType{(options.FeatureIssueTypes.Count > 0 ? "s" : "")}) does not exist in the project{Known(types, subtask: false)}");
      }
      else if (type.Subtask)
      {
        problems.Add($"issue type '{name}' is a sub-task type and cannot be a new feature");
      }
      else
      {
        problems.AddRange(FieldProblems(type, FeatureFieldsOf(options, type.Name), "FeatureFields"));
        var epic = string.Equals(type.Name, options.EpicIssueType, StringComparison.OrdinalIgnoreCase);
        if (!epic && !string.IsNullOrWhiteSpace(options.EpicLinkField) && !type.Fields.Any(f => string.Equals(f.Id, options.EpicLinkField, StringComparison.OrdinalIgnoreCase)))
        {
          problems.Add($"'{type.Name}': field {options.EpicLinkField} (EpicLinkField) is not on the create screen, so Jira refuses it");
        }
      }
    }

    if (Find(types, options.SubTaskIssueType) is not { } subTask)
    {
      problems.Add($"issue type '{options.SubTaskIssueType}' (SubTaskIssueType) does not exist in the project{Known(types, subtask: true)}");
    }
    else if (!subTask.Subtask)
    {
      problems.Add($"issue type '{subTask.Name}' (SubTaskIssueType) is not a sub-task type{Known(types, subtask: true)}");
    }
    else
    {
      problems.AddRange(FieldProblems(subTask, ["summary", "description", .. options.SubTaskFields.Keys], "SubTaskFields", ["parent"]));
    }

    return problems;
  }

  // The fields every new feature of this type is created with. The Epic Link is set only when the context holds
  // an epic, so it is checked on the screen above but fills no required field.
  private static List<string> FeatureFieldsOf(JiraOptions options, string type)
  {
    var fields = new List<string> { "summary", "description" };
    fields.AddRange(options.FeatureFields.Keys);
    if (!string.IsNullOrWhiteSpace(options.AcceptanceCriteriaField))
    {
      fields.Add(options.AcceptanceCriteriaField);
    }

    var epic = string.Equals(type, options.EpicIssueType, StringComparison.OrdinalIgnoreCase);
    if (epic && !string.IsNullOrWhiteSpace(options.EpicNameField))
    {
      fields.Add(options.EpicNameField);
    }

    return fields;
  }

  private static IEnumerable<string> FieldProblems(IssueTypeMeta type, IReadOnlyList<string> sent, string setting, IReadOnlyList<string>? notOnScreen = null)
  {
    var onScreen = type.Fields.Select(f => f.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
    foreach (var id in sent.Distinct(StringComparer.OrdinalIgnoreCase).Where(id => !onScreen.Contains(id)))
    {
      yield return $"'{type.Name}': field {id} is not on the create screen, so Jira refuses it";
    }

    var filled = sent.Concat(JiraFills).Concat(notOnScreen ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
    foreach (var field in type.Fields.Where(f => f.Required && !f.HasDefaultValue && !filled.Contains(f.Id)))
    {
      yield return $"'{type.Name}': required field '{field.Name}' ({field.Id}) has no default; give it a value in {JiraOptions.Section}:{setting}:{field.Id}";
    }
  }

  private static IssueTypeMeta? Find(IReadOnlyList<IssueTypeMeta> types, string name) =>
    types.FirstOrDefault(t => string.Equals(t.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

  private static string Known(IReadOnlyList<IssueTypeMeta> types, bool subtask)
  {
    var names = types.Where(t => t.Subtask == subtask).Select(t => $"'{t.Name}'").ToList();
    return names.Count == 0 ? "" : $"; its {(subtask ? "sub-task" : "issue")} types are {string.Join(", ", names)}";
  }
}
