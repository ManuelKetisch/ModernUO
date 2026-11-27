using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Server.Engines.DataDriven;
using Server.Logging;

namespace Server.Engines.WebDashboard;

public sealed class LoopbackDashboardOptions
{
    public int Port { get; init; } = LoopbackDashboardService.DefaultPort;

    public bool ReadOnly { get; init; } = true;

    public bool BindIpv6Loopback { get; init; }

    public string TokenFilePath { get; init; }

    public int? ProcessorCountOverride { get; init; }

    public Func<WorldState> WorldStateProvider { get; init; }

    public Func<CatalogLoadResult> ReloadAction { get; init; }

    public Action<Action> LoopPostAction { get; init; }

    public int RequestTimeoutMs { get; init; } = LoopbackDashboardService.RequestTimeoutMs;

    internal Func<string, CancellationToken, Task> TestRequestGate { get; init; }
}

/// <summary>
/// Opt-in local loopback (<c>127.0.0.1</c>) operational web dashboard backed by <see cref="HttpListener"/>.
/// HTTP worker threads read only an immutable <see cref="DashboardSnapshot"/> via <see cref="Volatile.Read{T}"/>
/// and marshal admin reloads back to the main game loop via <see cref="Core.LoopContext"/>.
/// </summary>
public sealed class LoopbackDashboardService : IDisposable
{
    public const int DefaultPort = 2599;
    public const int MinPort = 1024;
    public const int MaxPort = 65535;
    public const int MaxRequestBodyBytes = 16384;
    public const int MaxConcurrentRequests = 4;
    public const int MaxPendingAdminMutations = 2;
    public const int RequestTimeoutMs = 2000;
    public const int ErrorWriteTimeoutMs = 500;
    public const string SessionCookieName = "britannia_dash";

    private static readonly ILogger _logger = LogFactory.GetLogger(typeof(LoopbackDashboardService));

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    private static readonly byte[] _busyErrorBytes = Encoding.UTF8.GetBytes("{\"error\":\"server_busy\"}");
    private static readonly byte[] _unauthorizedBytes = Encoding.UTF8.GetBytes("{\"error\":\"unauthorized\"}");
    private static readonly byte[] _forbiddenBytes = Encoding.UTF8.GetBytes("{\"error\":\"forbidden\"}");
    private static readonly byte[] _readOnlyBytes = Encoding.UTF8.GetBytes("{\"error\":\"read_only_mode\"}");
    private static readonly byte[] _saveInProgressBytes = Encoding.UTF8.GetBytes("{\"error\":\"world_save_in_progress\"}");
    private static readonly byte[] _adminQueueFullBytes = Encoding.UTF8.GetBytes("{\"error\":\"admin_queue_full\"}");
    private static readonly byte[] _payloadTooLargeBytes = Encoding.UTF8.GetBytes("{\"error\":\"payload_too_large\"}");
    private static readonly byte[] _notFoundBytes = Encoding.UTF8.GetBytes("{\"error\":\"not_found\"}");
    private static readonly byte[] _methodNotAllowedBytes = Encoding.UTF8.GetBytes("{\"error\":\"method_not_allowed\"}");
    private static readonly byte[] _timeoutBytes = Encoding.UTF8.GetBytes("{\"error\":\"request_timeout\"}");
    private static readonly byte[] _gatewayTimeoutBytes = Encoding.UTF8.GetBytes("{\"error\":\"loop_timeout\"}");
    private static readonly byte[] _internalErrorBytes = Encoding.UTF8.GetBytes("{\"error\":\"internal_error\"}");
    private static readonly byte[] _sessionOkBytes = Encoding.UTF8.GetBytes("{\"authenticated\":true}");

    private static bool _eventsRegistered;
    private static LoopbackDashboardService _defaultInstance;
    private static TimerExecutionToken _snapshotTimer;
    private static CancellationTokenRegistration _closingRegistration;

    private readonly LoopbackDashboardOptions _options;
    private readonly int _port;
    private readonly string _tokenFilePath;
    private readonly string _allowedIpv4Host;
    private readonly string _allowedIpv4Origin;
    private readonly string _allowedIpv6Host;
    private readonly string _allowedIpv6Origin;
    private readonly Func<WorldState> _worldStateProvider;
    private readonly Func<CatalogLoadResult> _reloadAction;
    private readonly Action<Action> _loopPostAction;
    private readonly SemaphoreSlim _concurrencyGate = new(MaxConcurrentRequests, MaxConcurrentRequests);
    private readonly ManualResetEventSlim _inFlightIdleEvent = new(true);

    private HttpListener _listener;
    private CancellationTokenSource _cts;
    private Task _acceptLoopTask;
    private DashboardSnapshot _snapshot = DashboardSnapshot.Empty;
    private byte[] _bearerTokenUtf8;
    private byte[] _sessionTokenUtf8;
    private string _sessionTokenString;
    private int _inFlightRequests;
    private int _pendingAdminMutations;
    private int _running;
    private int _disposed;

