using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// One kind of review, built as a module: its own recipe of steps, its own ledger, pages and report, on top of the
// shared core (sources, model access, the citation check, the run folder). A module offers one or more cards on the
// start page; a card is the module with preset options, so five cards need only two modules. See
// docs/roadmap/review-modules.md for the design.
//
// The contract grows step by step. Today a module describes itself: a short, stable key written to every run's run.json
// ("systematic"), a name shown to people, the start of its page addresses ("/review"), its cards, and its own files in
// the run folder that go into the archive, in order (its ledger and audit files; RunArchive.CoreFiles adds the files
// every run has). Running a review through the module comes with the multivocal module; until then the systematic
// module's runs go through PrismaReviewEngine as before.
//
// ReviewModules lists every module the app knows; adding a kind of review means adding a module there. A run without
// run.json was made before modules existed and belongs to the default module, and an unknown card goes to it too. A
// page asked for a run of another module sends it to that module's page, and back.
public interface IReviewModule
{
    string Key { get; }
    string Name { get; }
    string RoutePrefix { get; }
    IReadOnlyList<ReviewMethod> Cards { get; }
    IReadOnlyList<string> ArchiveFiles { get; }
}

public static class ReviewModules
{
    public static readonly IReadOnlyList<IReviewModule> All = new IReviewModule[]
    {
        new SystematicModule(),
        new MultivocalModule(),
    };

    public static IReviewModule Default => All[0];

    public static IReviewModule? Find(string? key) =>
        All.FirstOrDefault(m => m.Key.Equals(key?.Trim() ?? "", StringComparison.OrdinalIgnoreCase));

    public static string? ElsewhereFor(RunHeader? header, string pageModule) =>
        header is { } h && !h.Module.Equals(pageModule, StringComparison.OrdinalIgnoreCase) && Find(h.Module) is { } owner
            ? $"{owner.RoutePrefix}/{h.RunId}"
            : null;

    public static IReviewModule ForCard(string? cardKey) =>
        All.FirstOrDefault(m => m.Cards.Any(c => c.Key.Equals(cardKey?.Trim() ?? "", StringComparison.OrdinalIgnoreCase))) ?? Default;
}
