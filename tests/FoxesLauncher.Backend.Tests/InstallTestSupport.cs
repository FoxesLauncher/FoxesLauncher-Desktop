using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FoxesLauncher.Backend.Tests;

internal sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly Dictionary<string, StubResponse> _responses = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _requests = [];
    private readonly List<string> _requestBodies = [];

    public IReadOnlyList<string> Requests
    {
        get
        {
            lock (_requests)
                return [.. _requests];
        }
    }

    /// <summary>按请求顺序记录带正文请求的正文（目前用于断言 Modrinth 更新查询的 JSON）。</summary>
    public IReadOnlyList<string> RequestBodies
    {
        get
        {
            lock (_requestBodies)
                return [.. _requestBodies];
        }
    }

    public void Add(string url, byte[] content, HttpStatusCode status = HttpStatusCode.OK) =>
        _responses[url] = new StubResponse(content, status);

    public void AddText(string url, string content, HttpStatusCode status = HttpStatusCode.OK) =>
        Add(url, Encoding.UTF8.GetBytes(content), status);

    public void ResetRequests()
    {
        lock (_requests)
            _requests.Clear();
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!.ToString();
        lock (_requests)
            _requests.Add(url);
        if (request.Content is not null)
        {
            var body = await request.Content.ReadAsStringAsync(cancellationToken);
            lock (_requestBodies)
                _requestBodies.Add(body);
        }

        if (!_responses.TryGetValue(url, out var response))
        {
            return new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent("stub: not found")
            };
        }

        return new HttpResponseMessage(response.Status)
        {
            Content = new ByteArrayContent(response.Content)
        };
    }

    private sealed record StubResponse(byte[] Content, HttpStatusCode Status);
}

internal sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    // 与真实 IHttpClientFactory 一致：每次返回新的 HttpClient，调用方可以安全设置超时或默认请求头。
    public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
}

/// <summary>
/// 内存中的迷你“远程版本”：一个客户端 jar、一个运行库、一个含两个对象的资源索引。
/// 所有 URL 都使用真实的官方/镜像主机格式，用桩处理器离线验证下载、镜像回退与 SHA1 校验。
/// </summary>
internal sealed class InstallFixture
{
    public const string VersionId = "1.21.8";
    public const string AssetIndexId = "26";
    public const string LibraryPath = "org/example/demo/1.0/demo-1.0.jar";
    public const string ManifestUrlOfficial = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";
    public const string ManifestUrlMirror = "https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json";
    public const string VersionJsonUrlOfficial = "https://piston-meta.mojang.com/v1/packages/fixture/1.21.8.json";
    public const string VersionJsonUrlMirror = "https://bmclapi2.bangbang93.com/version/1.21.8/json";
    public const string LibraryUrlOfficial = "https://libraries.minecraft.net/" + LibraryPath;
    public const string LibraryUrlMirror = "https://bmclapi2.bangbang93.com/maven/" + LibraryPath;