    public LoopbackDashboardService(LoopbackDashboardOptions options = null)
    {
        _options = options ?? new LoopbackDashboardOptions();
        _port = ValidatePort(_options.Port);
        _tokenFilePath = string.IsNullOrWhiteSpace(_options.TokenFilePath)
            ? DefaultTokenFilePath
            : _options.TokenFilePath;
        _allowedIpv4Host = $"127.0.0.1:{_port}";
        _allowedIpv4Origin = $"http://127.0.0.1:{_port}";
        _allowedIpv6Host = $"[::1]:{_port}";
        _allowedIpv6Origin = $"http://[::1]:{_port}";
        _worldStateProvider = _options.WorldStateProvider ?? (static () => World.WorldState);
        _reloadAction = _options.ReloadAction ?? (static () => BritanniaDataCatalog.TryReload());
        _loopPostAction = _options.LoopPostAction ?? (static action => Core.LoopContext.Post(action));
    }

    public static bool Enabled { get; private set; }

    public static int ConfiguredPort { get; private set; } = DefaultPort;

    public static bool ReadOnlyMode { get; private set; } = true;

    public static bool BindIpv6Loopback { get; private set; }

    public static string DefaultTokenFilePath => Path.Combine(Core.BaseDirectory, "temp", "dashboard.token");

    public static LoopbackDashboardService DefaultInstance => _defaultInstance;

    public int Port => _port;

    public bool ReadOnly => _options.ReadOnly;

    public string TokenFilePath => _tokenFilePath;

    public bool IsRunning => Volatile.Read(ref _running) == 1;

    public static void Configure()
    {
        Enabled = ServerConfiguration.GetOrUpdateSetting("dashboard.enabled", false);
        var rawPort = ServerConfiguration.GetOrUpdateSetting("dashboard.port", DefaultPort);
        ConfiguredPort = ValidatePort(rawPort);
        ReadOnlyMode = ServerConfiguration.GetOrUpdateSetting("dashboard.readOnly", true);
        BindIpv6Loopback = ServerConfiguration.GetOrUpdateSetting("dashboard.bindIpv6Loopback", false);

        if (!_eventsRegistered)
        {
            _eventsRegistered = true;
            EventSink.ServerStarted += OnServerStarted;
            EventSink.Shutdown += OnServerShutdown;
        }
    }

    public static int ValidatePort(int port)
    {
        if (port < MinPort || port > MaxPort)
        {
            _logger.Warning(
                "Invalid dashboard.port {Port}; must be within [{MinPort}..{MaxPort}]. Falling back to {DefaultPort}.",
                port,
                MinPort,
                MaxPort,
                DefaultPort
            );
            return DefaultPort;
        }

        return port;
    }

