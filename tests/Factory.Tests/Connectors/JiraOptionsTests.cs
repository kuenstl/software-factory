using Factory.Connectors.Jira;

namespace Factory.Tests.Connectors;

/// <summary>REQ-jby9 AC2–AC4, AC7: the Jira settings of a customised project and the check of its create metadata.</summary>
public sealed class JiraOptionsTests
{
  [Fact]
  public void FeatureTypes_WhenNoListIsGiven_ShouldBeTheOneFeatureIssueType()
  {
    Assert.Equal(["Improvement"], new JiraOptions { FeatureIssueType = "Improvement" }.FeatureTypes());
  }

  [Fact]
  public void FeatureTypes_WhenAListIsGiven_ShouldKeepItsOrderWithoutBlanksOrRepeats()
  {
    Assert.Equal(["Story", "Bug"], new JiraOptions { FeatureIssueTypes = [" Story", "", "Bug", "story"] }.FeatureTypes());
  }

  [Fact]
  public void Problems_WhenEverythingIsValid_ShouldBeEmpty()
  {
    var options = new JiraOptions { Jql = "statusCategory != Done", FeatureFields = { ["components"] = """[{"name":"Backend"}]""", ["customfield_10106"] = "3" }, SubTaskFields = { ["labels"] = """["factory"]""" } };

    Assert.Empty(options.Problems());
  }

  [Fact]
  public void Problems_WhenTheJqlOrders_ShouldNameTheKey()
  {
    Assert.Equal(["Factory:Jira:Jql must not have an ORDER BY: the sync orders by key"], new JiraOptions { Jql = "status = Open order  by created" }.Problems());
  }

  [Fact]
  public void Problems_WhenAFieldValueIsNotJson_ShouldNameTheKey()
  {
    var problem = Assert.Single(new JiraOptions { FeatureFields = { ["customfield_10300"] = "Thermostat" } }.Problems());

    Assert.StartsWith("Factory:Jira:FeatureFields:customfield_10300 must be a JSON value", problem);
  }

  [Theory]
  [InlineData("summary")]
  [InlineData("Parent")]
  [InlineData("issuetype")]
  public void Problems_WhenAFieldIsOneTheFactorySets_ShouldRefuseIt(string field)
  {
    Assert.Equal([$"Factory:Jira:SubTaskFields:{field} is set by the factory itself"], new JiraOptions { SubTaskFields = { [field] = "\"x\"" } }.Problems());
  }

  private static JiraProjectCheck.FieldMeta Field(string id, bool required = false, bool hasDefault = false) => new(id, id, required, hasDefault);

  private static readonly JiraProjectCheck.IssueTypeMeta SubTask = new("Sub-task", true, [Field("summary", true), Field("description"), Field("parent", true)]);

  [Fact]
  public void Problems_WhenTheSubTaskTypeIsNoSubTaskType_ShouldSayWhichTypesAre()
  {
    var types = new[] { new JiraProjectCheck.IssueTypeMeta("Story", false, [Field("summary"), Field("description")]), new JiraProjectCheck.IssueTypeMeta("Unteraufgabe", true, []) };

    var problems = JiraProjectCheck.Problems(new JiraOptions { SubTaskIssueType = "Story" }, types);

    Assert.Contains("issue type 'Story' (SubTaskIssueType) is not a sub-task type; its sub-task types are 'Unteraufgabe'", problems);
  }

  [Fact]
  public void Problems_WhenAFeatureTypeIsMissingOrASubTaskType_ShouldNameIt()
  {
    var types = new[] { new JiraProjectCheck.IssueTypeMeta("Story", false, [Field("summary"), Field("description")]), SubTask };

    var problems = JiraProjectCheck.Problems(new JiraOptions { FeatureIssueTypes = ["Story", "Feature", "Sub-task"] }, types);

    Assert.Equal(
      ["issue type 'Feature' (FeatureIssueTypes) does not exist in the project; its issue types are 'Story'", "issue type 'Sub-task' is a sub-task type and cannot be a new feature"],
      problems);
  }

  [Fact]
  public void Problems_WhenAnEpicNeedsAnEpicNameThatIsNotOnItsScreen_ShouldNameTheField()
  {
    var types = new[] { new JiraProjectCheck.IssueTypeMeta("Epic", false, [Field("summary", true), Field("description"), Field("customfield_10104", true)]), SubTask };

    var problems = JiraProjectCheck.Problems(new JiraOptions { FeatureIssueType = "Epic" }, types);

    Assert.Equal(["'Epic': required field 'customfield_10104' (customfield_10104) has no default; give it a value in Factory:Jira:FeatureFields:customfield_10104"], problems);
    Assert.Empty(JiraProjectCheck.Problems(new JiraOptions { FeatureIssueType = "Epic", EpicNameField = "customfield_10104" }, types));
  }

  [Fact]
  public void Problems_WhenConfiguredFieldsAreNotOnTheCreateScreen_ShouldNameEach()
  {
    var types = new[] { new JiraProjectCheck.IssueTypeMeta("Story", false, [Field("summary", true)]), SubTask };
    var options = new JiraOptions { AcceptanceCriteriaField = "customfield_10200", EpicLinkField = "customfield_10101" };

    Assert.Equal(
      ["'Story': field description is not on the create screen, so Jira refuses it", "'Story': field customfield_10200 is not on the create screen, so Jira refuses it", "'Story': field customfield_10101 (EpicLinkField) is not on the create screen, so Jira refuses it"],
      JiraProjectCheck.Problems(options, types));
  }
}
