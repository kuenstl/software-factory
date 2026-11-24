using Bunit;
using Factory.Core.Ports;
using Factory.Tests.Support;
using Factory.Web.Components.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Factory.Tests.Web.Pages;

/// <summary>REQ-002: the refinement chat page drives the conversation, the draft and the approval.</summary>
public sealed class RefinementChatPageTests : IDisposable
{
  private readonly PageHarness _page = new();

  public void Dispose() => _page.Dispose();

  private IRenderedComponent<RefinementChat> Open(string key)
  {
    var chat = _page.Bunit.Render<RefinementChat>(p => p.Add(c => c.Key, key));
    chat.WaitForAssertion(() => Assert.DoesNotContain("Loading…", chat.Markup));
    return chat;
  }

  private static Task Click(IRenderedComponent<RefinementChat> chat, string selector) => chat.Find(selector).ClickAsync(new MouseEventArgs());

  private static Task Send(IRenderedComponent<RefinementChat> chat) => chat.Find("form.composer").SubmitAsync(EventArgs.Empty);

  private static Task Change(IRenderedComponent<RefinementChat> chat, string selector, string value) =>
    chat.Find(selector).ChangeAsync(new ChangeEventArgs { Value = value });

  private static async Task AcceptUntilDraft(IRenderedComponent<RefinementChat> chat)
  {
    for (var i = 0; i < 30 && chat.FindAll("#send").Count > 0; i++)
    {
      await Send(chat);
    }

    Assert.Empty(chat.FindAll("#send"));
  }

  [Fact]
  public void Open_WhenTheTicketIsNotSynced_ShouldSaySo()
  {
    var chat = Open("NOPE-1");

    Assert.Contains("Ticket NOPE-1 is not synced from Jira.", chat.Markup);
  }

  [Fact]
  public async Task Start_WhenClicked_ShouldShowTheAgentsFirstQuestionAndItsProposal()
  {
    var chat = Open("ACME-101");

    await Click(chat, "#start");

    Assert.NotEmpty(chat.FindAll("li.message.agent"));
    Assert.False(string.IsNullOrWhiteSpace(chat.Find("#answer").GetAttribute("value") ?? chat.Find("#answer").TextContent));
  }

  [Fact]
  public async Task Send_WhenEveryProposalIsAccepted_ShouldShowTheDraftWithTheDefinitionOfReady()
  {
    var chat = Open("ACME-101");
    await Click(chat, "#start");

    await AcceptUntilDraft(chat);

    Assert.Contains("Draft", chat.Find("#draft-heading").TextContent);
    Assert.All(chat.FindAll("#ready li"), li => Assert.Contains("filled", li.ClassName));
    Assert.Equal(2, chat.FindAll("fieldset input").Count);
  }

  [Fact]
  public async Task Send_WhenAnExampleLacksGivenWhenThen_ShouldShowTheProblem()
  {
    var chat = Open("ACME-102");
    await Click(chat, "#start");
    for (var i = 0; i < 10 && !chat.Find("label[for=answer]").TextContent.Contains('“'); i++)
    {
      await Send(chat);
    }

    for (var i = 0; i < 10 && chat.FindAll("p.field-problem").Count == 0; i++)
    {
      await chat.Find("#answer").InputAsync(new ChangeEventArgs { Value = "it should reject 40 degrees" });
      await Send(chat);
    }

    Assert.Contains("Given", chat.Find("p.field-problem").TextContent);
  }

  [Fact]
  public async Task StartOver_WhenClickedDuringTheChat_ShouldBeginAgainAtTheFirstStep()
  {
    var chat = Open("ACME-101");
    await Click(chat, "#start");
    await Send(chat);

    await Click(chat, "button.quiet");

    Assert.Equal("step", chat.Find("ol.steps li[aria-current]").GetAttribute("aria-current"));
    Assert.Contains("Idea", chat.Find("ol.steps li[aria-current]").TextContent);
  }

  [Fact]
  public async Task Save_WhenTheSpecIsEdited_ShouldKeepTheEdit()
  {
    var chat = Open("ACME-101");
    await Click(chat, "#start");
    await AcceptUntilDraft(chat);

    await Change(chat, "#spec", "# Spec: edited");
    await Change(chat, "#subtask-0", "First sub-task, renamed");
    await Click(chat, "#save");

    var reopened = Open("ACME-101");
    Assert.Contains("# Spec: edited", reopened.Find("#spec").GetAttribute("value") ?? reopened.Find("#spec").TextContent);
    Assert.Equal("First sub-task, renamed", reopened.Find("#subtask-0").GetAttribute("value"));
  }

  [Fact]
  public async Task Approve_WhenReady_ShouldWriteToJiraAndShowTheApprovedSpec()
  {
    var chat = Open("ACME-101");
    await Click(chat, "#start");
    await AcceptUntilDraft(chat);

    await Click(chat, "#approve");

    Assert.Contains("Approved spec", chat.Find("#draft-heading").TextContent);
    Assert.Contains("Approved by demo.developer", chat.Markup);
    var issue = await _page.Service<IIssueTracker>().GetIssueAsync("ACME-101");
    Assert.Contains(issue!.Comments, c => c.Body.Contains("# Spec: ACME-101"));
  }

  [Fact]
  public async Task Approve_WhenAnImpactFileIsRemovedFirst_ShouldBeDisabledAndShowTheMissingCheck()
  {
    var chat = Open("ACME-101");
    await Click(chat, "#start");
    await AcceptUntilDraft(chat);

    await Change(chat, "#impact", "");
    await Click(chat, "#save");

    Assert.True(chat.Find("#approve").HasAttribute("disabled"));
    Assert.Contains(chat.FindAll("#ready li"), li => li.ClassName!.Contains("bad") && li.TextContent.Contains("impact file"));
  }
}
