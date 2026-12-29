// Creates a DRAFT Gitea release for a tag and attaches every file in <dist-dir>, for CI:
//
//   dotnet run build/release.cs -- <tag> <version> <dist-dir>
//
// Needs GITEA_SERVER, GITEA_REPO ("owner/name") and GITEA_TOKEN in the environment.
// The release stays a draft: the owner checks it and publishes it by hand.
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

if (args.Length != 3)
{
    Console.Error.WriteLine("usage: dotnet run build/release.cs -- <tag> <version> <dist-dir>");
    return 2;
}
string tag = args[0], version = args[1], distDir = args[2];
string? server = Environment.GetEnvironmentVariable("GITEA_SERVER");
string? repo = Environment.GetEnvironmentVariable("GITEA_REPO");
string? token = Environment.GetEnvironmentVariable("GITEA_TOKEN");
if (string.IsNullOrEmpty(server) || string.IsNullOrEmpty(repo) || string.IsNullOrEmpty(token))
{
    Console.Error.WriteLine("GITEA_SERVER, GITEA_REPO and GITEA_TOKEN must be set.");
    return 2;
}

string api = $"{server.TrimEnd('/')}/api/v1/repos/{repo}";
using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("token", token);
http.DefaultRequestHeaders.Accept.ParseAdd("application/json");

string[] files = Directory.GetFiles(distDir).Order(StringComparer.Ordinal).ToArray();
if (files.Length == 0)
{
    Console.Error.WriteLine($"No files in {distDir}.");
    return 1;
}

string body = $"""
    ToDon't Export {version}: saves a copy of Microsoft To Do lists (read-only).

    Which download?
    - Windows (most PCs): todont-export-{version}-win-x64.zip
    - Windows on ARM (e.g. Surface Pro X, Copilot+ PCs): todont-export-{version}-win-arm64.zip
    - Mac with Apple chip (M1 or newer): todont-export-{version}-osx-arm64.zip
    - Mac with Intel chip: todont-export-{version}-osx-x64.zip
    - Linux: todont-export-{version}-linux-x64.tar.gz (or linux-arm64)

    Windows: before unzipping, right-click the zip, choose Properties, tick Unblock, click OK.
    How to use it: https://todont-export.com/USER-GUIDE.html

    Each download contains the program, README.txt (how to start it) and LICENSE.txt.
    SHA256SUMS lists the SHA-256 checksum of every download.
    """;

var create = new JsonObject
{
    ["tag_name"] = tag,
    ["name"] = $"ToDon't Export {version}",
    ["body"] = body,
    ["draft"] = true,
    ["prerelease"] = false,
};
using HttpResponseMessage created = await http.PostAsync(
    $"{api}/releases", new StringContent(create.ToJsonString(), Encoding.UTF8, "application/json"));
string createdText = await created.Content.ReadAsStringAsync();
if (!created.IsSuccessStatusCode)
{
    Console.Error.WriteLine($"Gitea refused to create the release ({(int)created.StatusCode}): {createdText}");
    Console.Error.WriteLine("If a release for this tag already exists, delete it in Gitea and re-run this job.");
    return 1;
}
long id = JsonNode.Parse(createdText)!["id"]!.GetValue<long>();
Console.WriteLine($"Created draft release {id} for {tag}.");

foreach (string path in files)
{
    string name = Path.GetFileName(path);
    using var form = new MultipartFormDataContent();
    using var stream = File.OpenRead(path);
    var content = new StreamContent(stream);
    content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
    form.Add(content, "attachment", name);
    using HttpResponseMessage uploaded = await http.PostAsync($"{api}/releases/{id}/assets?name={Uri.EscapeDataString(name)}", form);
    if (!uploaded.IsSuccessStatusCode)
    {
        Console.Error.WriteLine($"Uploading {name} failed ({(int)uploaded.StatusCode}): {await uploaded.Content.ReadAsStringAsync()}");
        return 1;
    }
    Console.WriteLine($"Attached {name}");
}
Console.WriteLine("Done. The release is a DRAFT: check it in Gitea, then publish it.");
return 0;