    public InstallFixture()
    {
        ClientJar = Encoding.UTF8.GetBytes("fixture-client-jar");
        LibraryJar = Encoding.UTF8.GetBytes("fixture-library-jar");
        AssetA = Encoding.UTF8.GetBytes("fixture-asset-a");
        AssetB = Encoding.UTF8.GetBytes("fixture-asset-b");

        ClientSha1 = Sha1(ClientJar);
        LibrarySha1 = Sha1(LibraryJar);
        AssetASha1 = Sha1(AssetA);
        AssetBSha1 = Sha1(AssetB);

        ClientUrlOfficial = $"https://piston-data.mojang.com/v1/objects/{ClientSha1}/client.jar";
        ClientUrlMirror = $"https://bmclapi2.bangbang93.com/version/{VersionId}/client";

        AssetIndexJson = JsonSerializer.Serialize(new
        {
            objects = new Dictionary<string, object>
            {
                ["minecraft/sounds/a.ogg"] = new { hash = AssetASha1, size = AssetA.Length },
                ["minecraft/textures/b.png"] = new { hash = AssetBSha1, size = AssetB.Length }
            }
        });
        AssetIndexSha1 = Sha1(Encoding.UTF8.GetBytes(AssetIndexJson));
        AssetIndexUrlOfficial = $"https://piston-meta.mojang.com/v1/packages/{AssetIndexSha1}/{AssetIndexId}.json";
        AssetIndexUrlMirror = $"https://bmclapi2.bangbang93.com/v1/packages/{AssetIndexSha1}/{AssetIndexId}.json";

        VersionJson = $$"""
            {
              "id": "{{VersionId}}",
              "type": "release",
              "mainClass": "net.minecraft.client.main.Main",
              "minecraftArguments": "--username Foxes --version {{VersionId}}",
              "assets": "{{AssetIndexId}}",
              "assetIndex": {
                "id": "{{AssetIndexId}}",
                "url": "{{AssetIndexUrlOfficial}}",
                "sha1": "{{AssetIndexSha1}}",
                "size": {{Encoding.UTF8.GetByteCount(AssetIndexJson)}}
              },
              "downloads": {
                "client": {
                  "url": "{{ClientUrlOfficial}}",
                  "sha1": "{{ClientSha1}}",
                  "size": {{ClientJar.Length}}
                }
              },
              "libraries": [
                {
                  "name": "org.example:demo:1.0",
                  "downloads": {
                    "artifact": {
                      "path": "{{LibraryPath}}",
                      "url": "{{LibraryUrlOfficial}}",
                      "sha1": "{{LibrarySha1}}",
                      "size": {{LibraryJar.Length}}
                    }
                  }
                }
              ],
              "javaVersion": { "component": "java-runtime-gamma", "majorVersion": 21 }
            }
            """;

        ManifestJson = $$"""
            {
              "latest": { "release": "{{VersionId}}", "snapshot": "{{VersionId}}" },
              "versions": [
                {
                  "id": "{{VersionId}}",
                  "type": "release",
                  "url": "{{VersionJsonUrlOfficial}}",
                  "time": "2027-01-01T00:00:00+00:00",
                  "releaseTime": "2027-01-01T00:00:00+00:00"
                }
              ]
            }
            """;
    }

    public byte[] ClientJar { get; }
    public byte[] LibraryJar { get; }
    public byte[] AssetA { get; }
    public byte[] AssetB { get; }
    public string ClientSha1 { get; }
    public string LibrarySha1 { get; }
    public string AssetASha1 { get; }
    public string AssetBSha1 { get; }
    public string ClientUrlOfficial { get; }
    public string ClientUrlMirror { get; }
    public string AssetIndexJson { get; }
    public string AssetIndexSha1 { get; }
    public string AssetIndexUrlOfficial { get; }
    public string AssetIndexUrlMirror { get; }
    public string VersionJson { get; }
    public string ManifestJson { get; }

    public string AssetUrlOfficial(string hash) => $"https://resources.download.minecraft.net/{hash[..2]}/{hash}";
    public string AssetUrlMirror(string hash) => $"https://bmclapi2.bangbang93.com/assets/{hash[..2]}/{hash}";

    public void Register(StubHttpMessageHandler handler, bool official = true, bool mirror = true)
    {
        if (official)
        {
            handler.AddText(ManifestUrlOfficial, ManifestJson);
            handler.AddText(VersionJsonUrlOfficial, VersionJson);
            handler.Add(ClientUrlOfficial, ClientJar);
            handler.Add(LibraryUrlOfficial, LibraryJar);
            handler.AddText(AssetIndexUrlOfficial, AssetIndexJson);
            handler.Add(AssetUrlOfficial(AssetASha1), AssetA);
            handler.Add(AssetUrlOfficial(AssetBSha1), AssetB);
        }

        if (mirror)
        {
            handler.AddText(ManifestUrlMirror, ManifestJson);
            handler.AddText(VersionJsonUrlMirror, VersionJson);
            handler.Add(ClientUrlMirror, ClientJar);
            handler.Add(LibraryUrlMirror, LibraryJar);
            handler.AddText(AssetIndexUrlMirror, AssetIndexJson);
            handler.Add(AssetUrlMirror(AssetASha1), AssetA);
            handler.Add(AssetUrlMirror(AssetBSha1), AssetB);
        }
    }

    public static string Sha1(byte[] bytes) => Convert.ToHexString(SHA1.HashData(bytes)).ToLowerInvariant();
}
