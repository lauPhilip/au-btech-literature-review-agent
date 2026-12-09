using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// Answers a prompt from a run's recorded answers (llm-answers.json.gz, decision 0022, #1396) when the same prompt was
// asked before, and asks the live model only for a prompt it has not seen. A prompt is matched by the SHA-256 of its
// text, computed as RecordingChatCompletionService computes it, so the replayed answer is the one the model gave to
// exactly that prompt. A prompt asked more than once gets its recorded answers in order, then the last one again.
// Answers kept without a prompt fingerprint (a run that kept only the rejected ones) cannot be matched and are ignored.
//
// With no live model, an unseen prompt throws ReplayMissException, so a test fails on the first prompt that changed.
// A replayed answer carries the metadata "Replayed" and no model id; the recording service around it logs the call as
// usual, so a copied run's call log stays whole. Replay is a development aid: only the development rerun of a
// multivocal run and the tests use it, and the code still validates every answer as if it were new.
public sealed class ReplayMissException : InvalidOperationException
{
    public ReplayMissException(string promptSha256)
        : base($"No recorded answer for the prompt {promptSha256[..12]}; the prompt changed since the run was recorded.") => PromptSha256 = promptSha256;

    public string PromptSha256 { get; }
}

public sealed class ReplayChatCompletionService : IChatCompletionService
{
    public const string ReplayedKey = "Replayed";

    private readonly Dictionary<string, List<string>> _answers;
    private readonly Dictionary<string, int> _served = new();
    private readonly IChatCompletionService? _live;
    private readonly object _lock = new();
    private int _hits;
    private int _misses;

    public ReplayChatCompletionService(IEnumerable<LlmAnswerRecord> answers, IChatCompletionService? live = null)
    {
        _live = live;
        _answers = answers.Where(a => !string.IsNullOrEmpty(a.PromptSha256))
            .GroupBy(a => a.PromptSha256!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(a => a.Answer).ToList(), StringComparer.Ordinal);
    }

    public int Recorded => _answers.Count;

    public int Hits { get { lock (_lock) return _hits; } }

    public int Misses { get { lock (_lock) return _misses; } }

    public IReadOnlyDictionary<string, object?> Attributes => _live?.Attributes ?? new Dictionary<string, object?>();

    public async Task<IReadOnlyList<ChatMessageContent>> GetChatMessageContentsAsync(
        ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null, Kernel? kernel = null, CancellationToken cancellationToken = default)
    {
        string sha = RecordingChatCompletionService.Sha256(string.Join("\n", chatHistory.Select(m => m.Content)));
        string? answer = null;
        lock (_lock)
        {
            if (_answers.TryGetValue(sha, out var list))
            {
                int next = _served.GetValueOrDefault(sha);
                answer = list[Math.Min(next, list.Count - 1)];
                _served[sha] = next + 1;
                _hits++;
            }
            else _misses++;
        }
        if (answer != null)
            return new[] { new ChatMessageContent(AuthorRole.Assistant, answer) { Metadata = new Dictionary<string, object?> { [ReplayedKey] = true } } };
        if (_live == null) throw new ReplayMissException(sha);
        return await _live.GetChatMessageContentsAsync(chatHistory, executionSettings, kernel, cancellationToken).ConfigureAwait(false);
    }

    public IAsyncEnumerable<StreamingChatMessageContent> GetStreamingChatMessageContentsAsync(
        ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null, Kernel? kernel = null, CancellationToken cancellationToken = default) =>
        _live?.GetStreamingChatMessageContentsAsync(chatHistory, executionSettings, kernel, cancellationToken)
            ?? throw new NotSupportedException("A replay without a live model does not stream.");
}
