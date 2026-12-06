using System.Net;
using System.Net.Http;

namespace AuBtechReviewAgent;

// Connecting to public addresses only, with the guard the PDF download shares (Web/PublicNetwork.cs): IsPublic says
// whether an address is on the public internet, as PublicNetwork.IsPublic does.
public sealed partial class PageFetcher
{
    private static SocketsHttpHandler PublicOnlyHandler() => PublicNetwork.Handler();

    public static bool IsPublic(IPAddress address) => PublicNetwork.IsPublic(address);
}
