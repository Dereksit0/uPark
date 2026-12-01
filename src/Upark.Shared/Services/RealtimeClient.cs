using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Upark.Core.Abstractions;
using Upark.Core.Models;

namespace Upark.Shared.Services;

/// <summary>
/// Cliente mínimo del protocolo Phoenix de Supabase Realtime (vsn 1.0.0). Se suscribe a cambios de
/// <c>slot_live</c> (estado del mapa) y <c>notifications</c> (avisos propios; RLS filtra por usuario).
/// Si se pierde la conexión reintenta con espera creciente y avisa con <see cref="ConnectionChanged"/>
/// para que la interfaz haga una recarga de respaldo.
/// </summary>
public sealed class RealtimeClient : IRealtimeClient, IAsyncDisposable
{
    private readonly AppConfig _cfg;
    private readonly IAuthService _auth;
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private int _ref;
    private bool _connected;

    public RealtimeClient(AppConfig cfg, IAuthService auth)
    {
        _cfg = cfg;
        _auth = auth;
    }

    public event Action<SlotLiveChange>? SlotChanged;
    public event Action<NotificationItem>? NotificationReceived;
    public event Action<bool>? ConnectionChanged;
    public bool IsConnected => _connected;

    public Task StartAsync()
    {
        if (_loop is { IsCompleted: false }) return Task.CompletedTask;
        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => RunAsync(_cts.Token));
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        _cts?.Cancel();
        if (_loop is not null)
        {
            try { await _loop; } catch (OperationCanceledException) { }
        }
        SetConnected(false);
    }

    public async ValueTask DisposeAsync() => await StopAsync();

    private void SetConnected(bool v)
    {
        if (_connected == v) return;
        _connected = v;
        ConnectionChanged?.Invoke(v);
    }

    private string WsUrl()
    {
        var b = _cfg.SupabaseUrl.TrimEnd('/');
        var ws = b.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? "wss://" + b[8..] : "ws://" + b[7..];
        return $"{ws}/realtime/v1/websocket?apikey={Uri.EscapeDataString(_cfg.SupabaseAnonKey)}&vsn=1.0.0";
    }

    private async Task RunAsync(CancellationToken ct)
    {
        var espera = TimeSpan.FromSeconds(1);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var ws = new ClientWebSocket();
                await ws.ConnectAsync(new Uri(WsUrl()), ct);
                var token = await _auth.GetAccessTokenAsync();
                if (token is null) return;
                await SendAsync(ws, "realtime:upark", "phx_join", new
                {
                    config = new
                    {
                        broadcast = new { ack = false, self = false },
                        presence = new { key = "" },
                        postgres_changes = new object[]
                        {
                            new { @event = "*", schema = "public", table = "slot_live" },
                            new { @event = "INSERT", schema = "public", table = "notifications" },
                        },
                    },
                    access_token = token,
                }, ct);
                SetConnected(true);
                espera = TimeSpan.FromSeconds(1);
                using var hb = new PeriodicTimer(TimeSpan.FromSeconds(25));
                var heartbeat = Task.Run(async () =>
                {
                    while (await hb.WaitForNextTickAsync(ct))
                    {
                        await SendAsync(ws, "phoenix", "heartbeat", new { }, ct);
                        var t = await _auth.GetAccessTokenAsync();
                        if (t is not null) await SendAsync(ws, "realtime:upark", "access_token", new { access_token = t }, ct);
                    }
                }, ct);
                await ReceiveLoopAsync(ws, ct);
                hb.Dispose();
                try { await heartbeat; } catch (Exception) { }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception) { /* se reintenta */ }

            SetConnected(false);
            try { await Task.Delay(espera, ct); } catch (OperationCanceledException) { return; }
            espera = TimeSpan.FromSeconds(Math.Min(30, espera.TotalSeconds * 2));
        }
    }

    private async Task SendAsync(ClientWebSocket ws, string topic, string evt, object payload, CancellationToken ct)
    {
        var msg = JsonSerializer.Serialize(new { topic, @event = evt, payload, @ref = Interlocked.Increment(ref _ref).ToString() });
        await ws.SendAsync(Encoding.UTF8.GetBytes(msg), WebSocketMessageType.Text, true, ct);
    }

    private async Task ReceiveLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[16 * 1024];
        using var ms = new MemoryStream();
        while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            ms.SetLength(0);
            WebSocketReceiveResult r;
            do
            {
                r = await ws.ReceiveAsync(buffer, ct);
                if (r.MessageType == WebSocketMessageType.Close) return;
                ms.Write(buffer, 0, r.Count);
            } while (!r.EndOfMessage);
            Handle(Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length));
        }
    }

    internal void Handle(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("event", out var ev) || ev.GetString() != "postgres_changes") return;
            var data = root.GetProperty("payload").GetProperty("data");
            var table = data.GetProperty("table").GetString();
            if (!data.TryGetProperty("record", out var record) || record.ValueKind != JsonValueKind.Object) return;
            switch (table)
            {
                case "slot_live":
                    var ch = record.Deserialize<SlotLiveChange>(UparkJson.Options);
                    if (ch is not null) SlotChanged?.Invoke(ch);
                    break;
                case "notifications":
                    var n = record.Deserialize<NotificationItem>(UparkJson.Options);
                    if (n is not null) NotificationReceived?.Invoke(n);
                    break;
            }
        }
        catch (JsonException) { /* mensaje que no nos interesa */ }
    }
}
