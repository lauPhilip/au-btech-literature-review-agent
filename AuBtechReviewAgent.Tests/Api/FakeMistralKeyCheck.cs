using System.Collections.Concurrent;

namespace AuBtechReviewAgent.Tests;

/// <summary>Stands in for the call to Mistral in the API tests, so none of them touches the network. It accepts every key but those refused on purpose.</summary>
internal sealed class FakeMistralKeyCheck : IMistralKeyCheck
{
    private readonly ConcurrentDictionary<string, bool> _refused = new();
    public ConcurrentQueue<string> Asked { get; } = new();

    public void Refuse(string key) => _refused[key] = true;

    public Task<bool> IsRefusedAsync(string endpoint, string key, CancellationToken cancellationToken = default)
    {
        Asked.Enqueue(key);
        return Task.FromResult(_refused.ContainsKey(key));
    }
}
