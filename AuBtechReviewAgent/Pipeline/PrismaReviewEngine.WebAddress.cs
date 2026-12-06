using System;

namespace AuBtechReviewAgent;

// Which addresses may be linked: only absolute http and https addresses, so an address from a source or a model cannot
// inject a javascript: or data: link into a page, the report or an export (rule 7 of AGENTS.md).
public partial class PrismaReviewEngine
{
    public static bool IsWebAddress(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp);
}
