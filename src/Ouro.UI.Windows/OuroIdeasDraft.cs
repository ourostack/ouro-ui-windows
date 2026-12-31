using System.Text.Json.Nodes;

namespace Ouro.UI.Windows;

/// <summary>A picture the app opened. The board never opens a path or address from a page of ideas.</summary>
public sealed record OuroIdeaPicture(string Name, string ContentType, ReadOnlyMemory<byte> Bytes);

/// <summary>A send's stable identity, words and optional picture.</summary>
public sealed record OuroIdeaSubmission(string Id, string Words, OuroIdeaPicture? Picture);

/// <summary>A definite refusal. Other failures may have arrived at the app's service and must be safe to repeat.</summary>
public sealed class OuroIdeasRefusal(string says) : Exception(says);

/// <summary>
/// The app's own service. Sends are idempotent by id; taking down an unknown id retires a late send;
/// changing an unknown id refuses and retires it. No implementation or storage is supplied by the kit.
/// </summary>
public interface IOuroIdeasService
{
    Task<JsonNode?> LoadAsync();
    Task SendAsync(OuroIdeaSubmission idea);
    Task ChangeAsync(string id, string words);
    Task TakeDownAsync(string id);
    Task AnswerAsync(string id);
    Task TakeBackAsync();
    Task WantAsync(string id);
    Task ReportAsync(string id);
    Task SawAsync(string id, string given);
}

/// <summary>
/// One paper, including a send whose reply was lost. Editing uses a different instance so an edit cannot
/// borrow the original paper's picture, refusal or pending identity.
/// </summary>
public sealed class OuroIdeasDraft
{
    private OuroIdeaSubmission? pending;
    private string? editing;
    private string? pendingEditWords;
    private bool refusedEdit;

    public string Words { get; set; } = "";
    public OuroIdeaPicture? Picture { get; set; }
    public string? Problem { get; private set; }
    public bool IsRefusal { get; private set; }
    public bool Busy { get; private set; }
    public bool IsEditing => editing is not null;
    public string? LastSubmissionId { get; private set; }
    public string? PendingSubmissionId => pending?.Id;
    public bool WasObserved { get; private set; }
    public string? EditingId => editing;
    public bool HasContent => Words.Length > 0 || Picture is not null;
    public bool CanSend(bool open) => !Busy && !string.IsNullOrWhiteSpace(Words) && (open || editing is not null && !refusedEdit);

    public static OuroIdeasDraft Edit(string id, string words) => new() { editing = id, Words = words };

    /// <summary>A page is proof that a possibly lost send arrived, even when its words were changed elsewhere.</summary>
    public void Observe(IEnumerable<(string Id, string Words)> yours)
    {
        var arrived = yours.ToArray();
        if (LastSubmissionId is { } id && arrived.Any(x => x.Id == id)) WasObserved = true;
        if (editing is not null && pendingEditWords is { } changed &&
            arrived.Any(x => x.Id == editing && x.Words == changed))
        {
            if (Words == changed) { Words = ""; Picture = null; }
            pendingEditWords = null;
            if (!IsRefusal) ClearProblem();
        }
        if (pending is not { } sent) return;
        if (!arrived.Any(x => x.Id == sent.Id)) return;
        if (Words == sent.Words && Picture == sent.Picture)
        {
            Words = "";
            Picture = null;
        }
        pending = null;
        if (!IsRefusal) Problem = null;
    }

    /// <summary>Send or retry the paper. A changed picture retires an ambiguous send before using a new identity.</summary>
    public async Task<bool> SendAsync(IOuroIdeasService service, bool open)
    {
        if (!CanSend(open)) return false;
        Busy = true;
        var words = Words;
        var picture = Picture;
        try
        {
            if (editing is { } id && !refusedEdit)
            {
                try
                {
                    pendingEditWords = words;
                    await service.ChangeAsync(id, words);
                    pendingEditWords = null;
                    ClearIfUnchanged(words, picture);
                    ClearProblem();
                    return true;
                }
                catch (OuroIdeasRefusal refusal)
                {
                    pendingEditWords = null;
                    refusedEdit = true;
                    SetProblem(refusal.Message, true);
                    return false;
                }
            }
            if (pending is { } old && old.Picture != picture)
            {
                try { await service.TakeDownAsync(old.Id); }
                catch (OuroIdeasRefusal) { /* A refused retirement makes the replacement a new idea too. */ }
                pending = null;
            }
            if (pending is { } previous && previous.Words != words)
            {
                try
                {
                    await service.ChangeAsync(previous.Id, words);
                    pending = null;
                    ClearIfUnchanged(words, picture);
                    ClearProblem();
                    return true;
                }
                catch (OuroIdeasRefusal) { pending = null; }
            }
            var submission = pending ?? new OuroIdeaSubmission(Guid.NewGuid().ToString("N"), words, picture);
            LastSubmissionId = submission.Id;
            WasObserved = false;
            pending = submission;
            try { await service.SendAsync(submission); }
            catch (OuroIdeasRefusal)
            {
                pending = null;
                throw;
            }
            pending = null;
            ClearIfUnchanged(words, picture);
            ClearProblem();
            return true;
        }
        catch (OuroIdeasRefusal refusal) { SetProblem(refusal.Message, true); return false; }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            SetProblem("That didn't send. Check your connection and send it again.", false);
            return false;
        }
        finally { Busy = false; }
    }

    private void ClearIfUnchanged(string words, OuroIdeaPicture? picture)
    {
        if (Words != words || Picture != picture) return;
        Words = "";
        Picture = null;
    }

    private void SetProblem(string says, bool refusal) { Problem = says; IsRefusal = refusal; }
    private void ClearProblem() { Problem = null; IsRefusal = false; }
}
