using System;
using System.Collections.Generic;
using System.Threading;

namespace AuBtechReviewAgent;

// The problems LlmJson sent back in one async flow, so a step that gives up can put each rejected try on file (#1357,
// AGENTS.md rule 3). El-Attar run 3363621a lost three of its four themes and the codebook did not say why, because only
// the last problem reached a warning. A step opens a scope with Collect, and every answer rejected inside it, a blank
// one included, adds its problem in order; scopes do not leak into calls that run in parallel tasks started before them.
public static class LlmRejections
{
    private static readonly AsyncLocal<List<string>?> Current = new();

    public static IDisposable Collect(out List<string> problems)
    {
        var previous = Current.Value;
        problems = new List<string>();
        Current.Value = problems;
        return new Restore(previous);
    }

    public static void Add(string problem)
    {
        var list = Current.Value;
        if (list == null) return;
        lock (list) list.Add(problem);
    }

    private sealed class Restore : IDisposable
    {
        private readonly List<string>? _previous;
        public Restore(List<string>? previous) => _previous = previous;
        public void Dispose() => Current.Value = _previous;
    }
}