    public static bool IsAllowedLoopbackPrefix(string prefix)
    {
        if (string.IsNullOrWhiteSpace(prefix) || prefix.Contains('*') || prefix.Contains('+'))
        {
            return false;
        }

        if (!Uri.TryCreate(prefix, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        if (uri.Port < MinPort || uri.Port > MaxPort)
        {
            return false;
        }

        if (!string.Equals(uri.AbsolutePath, "/", StringComparison.Ordinal) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            return false;
        }

        return string.Equals(uri.Host, "127.0.0.1", StringComparison.Ordinal) ||
               string.Equals(uri.Host, "::1", StringComparison.Ordinal) ||
               string.Equals(uri.Host, "[::1]", StringComparison.Ordinal);
    }

    public static string[] BuildLoopbackPrefixes(int port, bool bindIpv6Loopback)
    {
        var validPort = ValidatePort(port);
        if (bindIpv6Loopback)
        {
            return [$"http://127.0.0.1:{validPort}/", $"http://[::1]:{validPort}/"];
        }

        return [$"http://127.0.0.1:{validPort}/"];
    }

    public void PublishSnapshot(DashboardSnapshot snapshot)
    {
        if (snapshot != null)
        {
            Volatile.Write(ref _snapshot, snapshot);
        }
    }

    public DashboardSnapshot GetCurrentSnapshot() => Volatile.Read(ref _snapshot);

    public bool Start()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            throw new ObjectDisposedException(nameof(LoopbackDashboardService));
        }

        var processorCount = _options.ProcessorCountOverride ?? Environment.ProcessorCount;
        if (processorCount <= 2)
        {
            _logger.Warning(
                "Loopback web dashboard not started: requires Environment.ProcessorCount > 2 (detected {ProcessorCount}).",
                processorCount
            );
            return false;
        }

        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
        {
            return true;
        }

        var prefixes = BuildLoopbackPrefixes(_port, _options.BindIpv6Loopback);
        foreach (var prefix in prefixes)
        {
            if (!IsAllowedLoopbackPrefix(prefix))
            {
                Interlocked.Exchange(ref _running, 0);
                throw new ArgumentException($"Non-loopback HTTP prefix is strictly forbidden: '{prefix}'.", nameof(prefixes));
            }
        }

        var bearerBytes = RandomNumberGenerator.GetBytes(32);
        var sessionBytes = RandomNumberGenerator.GetBytes(32);
        try
        {
            var bearerToken = Convert.ToHexString(bearerBytes).ToLowerInvariant();
            Volatile.Write(ref _bearerTokenUtf8, Encoding.UTF8.GetBytes(bearerToken));

            var sessionToken = Convert.ToHexString(sessionBytes).ToLowerInvariant();
            Volatile.Write(ref _sessionTokenString, sessionToken);
            Volatile.Write(ref _sessionTokenUtf8, Encoding.UTF8.GetBytes(sessionToken));

            WriteTokenFileAtomically(_tokenFilePath, bearerToken);

            _cts = new CancellationTokenSource();
            _listener = new HttpListener();
            foreach (var prefix in prefixes)
            {
                _listener.Prefixes.Add(prefix);
            }

            _listener.Start();
            _acceptLoopTask = Task.Run(() => AcceptLoopAsync(_cts.Token));

            _logger.Information(
                "Loopback web dashboard listening on http://127.0.0.1:{Port}/ (readOnly={ReadOnly}, ipv6Loopback={Ipv6Loopback}).",
                _port,
                _options.ReadOnly,
                _options.BindIpv6Loopback
            );
            return true;
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to start loopback web dashboard on port {Port}.", _port);
            Stop();
            return false;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bearerBytes);
            CryptographicOperations.ZeroMemory(sessionBytes);
        }
    }

    public void Stop()
    {
        Interlocked.Exchange(ref _running, 0);

        var oldBearer = Interlocked.Exchange(ref _bearerTokenUtf8, null);
        var oldSession = Interlocked.Exchange(ref _sessionTokenUtf8, null);
        Interlocked.Exchange(ref _sessionTokenString, null);

        try
        {
            _cts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        if (_listener != null)
        {
            try
            {
                if (_listener.IsListening)
                {
                    _listener.Stop();
                }

                _listener.Close();
            }
            catch (ObjectDisposedException)
            {
            }
            catch (HttpListenerException)
            {
            }

            _listener = null;
        }

        if (_acceptLoopTask != null)
        {
            try
            {
                _acceptLoopTask.Wait(TimeSpan.FromSeconds(2));
            }
            catch (AggregateException)
            {
            }
            catch (OperationCanceledException)
            {
            }

            _acceptLoopTask = null;
        }

        try
        {
            _inFlightIdleEvent.Wait(TimeSpan.FromMilliseconds(500));
        }
        catch (ObjectDisposedException)
        {
        }

        DeleteTokenFileUnconditionally(_tokenFilePath);

        if (oldBearer != null)
        {
            CryptographicOperations.ZeroMemory(oldBearer);
        }

        if (oldSession != null)
        {
            CryptographicOperations.ZeroMemory(oldSession);
        }

        try
        {
            _cts?.Dispose();
        }
        catch (ObjectDisposedException)
        {
        }

        _cts = null;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Stop();
        _inFlightIdleEvent.Dispose();
    }

    private static void OnServerStarted()
    {
        if (!Enabled)
        {
            return;
        }

        if (Environment.ProcessorCount <= 2)
        {
            _logger.Warning(
                "Loopback web dashboard disabled on startup: requires Environment.ProcessorCount > 2 (detected {ProcessorCount}).",
                Environment.ProcessorCount
            );
            return;
        }

        var service = new LoopbackDashboardService(
            new LoopbackDashboardOptions
            {
                Port = ConfiguredPort,
                ReadOnly = ReadOnlyMode,
                BindIpv6Loopback = BindIpv6Loopback,
                TokenFilePath = DefaultTokenFilePath
            }
        );

        service.PublishSnapshot(DashboardSnapshot.Capture());
        if (!service.Start())
        {
            service.Dispose();
            return;
        }

        _defaultInstance = service;
        _closingRegistration = Core.ClosingTokenSource.Token.Register(OnServerShutdown);

        Timer.StartTimer(
            TimeSpan.FromMilliseconds(750),
            TimeSpan.FromMilliseconds(750),
            OnSnapshotTimerTick,
            out _snapshotTimer
        );
    }

    private static void OnSnapshotTimerTick()
    {
        var instance = Volatile.Read(ref _defaultInstance);
        if (instance == null || !instance.IsRunning)
        {
            _snapshotTimer.Cancel();
            return;
        }

        instance.PublishSnapshot(DashboardSnapshot.Capture());
    }

    private static void OnServerShutdown()
    {
        var instance = Interlocked.Exchange(ref _defaultInstance, null);
        if (instance == null)
        {
            return;
        }

        // Only mutate the single-threaded timer wheel on Core.Thread; off-loop, OnSnapshotTimerTick self-cancels.
        if (Thread.CurrentThread == Core.Thread)
        {
            _snapshotTimer.Cancel();
        }

        _closingRegistration.Dispose();
        _closingRegistration = default;
        instance.Dispose();
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                var listener = _listener;
                if (listener == null || !listener.IsListening)
                {
                    break;
                }

                context = await listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (HttpListenerException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (InvalidOperationException)
            {
                break;
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested)
                {
                    _logger.Warning(ex, "Loopback web dashboard accept loop encountered an error.");
                }

                break;
            }

            if (!_concurrencyGate.Wait(0))
            {
                _ = Task.Run(() => RejectBusyAsync(context, ct));
                continue;
            }

            if (Interlocked.Increment(ref _inFlightRequests) == 1)
            {
                _inFlightIdleEvent.Reset();
            }

            _ = Task.Run(() => HandleRequestWithGateAsync(context, ct));
        }
    }

    private static async Task RejectBusyAsync(HttpListenerContext context, CancellationToken shutdownCt)
    {
        try
        {
            using var writeCts = CreateErrorWriteCts(shutdownCt);
            ApplySecurityHeaders(context.Response, isHtml: false);
            await WriteBytesAsync(
                context.Response,
                HttpStatusCode.ServiceUnavailable,
                "application/json; charset=utf-8",
                _busyErrorBytes,
                writeCts.Token
            ).ConfigureAwait(false);
        }
        catch
        {
            SafeAbortResponse(context.Response);
        }
    }

    private async Task HandleRequestWithGateAsync(HttpListenerContext context, CancellationToken shutdownCt)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(shutdownCt);
            timeoutCts.CancelAfter(_options.RequestTimeoutMs);
            await HandleRequestAsync(context, timeoutCts.Token, shutdownCt).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!shutdownCt.IsCancellationRequested)
        {
            try
            {
                using var writeCts = CreateErrorWriteCts(shutdownCt);
                ApplySecurityHeaders(context.Response, isHtml: false);
                await WriteBytesAsync(
                    context.Response,
                    HttpStatusCode.RequestTimeout,
                    "application/json; charset=utf-8",
                    _timeoutBytes,
                    writeCts.Token
                ).ConfigureAwait(false);
            }
            catch
            {
                SafeAbortResponse(context.Response);
            }
        }
        catch (Exception ex) when (ex is IOException or HttpListenerException or ObjectDisposedException)
        {
            // Expected when a timed-out or shutting-down socket is aborted mid-read/write.
            SafeAbortResponse(context.Response);
        }
        catch (Exception ex)
        {
            if (!shutdownCt.IsCancellationRequested)
            {
                _logger.Warning(ex, "Unhandled error while serving loopback dashboard request.");
            }

            try
            {
                using var writeCts = CreateErrorWriteCts(shutdownCt);
                ApplySecurityHeaders(context.Response, isHtml: false);
                await WriteBytesAsync(
                    context.Response,
                    HttpStatusCode.InternalServerError,
                    "application/json; charset=utf-8",
                    _internalErrorBytes,
                    writeCts.Token
                ).ConfigureAwait(false);
            }
            catch
            {
                SafeAbortResponse(context.Response);
            }
        }
        finally
        {
            _concurrencyGate.Release();
            if (Interlocked.Decrement(ref _inFlightRequests) == 0)
            {
                try
                {
                    _inFlightIdleEvent.Set();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }
    }

    private async Task HandleRequestAsync(
        HttpListenerContext context,
        CancellationToken requestCt,
        CancellationToken shutdownCt
    )
    {
        var request = context.Request;
        var response = context.Response;
        var path = request.Url?.AbsolutePath ?? "/";
        var method = request.HttpMethod ?? "GET";
        var isApiPath = path.StartsWith("/api/", StringComparison.Ordinal);

        if (!ValidateHostAndOriginHeaders(request, isApiPath, out var hasValidSameOrigin))
        {
            ApplySecurityHeaders(response, isHtml: false);
            await WriteBytesAsync(
                response,
                HttpStatusCode.Forbidden,
                "application/json; charset=utf-8",
                _forbiddenBytes,
                requestCt
            ).ConfigureAwait(false);
            return;
        }

        if (_options.TestRequestGate != null)
        {
            await _options.TestRequestGate(path, requestCt).ConfigureAwait(false);
        }

        if (string.Equals(path, "/", StringComparison.Ordinal))
        {
            if (!string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase))
            {
                ApplySecurityHeaders(response, isHtml: false);
                await WriteBytesAsync(
                    response,
                    HttpStatusCode.MethodNotAllowed,
                    "application/json; charset=utf-8",
                    _methodNotAllowedBytes,
                    requestCt
                ).ConfigureAwait(false);
                return;
            }

            ApplySecurityHeaders(response, isHtml: true);
            await WriteBytesAsync(
                response,
                HttpStatusCode.OK,
                "text/html; charset=utf-8",
                DashboardUiAssets.IndexHtmlBytes,
                requestCt
            ).ConfigureAwait(false);
            return;
        }

        ApplySecurityHeaders(response, isHtml: false);

        if (string.Equals(path, "/api/auth/session", StringComparison.Ordinal))
        {
            await HandleAuthSessionAsync(request, response, method, requestCt).ConfigureAwait(false);
            return;
        }

        if (!isApiPath)
        {
            await WriteBytesAsync(
                response,
                HttpStatusCode.NotFound,
                "application/json; charset=utf-8",
                _notFoundBytes,
                requestCt
            ).ConfigureAwait(false);
            return;
        }

        var authKind = AuthenticateRequest(request);
        if (authKind == AuthKind.None)
        {
            await WriteBytesAsync(
                response,
                HttpStatusCode.Unauthorized,
                "application/json; charset=utf-8",
                _unauthorizedBytes,
                requestCt
            ).ConfigureAwait(false);
            return;
        }

        var isReadOnlyMethod = string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(method, "HEAD", StringComparison.OrdinalIgnoreCase);
        if (!isReadOnlyMethod && authKind == AuthKind.Cookie && !hasValidSameOrigin)
        {
            await WriteBytesAsync(
                response,
                HttpStatusCode.Forbidden,
                "application/json; charset=utf-8",
                _forbiddenBytes,
                requestCt
            ).ConfigureAwait(false);
            return;
        }

        if (request.HasEntityBody || request.ContentLength64 > 0)
        {
            var (_, tooLarge) = await TryReadBoundedBodyAsync(request, response, requestCt).ConfigureAwait(false);
            if (tooLarge)
            {
                await WriteBytesAsync(
                    response,
                    HttpStatusCode.RequestEntityTooLarge,
                    "application/json; charset=utf-8",
                    _payloadTooLargeBytes,
                    requestCt
                ).ConfigureAwait(false);
                return;
            }
        }

        switch (path)
        {
            case "/api/health":
                if (!string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase))
                {
                    await WriteBytesAsync(
                        response,
                        HttpStatusCode.MethodNotAllowed,
                        "application/json; charset=utf-8",
                        _methodNotAllowedBytes,
                        requestCt
                    ).ConfigureAwait(false);
                    return;
                }

                await HandleHealthAsync(response, requestCt).ConfigureAwait(false);
                return;

            case "/api/world/status":
                if (!string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase))
                {
                    await WriteBytesAsync(
                        response,
                        HttpStatusCode.MethodNotAllowed,
                        "application/json; charset=utf-8",
                        _methodNotAllowedBytes,
                        requestCt
                    ).ConfigureAwait(false);
                    return;
                }

                await HandleWorldStatusAsync(response, requestCt).ConfigureAwait(false);
                return;

            case "/api/players":
                if (!string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase))
                {
                    await WriteBytesAsync(
                        response,
                        HttpStatusCode.MethodNotAllowed,
                        "application/json; charset=utf-8",
                        _methodNotAllowedBytes,
                        requestCt
                    ).ConfigureAwait(false);
                    return;
                }

                await HandlePlayersAsync(response, requestCt).ConfigureAwait(false);
                return;

            case "/api/drops/recent":
                if (!string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase))
                {
                    await WriteBytesAsync(
                        response,
                        HttpStatusCode.MethodNotAllowed,
                        "application/json; charset=utf-8",
                        _methodNotAllowedBytes,
                        requestCt
                    ).ConfigureAwait(false);
                    return;
                }

                await HandleRecentDropsAsync(response, requestCt).ConfigureAwait(false);
                return;

            case "/api/admin/reload-data":
                if (!string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase))
                {
                    await WriteBytesAsync(
                        response,
                        HttpStatusCode.MethodNotAllowed,
                        "application/json; charset=utf-8",
                        _methodNotAllowedBytes,
                        requestCt
                    ).ConfigureAwait(false);
                    return;
                }

                await HandleAdminReloadDataAsync(response, requestCt, shutdownCt).ConfigureAwait(false);
                return;

            default:
                await WriteBytesAsync(
                    response,
                    HttpStatusCode.NotFound,
                    "application/json; charset=utf-8",
                    _notFoundBytes,
                    requestCt
                ).ConfigureAwait(false);
                return;
        }
    }

    private async Task HandleAuthSessionAsync(
        HttpListenerRequest request,
        HttpListenerResponse response,
        string method,
        CancellationToken ct
    )
    {
        if (!string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase))
        {
            await WriteBytesAsync(
                response,
                HttpStatusCode.MethodNotAllowed,
                "application/json; charset=utf-8",
                _methodNotAllowedBytes,
                ct
            ).ConfigureAwait(false);
            return;
        }

        var (bodyBytes, tooLarge) = await TryReadBoundedBodyAsync(request, response, ct).ConfigureAwait(false);
        if (tooLarge)
        {
            await WriteBytesAsync(
                response,
                HttpStatusCode.RequestEntityTooLarge,
                "application/json; charset=utf-8",
                _payloadTooLargeBytes,
                ct
            ).ConfigureAwait(false);
            return;
        }

        var authenticated = IsValidBearerHeader(request.Headers["Authorization"]);
        if (!authenticated && bodyBytes.Length > 0)
        {
            authenticated = IsValidTokenJsonBody(bodyBytes);
        }

        var sessionToken = Volatile.Read(ref _sessionTokenString);
        if (!authenticated || string.IsNullOrEmpty(sessionToken))
        {
            await WriteBytesAsync(
                response,
                HttpStatusCode.Unauthorized,
                "application/json; charset=utf-8",
                _unauthorizedBytes,
                ct
            ).ConfigureAwait(false);
            return;
        }

        response.Headers.Add(
            "Set-Cookie",
            $"{SessionCookieName}={sessionToken}; HttpOnly; SameSite=Strict; Path=/"
        );

        await WriteBytesAsync(
            response,
            HttpStatusCode.OK,
            "application/json; charset=utf-8",
            _sessionOkBytes,
            ct
        ).ConfigureAwait(false);
    }

    private async Task HandleHealthAsync(HttpListenerResponse response, CancellationToken ct)
    {
        var snapshot = Volatile.Read(ref _snapshot);
        var payload = JsonSerializer.SerializeToUtf8Bytes(
            new HealthResponseDto(
                "ok",
                snapshot.UptimeSeconds,
                snapshot.WorldState,
                snapshot.SnapshotBuildMs,
                _options.ReadOnly
            ),
            _jsonOptions
        );

        await WriteBytesAsync(response, HttpStatusCode.OK, "application/json; charset=utf-8", payload, ct)
            .ConfigureAwait(false);
    }

    private async Task HandleWorldStatusAsync(HttpListenerResponse response, CancellationToken ct)
    {
        var snapshot = Volatile.Read(ref _snapshot);
        var payload = JsonSerializer.SerializeToUtf8Bytes(snapshot.WorldStatus, _jsonOptions);
        await WriteBytesAsync(response, HttpStatusCode.OK, "application/json; charset=utf-8", payload, ct)
            .ConfigureAwait(false);
    }

    private async Task HandlePlayersAsync(HttpListenerResponse response, CancellationToken ct)
    {
        var snapshot = Volatile.Read(ref _snapshot);
        var payload = JsonSerializer.SerializeToUtf8Bytes(snapshot.Players, _jsonOptions);
        await WriteBytesAsync(response, HttpStatusCode.OK, "application/json; charset=utf-8", payload, ct)
            .ConfigureAwait(false);
    }

    private async Task HandleRecentDropsAsync(HttpListenerResponse response, CancellationToken ct)
    {
        var snapshot = Volatile.Read(ref _snapshot);
        var payload = JsonSerializer.SerializeToUtf8Bytes(snapshot.RecentDrops, _jsonOptions);
        await WriteBytesAsync(response, HttpStatusCode.OK, "application/json; charset=utf-8", payload, ct)
            .ConfigureAwait(false);
    }

    private async Task HandleAdminReloadDataAsync(
        HttpListenerResponse response,
        CancellationToken requestCt,
        CancellationToken shutdownCt
    )
    {
        if (_options.ReadOnly)
        {
            await WriteBytesAsync(
                response,
                HttpStatusCode.Forbidden,
                "application/json; charset=utf-8",
                _readOnlyBytes,
                requestCt
            ).ConfigureAwait(false);
            return;
        }

        if (IsSaveInProgress(_worldStateProvider()))
        {
            await WriteBytesAsync(
                response,
                HttpStatusCode.ServiceUnavailable,
                "application/json; charset=utf-8",
                _saveInProgressBytes,
                requestCt
            ).ConfigureAwait(false);
            return;
        }

        if (Interlocked.Increment(ref _pendingAdminMutations) > MaxPendingAdminMutations)
        {
            Interlocked.Decrement(ref _pendingAdminMutations);
            await WriteBytesAsync(
                response,
                HttpStatusCode.ServiceUnavailable,
                "application/json; charset=utf-8",
                _adminQueueFullBytes,
                requestCt
            ).ConfigureAwait(false);
            return;
        }

        var tcs = new TaskCompletionSource<AdminReloadOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        var abandoned = 0;

        try
        {
            _loopPostAction(() =>
            {
                try
                {
                    if (Volatile.Read(ref abandoned) != 0 || shutdownCt.IsCancellationRequested)
                    {
                        return;
                    }

                    if (IsSaveInProgress(_worldStateProvider()))
                    {
                        tcs.TrySetResult(new AdminReloadOutcome(true, null, null));
                        return;
                    }

                    var reloadResult = _reloadAction();
                    tcs.TrySetResult(new AdminReloadOutcome(false, reloadResult, null));
                }
                catch (Exception ex)
                {
                    if (Volatile.Read(ref abandoned) != 0)
                    {
                        _logger.Warning(ex, "Abandoned admin reload callback threw an exception.");
                    }

                    tcs.TrySetResult(new AdminReloadOutcome(false, null, ex));
                }
                finally
                {
                    Interlocked.Decrement(ref _pendingAdminMutations);
                }
            });
        }
        catch
        {
            Interlocked.Decrement(ref _pendingAdminMutations);
            throw;
        }

        AdminReloadOutcome outcome;
        try
        {
            outcome = await tcs.Task.WaitAsync(requestCt).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!shutdownCt.IsCancellationRequested)
        {
            Volatile.Write(ref abandoned, 1);
            using var writeCts = CreateErrorWriteCts(shutdownCt);
            await WriteBytesAsync(
                response,
                HttpStatusCode.GatewayTimeout,
                "application/json; charset=utf-8",
                _gatewayTimeoutBytes,
                writeCts.Token
            ).ConfigureAwait(false);
            return;
        }
        catch (OperationCanceledException)
        {
            Volatile.Write(ref abandoned, 1);
            throw;
        }

        if (outcome.Error != null)
        {
            _logger.Warning(outcome.Error, "Admin reload-data callback failed on main game loop.");
            await WriteBytesAsync(
                response,
                HttpStatusCode.InternalServerError,
                "application/json; charset=utf-8",
                _internalErrorBytes,
                requestCt
            ).ConfigureAwait(false);
            return;
        }

        if (outcome.SaveInProgress)
        {
            await WriteBytesAsync(
                response,
                HttpStatusCode.ServiceUnavailable,
                "application/json; charset=utf-8",
                _saveInProgressBytes,
                requestCt
            ).ConfigureAwait(false);
            return;
        }

        var result = outcome.Result;
        var payload = JsonSerializer.SerializeToUtf8Bytes(
            new ReloadResponseDto(
                result?.Success ?? false,
                result?.Generation ?? 0,
                result?.ArchetypeCount ?? 0,
                result?.RecipeCount ?? 0,
                result?.LootTableCount ?? 0,
                result?.ClosedGumps ?? 0,
                result?.Errors ?? []
            ),
            _jsonOptions
        );

        await WriteBytesAsync(response, HttpStatusCode.OK, "application/json; charset=utf-8", payload, requestCt)
            .ConfigureAwait(false);
    }

    private bool ValidateHostAndOriginHeaders(HttpListenerRequest request, bool isApiPath, out bool hasValidSameOrigin) =>
        ValidateHostAndOrigin(
            request.Headers["Host"],
            request.Headers["Origin"],
            request.Headers["Sec-Fetch-Site"],
            _allowedIpv4Host,
            _allowedIpv4Origin,
            _allowedIpv6Host,
            _allowedIpv6Origin,
            _options.BindIpv6Loopback,
            isApiPath,
            out hasValidSameOrigin
        );

    internal static bool ValidateHostAndOrigin(
        string host,
        string origin,
        string secFetchSite,
        int port,
        bool bindIpv6Loopback,
        out bool hasValidSameOrigin,
        bool isApiPath = true
    ) =>
        ValidateHostAndOrigin(
            host,
            origin,
            secFetchSite,
            $"127.0.0.1:{port}",
            $"http://127.0.0.1:{port}",
            $"[::1]:{port}",
            $"http://[::1]:{port}",
            bindIpv6Loopback,
            isApiPath,
            out hasValidSameOrigin
        );

    private static bool ValidateHostAndOrigin(
        string host,
        string origin,
        string secFetchSite,
        string allowedIpv4Host,
        string allowedIpv4Origin,
        string allowedIpv6Host,
        string allowedIpv6Origin,
        bool bindIpv6Loopback,
        bool isApiPath,
        out bool hasValidSameOrigin
    )
    {
        hasValidSameOrigin = false;

        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        var trimmedHost = host.Trim();
        var hostAllowed = string.Equals(trimmedHost, allowedIpv4Host, StringComparison.OrdinalIgnoreCase) ||
                          (bindIpv6Loopback &&
                           string.Equals(trimmedHost, allowedIpv6Host, StringComparison.OrdinalIgnoreCase));
        if (!hostAllowed)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(secFetchSite))
        {
            var trimmedSite = secFetchSite.Trim();
            if (isApiPath)
            {
                // RFC 6265 cookies are port-agnostic: reject same-site (another local port) and cross-site on /api/*.
                if (!string.Equals(trimmedSite, "same-origin", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(trimmedSite, "none", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
            else if (string.Equals(trimmedSite, "cross-site", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(origin))
        {
            var trimmedOrigin = origin.Trim();
            var originAllowed = string.Equals(trimmedOrigin, allowedIpv4Origin, StringComparison.OrdinalIgnoreCase) ||
                                (bindIpv6Loopback &&
                                 string.Equals(trimmedOrigin, allowedIpv6Origin, StringComparison.OrdinalIgnoreCase));
            if (!originAllowed)
            {
                return false;
            }

            hasValidSameOrigin = true;
        }

        return true;
    }

    private AuthKind AuthenticateRequest(HttpListenerRequest request)
    {
        if (IsValidBearerHeader(request.Headers["Authorization"]))
        {
            return AuthKind.Bearer;
        }

        var cookieValue = TryExtractSessionCookie(request);
        if (cookieValue != null && ConstantTimeEquals(Volatile.Read(ref _sessionTokenUtf8), cookieValue))
        {
            return AuthKind.Cookie;
        }

        return AuthKind.None;
    }

    private bool IsValidBearerHeader(string authHeader)
    {
        if (string.IsNullOrWhiteSpace(authHeader))
        {
            return false;
        }

        const string prefix = "Bearer ";
        if (!authHeader.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var candidate = authHeader[prefix.Length..].Trim();
        return ConstantTimeEquals(Volatile.Read(ref _bearerTokenUtf8), candidate);
    }

    private bool IsValidTokenJsonBody(byte[] bodyBytes)
    {
        try
        {
            using var doc = JsonDocument.Parse(bodyBytes);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("token", out var tokenProp) &&
                tokenProp.ValueKind == JsonValueKind.String)
            {
                var token = tokenProp.GetString();
                return ConstantTimeEquals(Volatile.Read(ref _bearerTokenUtf8), token);
            }
        }
        catch (JsonException)
        {
        }

        return false;
    }

    private static string TryExtractSessionCookie(HttpListenerRequest request)
    {
        var cookieHeader = request.Headers["Cookie"];
        if (string.IsNullOrWhiteSpace(cookieHeader))
        {
            return null;
        }

        var span = cookieHeader.AsSpan();
        while (!span.IsEmpty)
        {
            var semi = span.IndexOf(';');
            ReadOnlySpan<char> part;
            if (semi >= 0)
            {
                part = span[..semi];
                span = span[(semi + 1)..];
            }
            else
            {
                part = span;
                span = ReadOnlySpan<char>.Empty;
            }

            part = part.Trim();
            var eq = part.IndexOf('=');
            if (eq <= 0)
            {
                continue;
            }

            var name = part[..eq].Trim();
            if (name.Equals(SessionCookieName.AsSpan(), StringComparison.Ordinal))
            {
                return part[(eq + 1)..].Trim().ToString();
            }
        }

        return null;
    }

    private static bool ConstantTimeEquals(byte[] expectedUtf8, string candidate)
    {
        if (expectedUtf8 == null || expectedUtf8.Length == 0 || string.IsNullOrEmpty(candidate))
        {
            return false;
        }

        var candidateBytes = Encoding.UTF8.GetBytes(candidate);
        if (candidateBytes.Length != expectedUtf8.Length)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(expectedUtf8, candidateBytes);
    }

    private static bool IsSaveInProgress(WorldState state) =>
        state is WorldState.Saving or WorldState.PendingSave;

    private static CancellationTokenSource CreateErrorWriteCts(CancellationToken shutdownCt)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(shutdownCt);
        cts.CancelAfter(ErrorWriteTimeoutMs);
        return cts;
    }

    private static async Task<(byte[] Bytes, bool TooLarge)> TryReadBoundedBodyAsync(
        HttpListenerRequest request,
        HttpListenerResponse response,
        CancellationToken ct
    )
    {
        if (request.ContentLength64 > MaxRequestBodyBytes)
        {
            return ([], true);
        }

        if (!request.HasEntityBody)
        {
            return ([], false);
        }

        // Managed HttpRequestStream ignores CancellationToken on pending reads; abort response on timeout/shutdown.
        using var abortReg = ct.Register(static r => SafeAbortResponse((HttpListenerResponse)r), response);
        using var ms = new MemoryStream(
            request.ContentLength64 > 0 ? (int)Math.Min(request.ContentLength64, MaxRequestBodyBytes) : 256
        );
        var buffer = new byte[4096];
        var totalRead = 0;

        while (true)
        {
            var read = await request.InputStream.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            totalRead += read;
            if (totalRead > MaxRequestBodyBytes)
            {
                return ([], true);
            }

            ms.Write(buffer, 0, read);
        }

        return (ms.ToArray(), false);
    }

    private static void ApplySecurityHeaders(HttpListenerResponse response, bool isHtml)
    {
        response.Headers["Cache-Control"] = "no-store";
        response.Headers["X-Content-Type-Options"] = "nosniff";
        response.Headers["X-Frame-Options"] = "DENY";
        response.Headers["Referrer-Policy"] = "no-referrer";

        if (isHtml)
        {
            response.Headers["Content-Security-Policy"] = DashboardUiAssets.ContentSecurityPolicy;
        }
    }

    private static async Task WriteBytesAsync(
        HttpListenerResponse response,
        HttpStatusCode statusCode,
        string contentType,
        ReadOnlyMemory<byte> payload,
        CancellationToken ct
    )
    {
        // Managed HttpResponseStream ignores CancellationToken on pending writes; abort response on timeout/shutdown.
        using var abortReg = ct.Register(static r => SafeAbortResponse((HttpListenerResponse)r), response);
        response.StatusCode = (int)statusCode;
        response.ContentType = contentType;
        response.ContentLength64 = payload.Length;

        if (!payload.IsEmpty)
        {
            await response.OutputStream.WriteAsync(payload, ct).ConfigureAwait(false);
        }

        response.Close();
    }

    private static void SafeAbortResponse(HttpListenerResponse response)
    {
        try
        {
            response.Abort();
        }
        catch
        {
        }
    }

    private static void WriteTokenFileAtomically(string tokenFilePath, string token)
    {
        var directory = Path.GetDirectoryName(tokenFilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = Path.Combine(
            string.IsNullOrEmpty(directory) ? "." : directory,
            $".{Path.GetFileName(tokenFilePath)}.{Guid.NewGuid():N}.tmp"
        );

        var tokenBytes = Encoding.UTF8.GetBytes(token);
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                var fileOptions = new FileStreamOptions
                {
                    Mode = FileMode.CreateNew,
                    Access = FileAccess.Write,
                    Share = FileShare.None,
                    UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
                };

                using (var fs = new FileStream(tempPath, fileOptions))
                {
                    fs.Write(tokenBytes);
                    fs.Flush(true);
                }

                File.SetUnixFileMode(tempPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                File.Move(tempPath, tokenFilePath, overwrite: true);
                File.SetUnixFileMode(tokenFilePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            else
            {
                using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.Write(tokenBytes);
                    fs.Flush(true);
                }

                File.Move(tempPath, tokenFilePath, overwrite: true);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(tokenBytes);
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch
                {
                }
            }
        }
    }

    private static void DeleteTokenFileUnconditionally(string tokenFilePath)
    {
        if (string.IsNullOrWhiteSpace(tokenFilePath) || !File.Exists(tokenFilePath))
        {
            return;
        }

        try
        {
            File.Delete(tokenFilePath);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Failed to delete dashboard token file at {TokenFilePath}.", tokenFilePath);
        }
    }

    private enum AuthKind
    {
        None,
        Bearer,
        Cookie
    }

    private readonly record struct AdminReloadOutcome(bool SaveInProgress, CatalogLoadResult Result, Exception Error);

    private sealed record HealthResponseDto(
        [property: JsonPropertyName("status")] string Status,
        [property: JsonPropertyName("uptimeSeconds")] long UptimeSeconds,
        [property: JsonPropertyName("worldState")] string WorldState,
        [property: JsonPropertyName("snapshotBuildMs")] double SnapshotBuildMs,
        [property: JsonPropertyName("readOnly")] bool ReadOnly
    );

    private sealed record ReloadResponseDto(
        [property: JsonPropertyName("success")] bool Success,
        [property: JsonPropertyName("generation")] long Generation,
        [property: JsonPropertyName("archetypeCount")] int ArchetypeCount,
        [property: JsonPropertyName("recipeCount")] int RecipeCount,
        [property: JsonPropertyName("lootTableCount")] int LootTableCount,
        [property: JsonPropertyName("closedGumps")] int ClosedGumps,
        [property: JsonPropertyName("errors")] System.Collections.Generic.IReadOnlyList<string> Errors
    );
}
