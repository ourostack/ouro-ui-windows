using System.Text.Json.Nodes;
using Ouro.UI.Windows;
using Xunit;

namespace Ouro.Tests;

public sealed class IdeasDraftTests
{
    [Fact]
    public async Task Lost_reply_retries_the_same_identity_and_picture()
    {
        var service = new Service { FailSend = true };
        var picture = new OuroIdeaPicture("sketch.png", "image/png", new byte[] { 1 });
        var paper = new OuroIdeasDraft { Words = "a shopping list", Picture = picture };
        Assert.False(await paper.SendAsync(service, true));
        Assert.Equal("a shopping list", paper.Words);
        Assert.Same(picture, paper.Picture);
        service.FailSend = false;
        Assert.True(await paper.SendAsync(service, true));
        Assert.Equal(service.Sends[0], service.Sends[1]);
        Assert.False(paper.HasContent);
    }

    [Fact]
    public async Task Changed_words_change_the_ambiguous_send_instead_of_duplicating_it()
    {
        var service = new Service { FailSend = true };
        var paper = new OuroIdeasDraft { Words = "a list" };
        await paper.SendAsync(service, true);
        paper.Words = "a shared list";
        Assert.True(await paper.SendAsync(service, true));
        Assert.Equal((service.Sends[0].Id, "a shared list"), Assert.Single(service.Changes));
        Assert.Single(service.Sends);
    }

    [Fact]
    public async Task Changed_picture_retires_the_late_send_first()
    {
        var service = new Service { FailSend = true };
        var paper = new OuroIdeasDraft { Words = "a list" };
        await paper.SendAsync(service, true);
        paper.Picture = new OuroIdeaPicture("list.png", "image/png", new byte[] { 1 });
        service.FailSend = false;
        await paper.SendAsync(service, true);
        Assert.Equal(service.Sends[0].Id, Assert.Single(service.TakenDown));
        Assert.NotEqual(service.Sends[0].Id, service.Sends[1].Id);
    }

    [Fact]
    public async Task Page_proof_releases_the_old_identity_but_preserves_new_words()
    {
        var service = new Service { FailSend = true };
        var paper = new OuroIdeasDraft { Words = "a list" };
        await paper.SendAsync(service, true);
        var first = service.Sends[0];
        paper.Words = "a clock";
        paper.Observe([(first.Id, "words changed elsewhere")]);
        Assert.Equal("a clock", paper.Words);
        Assert.Null(paper.Problem);
        service.FailSend = false;
        await paper.SendAsync(service, true);
        Assert.NotEqual(first.Id, service.Sends[1].Id);
        Assert.Empty(service.Changes);
    }

    [Fact]
    public async Task A_refused_edit_keeps_its_paper_and_next_send_is_a_new_idea()
    {
        var service = new Service { RefuseChange = true };
        var paper = OuroIdeasDraft.Edit("old", "new words");
        Assert.False(await paper.SendAsync(service, false));
        Assert.Equal("new words", paper.Words);
        Assert.Equal("Those words can't change now.", paper.Problem);
        Assert.False(paper.CanSend(false));
        Assert.True(await paper.SendAsync(service, true));
        Assert.Equal("new words", Assert.Single(service.Sends).Words);
        Assert.NotEqual("old", service.Sends[0].Id);
    }

    [Fact]
    public async Task Shut_empty_and_busy_papers_send_nothing()
    {
        var service = new Service();
        var paper = new OuroIdeasDraft();
        Assert.False(await paper.SendAsync(service, true));
        paper.Words = "a list";
        Assert.False(await paper.SendAsync(service, false));
        Assert.Empty(service.Sends);
    }

    [Fact]
    public async Task A_page_that_echoes_a_lost_edit_clears_the_failed_paper()
    {
        var service = new Service { FailChange = true };
        var paper = OuroIdeasDraft.Edit("old", "new words");
        Assert.False(await paper.SendAsync(service, false));
        paper.Observe([("old", "new words")]);
        Assert.False(paper.HasContent);
        Assert.Null(paper.Problem);
    }

    [Fact]
    public async Task New_words_typed_while_an_edit_was_away_survive_its_page_proof()
    {
        var service = new Service { FailChange = true };
        var paper = OuroIdeasDraft.Edit("old", "new words");
        await paper.SendAsync(service, false);
        paper.Words = "even newer words";
        paper.Observe([("old", "new words")]);
        Assert.Equal("even newer words", paper.Words);
        Assert.Null(paper.Problem);
    }

    [Fact]
    public async Task A_send_in_flight_cannot_repeat_or_erase_words_typed_after_it()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new Service { WaitForSend = completion.Task };
        var paper = new OuroIdeasDraft { Words = "first idea" };
        var sending = paper.SendAsync(service, true);
        paper.Words = "next idea";
        Assert.False(await paper.SendAsync(service, true));
        completion.SetResult();
        Assert.True(await sending);
        Assert.Single(service.Sends);
        Assert.Equal("next idea", paper.Words);
    }

    [Fact]
    public async Task A_definitely_refused_send_gets_a_new_identity_next_time()
    {
        var service = new Service { RefuseSend = true };
        var paper = new OuroIdeasDraft { Words = "a list" };
        Assert.False(await paper.SendAsync(service, true));
        Assert.True(paper.IsRefusal);
        service.RefuseSend = false;
        Assert.True(await paper.SendAsync(service, true));
        Assert.NotEqual(service.Sends[0].Id, service.Sends[1].Id);
        Assert.False(paper.IsRefusal);
    }

    private sealed class Service : IOuroIdeasService
    {
        public bool FailSend, RefuseChange, FailChange, RefuseSend;
        public Task? WaitForSend;
        public List<OuroIdeaSubmission> Sends { get; } = [];
        public List<(string, string)> Changes { get; } = [];
        public List<string> TakenDown { get; } = [];
        public Task<JsonNode?> LoadAsync() => Task.FromResult<JsonNode?>(new JsonObject());
        public Task SendAsync(OuroIdeaSubmission idea)
        {
            Sends.Add(idea);
            return RefuseSend ? Task.FromException(new OuroIdeasRefusal("Not this one."))
                : FailSend ? Task.FromException(new IOException("Lost reply")) : WaitForSend ?? Task.CompletedTask;
        }
        public Task ChangeAsync(string id, string words)
        {
            Changes.Add((id, words));
            return RefuseChange ? Task.FromException(new OuroIdeasRefusal("Those words can't change now."))
                : FailChange ? Task.FromException(new IOException("Lost reply")) : Task.CompletedTask;
        }
        public Task TakeDownAsync(string id) { TakenDown.Add(id); return Task.CompletedTask; }
        public Task AnswerAsync(string id) => Task.CompletedTask;
        public Task TakeBackAsync() => Task.CompletedTask;
        public Task WantAsync(string id) => Task.CompletedTask;
        public Task ReportAsync(string id) => Task.CompletedTask;
        public Task SawAsync(string id, string given) => Task.CompletedTask;
    }
}
