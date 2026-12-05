using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The fingerprint of a prompt's fixed text, for the cache keys that hold a prompt's inputs but not the whole prompt
// (screening, the multivocal quality and extraction steps, the formal appraisal). The prompt is written with a
// placeholder such as "{title}" in place of each piece of per-record data, and its SHA-256 is taken. An edit to the
// instructions then changes the key on its own, so an old decision is never reused under a new prompt, even when nobody
// raised the prompt's version (AGENTS.md rule 4). The version stays in the key, and a test pins each version to its
// fingerprint. Windows line endings are read as Unix ones, so a checkout that turns the sources into CRLF gives the same keys.
public static class PromptTemplate
{
    public static string Slot(string name) => "{" + name + "}";

    public static string Hash(params string[] rendered) => Hash((IEnumerable<string>)rendered);

    public static string Hash(IEnumerable<string> rendered) =>
        ReviewCache.Key(rendered.Select(r => r.Replace("\r\n", "\n")).ToArray());
}
