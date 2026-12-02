using System.Diagnostics;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Keeps the git a test starts on the folder the test gives it (issue #879). Inside <c>git rebase -x</c>, a hook or an
/// IDE, git sets GIT_DIR, GIT_WORK_TREE, GIT_INDEX_FILE and more for the command, and every child process inherits
/// them, so a test that runs git in a temporary folder would act on the real repository instead.
/// </summary>
internal static class GitEnvironment
{
    /// <summary>Removes every variable whose name starts with GIT_ from the process about to start, and returns it.</summary>
    public static ProcessStartInfo WithoutGitVariables(this ProcessStartInfo start)
    {
        foreach (string name in start.Environment.Keys.Where(IsGitVariable).ToList()) start.Environment.Remove(name);
        return start;
    }

    private static bool IsGitVariable(string name) => name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase);
}
