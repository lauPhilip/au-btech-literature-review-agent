using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Error messages and other outside text go to logs and ledgers on one line, so a crafted value cannot add fake lines
// (log forging), and with anything that looks like a key redacted.
public partial class PrismaReviewEngine
{
    public static string SanitizeLogMessage(string message)
    {
        if (string.IsNullOrEmpty(message)) return string.Empty;
        string oneLine = message.Replace("\r", " ").Replace("\n", " ");
        return Regex.Replace(oneLine, @"([a-zA-Z0-9]{24,64})", "[REDACTED_API_CREDENTIAL]");
    }
}
