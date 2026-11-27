using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Server;
using Server.Engines.DataDriven;
using Server.Engines.WebDashboard;
using Xunit;
using Xunit.Abstractions;

namespace UOContent.Tests;

[Collection("Sequential UOContent Tests")]
public sealed class LoopbackDashboardTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly string _tempDir;

    public LoopbackDashboardTests(ITestOutputHelper output)
    {
        _output = output;
        _tempDir = Path.Combine(Path.GetTempPath(), $"uo-dash-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        DashboardSnapshot.ClearNotableDropsForTesting();
    }

    public void Dispose()
    {
        DashboardSnapshot.ClearNotableDropsForTesting();
        if (Directory.Exists(_tempDir))
        {
            try
            {
                Directory.Delete(_tempDir, recursive: true);
            }
            catch
            {
            }
        }
    }

    [Fact]
    public void Defaults_PrefixValidation_AndProcessorCountGate()
    {
        LoopbackDashboardService.Configure();

        Assert.False(LoopbackDashboardService.Enabled);
        Assert.Equal(2599, LoopbackDashboardService.ConfiguredPort);
        Assert.True(LoopbackDashboardService.ReadOnlyMode);
        Assert.False(LoopbackDashboardService.BindIpv6Loopback);
        Assert.Equal(
            Path.Combine(Core.BaseDirectory, "temp", "dashboard.token"),
            LoopbackDashboardService.DefaultTokenFilePath
        );

        Assert.True(LoopbackDashboardService.IsAllowedLoopbackPrefix("http://127.0.0.1:2599/"));
        Assert.True(LoopbackDashboardService.IsAllowedLoopbackPrefix("http://[::1]:2599/"));

        Assert.False(LoopbackDashboardService.IsAllowedLoopbackPrefix("http://0.0.0.0:2599/"));
        Assert.False(LoopbackDashboardService.IsAllowedLoopbackPrefix("http://*:2599/"));
        Assert.False(LoopbackDashboardService.IsAllowedLoopbackPrefix("http://+:2599/"));
        Assert.False(LoopbackDashboardService.IsAllowedLoopbackPrefix("http://localhost:2599/"));
        Assert.False(LoopbackDashboardService.IsAllowedLoopbackPrefix("http://192.168.1.5:2599/"));
        Assert.False(LoopbackDashboardService.IsAllowedLoopbackPrefix("http://127.0.0.1:80/"));
        Assert.False(LoopbackDashboardService.IsAllowedLoopbackPrefix("http://user:pass@127.0.0.1:2599/"));

        var tokenPath = Path.Combine(_tempDir, "gated.token");
        using var gatedService = new LoopbackDashboardService(
            new LoopbackDashboardOptions
            {
                Port = GetFreeLoopbackPort(),
                TokenFilePath = tokenPath,
                ProcessorCountOverride = 2
            }
        );

        Assert.False(gatedService.Start());
        Assert.False(gatedService.IsRunning);
        Assert.False(File.Exists(tokenPath));
    }

    [Fact]
    public async Task TokenFile_Has0600Permissions_NeverExposedInHtml_AndDeletedOnShutdown()
    {
        var port = GetFreeLoopbackPort();
        var tokenPath = Path.Combine(_tempDir, "temp", "dashboard.token");

        using var service = new LoopbackDashboardService(
            new LoopbackDashboardOptions
            {
                Port = port,
                TokenFilePath = tokenPath,
                ProcessorCountOverride = 4
            }
        );

        Assert.True(service.Start());
        Assert.True(File.Exists(tokenPath));

        var token = (await File.ReadAllTextAsync(tokenPath)).Trim();
        Assert.Equal(64, token.Length);

        if (!OperatingSystem.IsWindows())
        {
            var mode = File.GetUnixFileMode(tokenPath);
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, mode);
        }

        using var client = CreateClient(port);
        var htmlRes = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, htmlRes.StatusCode);

        var html = await htmlRes.Content.ReadAsStringAsync();
        Assert.Contains("Britannia Solo", html, StringComparison.Ordinal);
        Assert.DoesNotContain(token, html, StringComparison.Ordinal);
        Assert.True(htmlRes.Headers.Contains("X-Frame-Options"));
        Assert.True(htmlRes.Headers.Contains("Content-Security-Policy"));
        Assert.Contains("script-src 'sha256-", DashboardUiAssets.ContentSecurityPolicy, StringComparison.Ordinal);
        Assert.DoesNotContain("script-src 'unsafe-inline'", DashboardUiAssets.ContentSecurityPolicy, StringComparison.Ordinal);

        service.Stop();
        Assert.False(service.IsRunning);
        Assert.False(File.Exists(tokenPath));
    }

    [Fact]
    public async Task AllApiEndpoints_RequireAuth_AndSucceedWithBearerOrSessionCookie()
    {
        var port = GetFreeLoopbackPort();
        var tokenPath = Path.Combine(_tempDir, "auth.token");

        DashboardSnapshot.RecordNotableDrop("Aelindra", "Obsidian Katana", "Artifact", "Malas Crypt");

        using var service = new LoopbackDashboardService(
            new LoopbackDashboardOptions
            {
                Port = port,
                ReadOnly = true,
                TokenFilePath = tokenPath,
                ProcessorCountOverride = 4
            }
        );

        service.PublishSnapshot(DashboardSnapshot.Capture());
        Assert.True(service.Start());
        var token = (await File.ReadAllTextAsync(tokenPath)).Trim();

        using var client = CreateClient(port);

        var endpoints = new (HttpMethod Method, string Path)[]
        {
            (HttpMethod.Get, "/api/health"),
            (HttpMethod.Get, "/api/world/status"),
            (HttpMethod.Get, "/api/players"),
            (HttpMethod.Get, "/api/drops/recent"),
            (HttpMethod.Post, "/api/admin/reload-data")
        };

        foreach (var (method, path) in endpoints)
        {
            using var unauthReq = new HttpRequestMessage(method, path);
            using var unauthRes = await client.SendAsync(unauthReq);
            Assert.Equal(HttpStatusCode.Unauthorized, unauthRes.StatusCode);

            using var badReq = new HttpRequestMessage(method, path);
            badReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "0000000000000000");
            using var badRes = await client.SendAsync(badReq);
            Assert.Equal(HttpStatusCode.Unauthorized, badRes.StatusCode);
        }

        // Bearer auth on all 4 read endpoints
        foreach (var path in new[] { "/api/health", "/api/world/status", "/api/players", "/api/drops/recent" })
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, path);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var res = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);

            var body = await res.Content.ReadAsStringAsync();
            if (path == "/api/drops/recent")
            {
                Assert.Contains("Obsidian Katana", body, StringComparison.Ordinal);
            }
        }

        // Exchange bearer token for HttpOnly; SameSite=Strict cookie
        using var sessionReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/session");
        sessionReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var sessionRes = await client.SendAsync(sessionReq);
        Assert.Equal(HttpStatusCode.OK, sessionRes.StatusCode);

        var setCookie = sessionRes.Headers.GetValues("Set-Cookie").Single();
        Assert.Contains($"{LoopbackDashboardService.SessionCookieName}=", setCookie, StringComparison.Ordinal);
        Assert.Contains("HttpOnly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SameSite=Strict", setCookie, StringComparison.OrdinalIgnoreCase);
        var cookiePair = setCookie.Split(';')[0];

        foreach (var path in new[] { "/api/health", "/api/world/status", "/api/players", "/api/drops/recent" })
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, path);
            req.Headers.Add("Cookie", cookiePair);
            using var res = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        }
    }

    [Fact]
    public async Task HostDnsRebinding_CrossOrigin_AndCookiePostMissingOrigin_Return403()
    {
        var port = GetFreeLoopbackPort();
        var tokenPath = Path.Combine(_tempDir, "csrf.token");

        using var service = new LoopbackDashboardService(
            new LoopbackDashboardOptions
            {
                Port = port,
                ReadOnly = false,
                TokenFilePath = tokenPath,
                ProcessorCountOverride = 4,
                WorldStateProvider = static () => WorldState.Running,
                ReloadAction = static () => new CatalogLoadResult { Success = true, Generation = 1 },
                LoopPostAction = static action => action()
            }
        );

        service.PublishSnapshot(DashboardSnapshot.Capture());
        Assert.True(service.Start());
        var token = (await File.ReadAllTextAsync(tokenPath)).Trim();

        // Handler-level Host/Origin/Sec-Fetch-Site validator rejects DNS-rebinding hosts (-> 403)
        Assert.False(LoopbackDashboardService.ValidateHostAndOrigin($"evil.example:{port}", null, null, port, false, out _));
        Assert.False(LoopbackDashboardService.ValidateHostAndOrigin($"127.0.0.1.evil.example:{port}", null, null, port, false, out _));
        Assert.False(LoopbackDashboardService.ValidateHostAndOrigin($"localhost:{port}", null, null, port, false, out _));
        Assert.False(LoopbackDashboardService.ValidateHostAndOrigin(null, null, null, port, false, out _));
        Assert.True(LoopbackDashboardService.ValidateHostAndOrigin($"127.0.0.1:{port}", $"http://127.0.0.1:{port}", "same-origin", port, false, out var sameOrigin));
        Assert.True(sameOrigin);

        // Live raw TCP DNS-rebinding Host headers are rejected (HttpListener prefix router returns 404 or handler returns 403)
        var badHostStatus = await SendRawHttpStatusAsync(
            port,
            $"GET /api/health HTTP/1.1\r\nHost: evil.example:{port}\r\nAuthorization: Bearer {token}\r\nConnection: close\r\n\r\n"
        );
        Assert.Contains(badHostStatus, new[] { 400, 403, 404 });

        var subdomainRebindStatus = await SendRawHttpStatusAsync(
            port,
            $"GET /api/health HTTP/1.1\r\nHost: 127.0.0.1.evil.example:{port}\r\nAuthorization: Bearer {token}\r\nConnection: close\r\n\r\n"
        );
        Assert.Contains(subdomainRebindStatus, new[] { 400, 403, 404 });

        using var client = CreateClient(port);

        // Cross-origin Origin header -> 403
        using var crossOriginReq = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        crossOriginReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        crossOriginReq.Headers.Add("Origin", "http://evil.example");
        using var crossOriginRes = await client.SendAsync(crossOriginReq);
        Assert.Equal(HttpStatusCode.Forbidden, crossOriginRes.StatusCode);

        // Cross-site Sec-Fetch-Site header -> 403
        using var crossSiteReq = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        crossSiteReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        crossSiteReq.Headers.Add("Sec-Fetch-Site", "cross-site");
        using var crossSiteRes = await client.SendAsync(crossSiteReq);
        Assert.Equal(HttpStatusCode.Forbidden, crossSiteRes.StatusCode);

        // Same-site (cross-port loopback) Sec-Fetch-Site on /api/* -> 403
        using var sameSiteReq = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        sameSiteReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        sameSiteReq.Headers.Add("Sec-Fetch-Site", "same-site");
        using var sameSiteRes = await client.SendAsync(sameSiteReq);
        Assert.Equal(HttpStatusCode.Forbidden, sameSiteRes.StatusCode);

        // Obtain session cookie
        using var sessionReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/session");
        sessionReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var sessionRes = await client.SendAsync(sessionReq);
        var cookiePair = sessionRes.Headers.GetValues("Set-Cookie").Single().Split(';')[0];

        // Cookie-only POST without Origin must return 403
        using var noOriginPost = new HttpRequestMessage(HttpMethod.Post, "/api/admin/reload-data");
        noOriginPost.Headers.Add("Cookie", cookiePair);
        using var noOriginRes = await client.SendAsync(noOriginPost);
        Assert.Equal(HttpStatusCode.Forbidden, noOriginRes.StatusCode);

        // Cookie-only POST with valid same-origin Origin succeeds
        using var sameOriginPost = new HttpRequestMessage(HttpMethod.Post, "/api/admin/reload-data");
        sameOriginPost.Headers.Add("Cookie", cookiePair);
        sameOriginPost.Headers.Add("Origin", $"http://127.0.0.1:{port}");
        using var sameOriginRes = await client.SendAsync(sameOriginPost);
        Assert.Equal(HttpStatusCode.OK, sameOriginRes.StatusCode);
    }

    [Fact]
    public async Task AdminReloadData_EnforcesReadOnly_SaveGuard_AndLoopMarshaling()
    {
        var port = GetFreeLoopbackPort();
        var tokenPath = Path.Combine(_tempDir, "reload-ro.token");

        using (var readOnlyService = new LoopbackDashboardService(
                   new LoopbackDashboardOptions
                   {
                       Port = port,
                       ReadOnly = true,
                       TokenFilePath = tokenPath,
                       ProcessorCountOverride = 4
                   }
               ))
        {
            Assert.True(readOnlyService.Start());
            var token = (await File.ReadAllTextAsync(tokenPath)).Trim();

            using var client = CreateClient(port);
            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/admin/reload-data");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var res = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        }

        var rwPort = GetFreeLoopbackPort();
        var rwTokenPath = Path.Combine(_tempDir, "reload-rw.token");
        var currentState = WorldState.Saving;
        var loopPostedCount = 0;
        var reloadInvokedCount = 0;

        using var rwService = new LoopbackDashboardService(
            new LoopbackDashboardOptions
            {
                Port = rwPort,
                ReadOnly = false,
                TokenFilePath = rwTokenPath,
                ProcessorCountOverride = 4,
                WorldStateProvider = () => currentState,
                LoopPostAction = action =>
                {
                    Interlocked.Increment(ref loopPostedCount);
                    action();
                },
                ReloadAction = () =>
                {
                    Interlocked.Increment(ref reloadInvokedCount);
                    return new CatalogLoadResult
                    {
                        Success = true,
                        Generation = 7,
                        ArchetypeCount = 12,
                        RecipeCount = 8,
                        LootTableCount = 5,
                        ClosedGumps = 1
                    };
                }
            }
        );

        Assert.True(rwService.Start());
        var rwToken = (await File.ReadAllTextAsync(rwTokenPath)).Trim();
        using var rwClient = CreateClient(rwPort);

        // Saving -> 503
        using (var savingReq = new HttpRequestMessage(HttpMethod.Post, "/api/admin/reload-data"))
        {
            savingReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", rwToken);
            using var savingRes = await rwClient.SendAsync(savingReq);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, savingRes.StatusCode);
        }

        // PendingSave -> 503
        currentState = WorldState.PendingSave;
        using (var pendingReq = new HttpRequestMessage(HttpMethod.Post, "/api/admin/reload-data"))
        {
            pendingReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", rwToken);
            using var pendingRes = await rwClient.SendAsync(pendingReq);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, pendingRes.StatusCode);
        }

        // Running -> 200 marshaled through loopPostAction
        currentState = WorldState.Running;
        using (var okReq = new HttpRequestMessage(HttpMethod.Post, "/api/admin/reload-data"))
        {
            okReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", rwToken);
            using var okRes = await rwClient.SendAsync(okReq);
            Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);

            var json = await okRes.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            Assert.True(doc.RootElement.GetProperty("success").GetBoolean());
            Assert.Equal(7, doc.RootElement.GetProperty("generation").GetInt64());
        }

        Assert.Equal(1, loopPostedCount);
        Assert.Equal(1, reloadInvokedCount);
    }

    [Fact]
    public async Task BodyCap_Returns413_ForContentLengthAndChunkedBodies()
    {
        var port = GetFreeLoopbackPort();
        var tokenPath = Path.Combine(_tempDir, "bodycap.token");

        using var service = new LoopbackDashboardService(
            new LoopbackDashboardOptions
            {
                Port = port,
                ReadOnly = false,
                TokenFilePath = tokenPath,
                ProcessorCountOverride = 4,
                WorldStateProvider = static () => WorldState.Running,
                ReloadAction = static () => new CatalogLoadResult { Success = true },
                LoopPostAction = static action => action()
            }
        );

        Assert.True(service.Start());
        var token = (await File.ReadAllTextAsync(tokenPath)).Trim();
        using var client = CreateClient(port);

        var oversized = new string('A', LoopbackDashboardService.MaxRequestBodyBytes + 64);

        // Explicit Content-Length > 16 KB
        using (var clReq = new HttpRequestMessage(HttpMethod.Post, "/api/admin/reload-data"))
        {
            clReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            clReq.Content = new StringContent(oversized, Encoding.UTF8, "application/json");
            using var clRes = await client.SendAsync(clReq);
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, clRes.StatusCode);
        }

        // Chunked transfer encoding (no Content-Length) > 16 KB
        using (var chunkedReq = new HttpRequestMessage(HttpMethod.Post, "/api/admin/reload-data"))
        {
            chunkedReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            chunkedReq.Headers.TransferEncodingChunked = true;
            chunkedReq.Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(oversized)));
            using var chunkedRes = await client.SendAsync(chunkedReq);
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, chunkedRes.StatusCode);
        }
    }

    [Fact]
    public async Task ConcurrencyCap_Returns503OnFifthRequest_AndTimeoutReleasesPermit()
    {
        var port = GetFreeLoopbackPort();
        var tokenPath = Path.Combine(_tempDir, "concurrency.token");
        var entered = new CountdownEvent(LoopbackDashboardService.MaxConcurrentRequests);
        var releaseGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var holdEnabled = 1;

        using var service = new LoopbackDashboardService(
            new LoopbackDashboardOptions
            {
                Port = port,
                TokenFilePath = tokenPath,
                ProcessorCountOverride = 4,
                RequestTimeoutMs = 500,
                TestRequestGate = async (_, ct) =>
                {
                    if (Volatile.Read(ref holdEnabled) == 1)
                    {
                        entered.Signal();
                        await releaseGate.Task.WaitAsync(ct).ConfigureAwait(false);
                    }
                }
            }
        );

        service.PublishSnapshot(DashboardSnapshot.Capture());
        Assert.True(service.Start());
        var token = (await File.ReadAllTextAsync(tokenPath)).Trim();
        using var client = CreateClient(port);

        var inFlight = new Task<HttpResponseMessage>[LoopbackDashboardService.MaxConcurrentRequests];
        for (var i = 0; i < inFlight.Length; i++)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, "/api/health");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            inFlight[i] = client.SendAsync(req);
        }

        Assert.True(entered.Wait(TimeSpan.FromSeconds(3)), "Expected 4 concurrent requests to enter handler.");

        // 5th concurrent request must immediately receive 503
        using (var fifthReq = new HttpRequestMessage(HttpMethod.Get, "/api/health"))
        {
            fifthReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var fifthRes = await client.SendAsync(fifthReq);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, fifthRes.StatusCode);
        }

        // Let the 4 held requests hit the 500 ms timeout and verify permits are released cleanly
        var responses = await Task.WhenAll(inFlight);
        foreach (var res in responses)
        {
            Assert.Equal(HttpStatusCode.RequestTimeout, res.StatusCode);
            res.Dispose();
        }

        // Disable hold and verify subsequent request succeeds (zero leaked SemaphoreSlim permits)
        Volatile.Write(ref holdEnabled, 0);
        using var afterReq = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        afterReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var afterRes = await client.SendAsync(afterReq);
        Assert.Equal(HttpStatusCode.OK, afterRes.StatusCode);
    }

    [Fact]
    public async Task SlowBodyRequests_AbortOnTimeout_AndReleaseConcurrencyPermits()
    {
        var port = GetFreeLoopbackPort();
        var tokenPath = Path.Combine(_tempDir, "slowbody.token");

        using var service = new LoopbackDashboardService(
            new LoopbackDashboardOptions
            {
                Port = port,
                ReadOnly = false,
                TokenFilePath = tokenPath,
                ProcessorCountOverride = 4,
                RequestTimeoutMs = 350,
                WorldStateProvider = static () => WorldState.Running,
                ReloadAction = static () => new CatalogLoadResult { Success = true },
                LoopPostAction = static action => action()
            }
        );

        service.PublishSnapshot(DashboardSnapshot.Capture());
        Assert.True(service.Start());
        var token = (await File.ReadAllTextAsync(tokenPath)).Trim();

        // Open 4 raw TCP connections sending headers with Content-Length: 100 and no body bytes
        var sockets = new TcpClient[LoopbackDashboardService.MaxConcurrentRequests];
        try
        {
            var rawHeaders = Encoding.ASCII.GetBytes(
                $"POST /api/admin/reload-data HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\nAuthorization: Bearer {token}\r\nContent-Length: 100\r\n\r\n"
            );

            for (var i = 0; i < sockets.Length; i++)
            {
                var tcp = new TcpClient();
                await tcp.ConnectAsync(IPAddress.Loopback, port);
                var stream = tcp.GetStream();
                await stream.WriteAsync(rawHeaders);
                await stream.FlushAsync();
                sockets[i] = tcp;
            }

            // Wait just past the 350 ms timeout so all 4 stalled reads abort and release permits
            var sw = Stopwatch.StartNew();
            using var client = CreateClient(port);
            HttpStatusCode lastStatus = HttpStatusCode.ServiceUnavailable;
            while (sw.ElapsedMilliseconds < 2500)
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, "/api/health");
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var res = await client.SendAsync(req);
                lastStatus = res.StatusCode;
                if (lastStatus == HttpStatusCode.OK)
                {
                    break;
                }

                await Task.Delay(50);
            }

            Assert.Equal(HttpStatusCode.OK, lastStatus);
        }
        finally
        {
            foreach (var tcp in sockets)
            {
                tcp?.Dispose();
            }
        }
    }

    [Fact]
    public async Task TimedOutAdminReload_SkipsStaleExecution_AndEnforcesMaxPendingMutations()
    {
        var port = GetFreeLoopbackPort();
        var tokenPath = Path.Combine(_tempDir, "reload-timeout.token");
        var queuedCallbacks = new ConcurrentQueue<Action>();
        var reloadExecutions = 0;

        using var service = new LoopbackDashboardService(
            new LoopbackDashboardOptions
            {
                Port = port,
                ReadOnly = false,
                TokenFilePath = tokenPath,
                ProcessorCountOverride = 4,
                RequestTimeoutMs = 200,
                WorldStateProvider = static () => WorldState.Running,
                LoopPostAction = action => queuedCallbacks.Enqueue(action),
                ReloadAction = () =>
                {
                    Interlocked.Increment(ref reloadExecutions);
                    return new CatalogLoadResult { Success = true, Generation = 9 };
                }
            }
        );

        Assert.True(service.Start());
        var token = (await File.ReadAllTextAsync(tokenPath)).Trim();
        using var client = CreateClient(port);

        // Two requests queue onto the loop and time out with 504 while callbacks remain unexecuted
        for (var i = 0; i < LoopbackDashboardService.MaxPendingAdminMutations; i++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/admin/reload-data");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var res = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.GatewayTimeout, res.StatusCode);
        }

        Assert.Equal(LoopbackDashboardService.MaxPendingAdminMutations, queuedCallbacks.Count);

        // 3rd request must be rejected with 503 because MaxPendingAdminMutations (2) are still queued on loop
        using (var thirdReq = new HttpRequestMessage(HttpMethod.Post, "/api/admin/reload-data"))
        {
            thirdReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var thirdRes = await client.SendAsync(thirdReq);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, thirdRes.StatusCode);
        }

        // Drain abandoned callbacks on loop: reload action must NOT run, and queue slots must free up
        while (queuedCallbacks.TryDequeue(out var cb))
        {
            cb();
        }

        Assert.Equal(0, Volatile.Read(ref reloadExecutions));

        // Next reload executes cleanly when drained promptly
        var nextTask = Task.Run(async () =>
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/admin/reload-data");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await client.SendAsync(req);
        });

        var waitSw = Stopwatch.StartNew();
        while (waitSw.ElapsedMilliseconds < 2000)
        {
            if (queuedCallbacks.TryDequeue(out var cb))
            {
                cb();
                break;
            }

            await Task.Delay(10);
        }

        using var nextRes = await nextTask;
        Assert.Equal(HttpStatusCode.OK, nextRes.StatusCode);
        Assert.Equal(1, Volatile.Read(ref reloadExecutions));
    }

    [Fact]
    public void SnapshotCapture_MeasuresUnderHalfMillisecond_AndContainsNoGameEntityReferences()
    {
        for (var i = 0; i < 64; i++)
        {
            DashboardSnapshot.RecordNotableDrop($"Player{i}", $"Relic #{i}", "Loot", "Dungeon");
        }

        // Warmup JIT
        _ = DashboardSnapshot.Capture();

        var totalMs = 0.0;
        var maxMs = 0.0;
        const int iterations = 20;
        DashboardSnapshot last = null;

        for (var i = 0; i < iterations; i++)
        {
            last = DashboardSnapshot.Capture();
            totalMs += last.SnapshotBuildMs;
            if (last.SnapshotBuildMs > maxMs)
            {
                maxMs = last.SnapshotBuildMs;
            }
        }

        var avgMs = totalMs / iterations;
        _output.WriteLine($"DashboardSnapshot.Capture() avg={avgMs:F4} ms, max={maxMs:F4} ms over {iterations} runs");

        Assert.NotNull(last);
        Assert.Equal(DashboardSnapshot.MaxRecentDrops, last.RecentDrops.Length);
        Assert.True(avgMs <= 0.5, $"Expected average on-loop snapshot build <= 0.5 ms, measured {avgMs:F4} ms.");

        // Verify DTO types hold zero Mobile, Item, or NetState references
        var forbiddenTypes = new[] { typeof(Mobile), typeof(Item), typeof(Server.Network.NetState) };
        var snapshotTypes = new[]
        {
            typeof(DashboardSnapshot),
            typeof(DashboardWorldStatusDto),
            typeof(DashboardPlayerDto),
            typeof(DashboardDropDto)
        };

        foreach (var type in snapshotTypes)
        {
            foreach (var prop in type.GetProperties())
            {
                foreach (var forbidden in forbiddenTypes)
                {
                    Assert.False(
                        forbidden.IsAssignableFrom(prop.PropertyType),
                        $"Property {type.Name}.{prop.Name} must not reference {forbidden.Name}."
                    );
                }
            }
        }
    }

    private static HttpClient CreateClient(int port) =>
        new(new HttpClientHandler { UseCookies = false })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{port}"),
            Timeout = TimeSpan.FromSeconds(5)
        };

    private static int GetFreeLoopbackPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task<int> SendRawHttpStatusAsync(int port, string rawRequest)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, port);
        await using var stream = tcp.GetStream();

        var bytes = Encoding.ASCII.GetBytes(rawRequest);
        await stream.WriteAsync(bytes);
        await stream.FlushAsync();

        var buffer = new byte[512];
        var read = await stream.ReadAsync(buffer);
        var responseText = Encoding.ASCII.GetString(buffer, 0, read);
        var firstLine = responseText.Split("\r\n", StringSplitOptions.None)[0];
        var parts = firstLine.Split(' ');
        return parts.Length >= 2 && int.TryParse(parts[1], out var code) ? code : -1;
    }
}
