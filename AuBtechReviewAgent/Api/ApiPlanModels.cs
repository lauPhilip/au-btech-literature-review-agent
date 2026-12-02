using System.Collections.Generic;

namespace AuBtechReviewAgent;

/// <summary>
/// What a start with this body would do, found without starting anything: no run, no file, no model call. CanStart
/// is true when a start would be accepted with the flags the body already accepts.
/// </summary>
public sealed record ApiReviewPlan(
    bool CanStart,
    IReadOnlyList<string> Errors,
    ApiPlanInputCheck InputCheck,
    ApiPlanSearch Search,
    IReadOnlyList<ApiPlanDatabase> Databases,
    IReadOnlyList<string> Keys,
    string? Protocol,
    string Note);

/// <summary>
/// The input guard's verdict: the phrases in the fields that read like instructions to the model. A start with any of
/// them is refused until the body says <c>acceptFlaggedInput: true</c>; they are then written to the protocol.
/// </summary>
public sealed record ApiPlanInputCheck(bool NeedsAcceptFlaggedInput, bool FlaggedInputAccepted, IReadOnlyList<ApiPlanFlag> Flags);

public sealed record ApiPlanFlag(string Field, string Phrase, string Excerpt);

/// <summary>The search strings per database, as the body gives them. ModelWouldPropose is true when the run would add its own during the run.</summary>
public sealed record ApiPlanSearch(string Query, IReadOnlyList<string> Strings, bool ModelWouldPropose, int MaxResultsPerDatabase, IReadOnlyList<ApiPlanSource> PerDatabase);

/// <summary>The strings one database would be asked, in order.</summary>
public sealed record ApiPlanSource(string Key, IReadOnlyList<string> Strings);

/// <summary>One database a start would ask for. Searched is false when it needs a key that nobody has given.</summary>
public sealed record ApiPlanDatabase(string Key, string Name, bool Searched, string KeyUsed);
