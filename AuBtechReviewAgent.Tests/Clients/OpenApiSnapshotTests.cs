using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The client packages (issue #836) are written against a committed copy of the API's OpenAPI description,
/// clients/openapi/v1.json. This test fetches the live description from the test host and fails when it differs from
/// that copy, so a change to a route, a field or an answer cannot reach the API without a decision about the clients.
/// UPDATE_OPENAPI_SNAPSHOT=1 rewrites the copy on purpose, the way UPDATE_GOLDEN=1 does for the golden files; then
/// run "npm run generate" in clients/typescript and check the clients still match.
/// </summary>
[Collection(ApiCollection.Name)]
public class OpenApiSnapshotTests
{
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static bool Update => Environment.GetEnvironmentVariable("UPDATE_OPENAPI_SNAPSHOT") == "1";

    internal static string SnapshotPath()
    {
        string? root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Join(root, "AuBtechReviewAgent.sln"))) root = Path.GetDirectoryName(root);
        return Path.Join(root ?? throw new InvalidOperationException("The repository root was not found."), "clients", "openapi", "v1.json");
    }

    /// <summary>The live description as the snapshot writes it: indented, with LF line ends and a final newline.</summary>
    internal static async Task<string> LiveAsync(HttpClient client)
    {
        string json = await client.GetStringAsync(ApiEndpoints.OpenApiPath);
        return JsonNode.Parse(json)!.ToJsonString(Pretty).ReplaceLineEndings("\n") + "\n";
    }

    [Fact]
    public async Task The_committed_snapshot_is_the_live_description()
    {
        using var host = new ApiTestHost();
        string live = await LiveAsync(host.CreateClient());
        string path = SnapshotPath();
        if (Update)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, live);
            return;
        }
        Assert.True(File.Exists(path), $"{path} is missing. Create it with UPDATE_OPENAPI_SNAPSHOT=1 dotnet test --filter OpenApiSnapshotTests.");
        string committed = File.ReadAllText(path).ReplaceLineEndings("\n");
        Assert.True(committed == live,
            "The API's OpenAPI description no longer matches clients/openapi/v1.json, which the client packages are written against. " +
            "If the change is deliberate, regenerate the snapshot with UPDATE_OPENAPI_SNAPSHOT=1 dotnet test --filter OpenApiSnapshotTests, " +
            "then run \"npm run generate\" in clients/typescript, update the .NET client in clients/dotnet and commit all of it.");
    }
}
