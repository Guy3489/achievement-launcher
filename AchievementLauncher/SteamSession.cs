using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Steamworks;

namespace AchievementLauncher;

internal sealed record SteamEntry(string Identifier, string Name, string Description, bool State, DateTime? UnlockTime);
internal sealed record SteamIcon(uint Width, uint Height, byte[] Data);
internal sealed record SteamCommand(Dictionary<string, bool>? Changes = null, bool Reset = false, string? Icon = null);
internal sealed record SteamReply(List<SteamEntry>? Items = null, string? Account = null, string? Name = null,
    bool Shared = false, bool Subscribed = false, string? Directory = null, SteamIcon? Icon = null, string? Error = null);

// Steam may terminate the process registered for an AppID when the user presses Stop.
// Only the short-lived child loads Steamworks. The WPF window owns the other end of the pipe.
internal sealed class SteamSession : IAsyncDisposable
{
    // Include workers that are still connecting or already disconnecting.
    private static readonly HashSet<SteamSession> Sessions = new();
    private static bool _shuttingDown;

    internal static Task CloseAllAsync()
    {
        SteamSession[] pending;
        lock (Sessions)
        {
            _shuttingDown = true;
            pending = Sessions.ToArray();
        }
        return Task.WhenAll(pending.Select(s => s.DisposeAsync().AsTask()));
    }

    private readonly NamedPipeServerStream _pipe;
    private readonly Process _child;
    private readonly SemaphoreSlim _channel = new(1, 1);
    private readonly CancellationTokenSource _stop = new();
    private readonly StreamReader _reader;
    private readonly StreamWriter _writer;
    internal SteamReply Initial { get; private set; } = new();
    internal bool Alive => !_stop.IsCancellationRequested && !_child.HasExited;
    internal uint AppId { get; }
    internal event Action<SteamSession>? Exited;

    private SteamSession(uint id, string exe)
    {
        AppId = id;
        string key = Guid.NewGuid().ToString("N");
        _pipe = new NamedPipeServerStream("AL-" + key, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        _reader = new StreamReader(_pipe, Encoding.UTF8, false, 4096, leaveOpen: true);
        _writer = Writer(_pipe);
        try
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add("--steam-session");
            start.ArgumentList.Add(key);
            start.ArgumentList.Add(id.ToString());
            _child = Process.Start(start) ?? throw new IOException("Не удалось запустить процесс Steamworks.");
            _child.Exited += (_, _) => { _stop.Cancel(); Exited?.Invoke(this); };
            _child.EnableRaisingEvents = true;
        }
        catch { _pipe.Dispose(); throw; }
    }

    private static StreamWriter Writer(Stream pipe) => new(pipe, new UTF8Encoding(false), 4096, leaveOpen: true);

    internal static async Task<SteamSession> StartAsync(uint id, CancellationToken ct, string? executable = null)
    {
        string exe = executable ?? Path.Combine(AppContext.BaseDirectory, "AchievementLauncher.exe");
        SteamSession session;
        lock (Sessions)
        {
            if (_shuttingDown) throw new OperationCanceledException(ct);
            ct.ThrowIfCancellationRequested();
            session = new SteamSession(id, exe);
            Sessions.Add(session);
        }
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct, session._stop.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(18));
            await session._pipe.WaitForConnectionAsync(timeout.Token);
            session.Initial = await session.ReadAsync(timeout.Token);
            if (session.Initial.Items == null || string.IsNullOrEmpty(session.Initial.Account))
                throw new InvalidDataException("Нет статистики Steam.");
            return session;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            await session.DisposeAsync();
            throw new IOException("Steam не ответил или завершил сеанс.");
        }
        catch { await session.DisposeAsync(); throw; }
    }

    private async Task<SteamReply> ReadAsync(CancellationToken ct)
    {
        var line = await _reader.ReadLineAsync(ct).ConfigureAwait(false);
        if (line == null) throw new EndOfStreamException("Соединение со Steam закрыто.");
        var response = JsonSerializer.Deserialize<SteamReply>(line) ?? throw new InvalidDataException();
        if (response.Error != null) throw new InvalidOperationException(response.Error);
        return response;
    }

    internal async Task<SteamReply> SendAsync(SteamCommand command, CancellationToken ct = default)
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(ct, _stop.Token);
        if (command.Icon != null)
        {
            if (!_channel.Wait(0)) return new();
        }
        else await _channel.WaitAsync(waiting.Token).ConfigureAwait(false);
        try
        {
            // Once sent, always consume the corresponding reply, even after a selection change.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            await _writer.WriteLineAsync(JsonSerializer.Serialize(command).AsMemory(), timeout.Token).ConfigureAwait(false);
            await _writer.FlushAsync(timeout.Token).ConfigureAwait(false);
            return await ReadAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (InvalidOperationException) when (Alive) { throw; }
        catch { _pipe.Dispose(); throw; }
        finally { _channel.Release(); }
    }

    private readonly object _disposeLock = new();
    private Task? _shutdown;
    public ValueTask DisposeAsync()
    {
        lock (_disposeLock) return new ValueTask(_shutdown ??= StopAsync());
    }

    private async Task StopAsync()
    {
        _stop.Cancel();
        _pipe.Dispose();
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            try { await _child.WaitForExitAsync(limit.Token).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                // Only our own unresponsive Steamworks child, never the game or Steam.
                if (!_child.HasExited) _child.Kill();
                await _child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
            }
        }
        catch (InvalidOperationException) { }
        finally
        {
            _child.Dispose();
            lock (Sessions) Sessions.Remove(this);
        }
    }

    internal static int Serve(string key, uint id)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", "AL-" + key, PipeDirection.InOut, PipeOptions.Asynchronous);
            pipe.Connect(5000);
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, leaveOpen: true);
            using var writer = Writer(pipe);
            writer.AutoFlush = true;
            void Reply(SteamReply reply) => writer.WriteLine(JsonSerializer.Serialize(reply));
            Environment.SetEnvironmentVariable("SteamAppId", id.ToString());
            Environment.SetEnvironmentVariable("SteamGameId", id.ToString());
            Result? ready = null;
            void Received(SteamId user, Result result)
            {
                if (SteamClient.IsValid && user == SteamClient.SteamId) ready = result;
            }
            SteamUserStats.OnUserStatsReceived += Received;
            try
            {
                SteamClient.Init(id, asyncCallbacks: false);
                var timer = Stopwatch.StartNew();
                while (ready == null && timer.Elapsed < TimeSpan.FromSeconds(11))
                {
                    SteamClient.RunCallbacks();
                    Thread.Sleep(15);
                }
                if (ready != Result.OK)
                {
                    Reply(new(Error: ready == null ? "Steam не вернул статистику." : $"Статистика Steam недоступна ({ready})."));
                    return 1;
                }
                Reply(Snapshot() with { Account = SteamClient.SteamId.Value.ToString(), Name = SteamClient.Name,
                    Shared = SteamApps.IsSubscribedFromFamilySharing, Subscribed = SteamApps.IsSubscribed,
                    Directory = MainWindow.ResolveGameInstallDirectory(id) });
                while (SteamClient.IsValid)
                {
                    var input = reader.ReadLineAsync();
                    while (!input.Wait(20)) SteamClient.RunCallbacks();
                    if (input.Result == null) break;
                    var request = JsonSerializer.Deserialize<SteamCommand>(input.Result);
                    if (request == null) break;
                    Reply(Execute(request));
                }
                return 0;
            }
            catch (Exception ex) { Reply(new(Error: ex.Message)); return 1; }
            finally
            {
                SteamUserStats.OnUserStatsReceived -= Received;
                if (SteamClient.IsValid) SteamClient.Shutdown();
            }
        }
        catch { return 1; } // Parent closed, Steam exited, or the pipe was disconnected.
    }

    private static SteamReply Snapshot()
    {
        var items = new List<SteamEntry>();
        foreach (var a in SteamUserStats.Achievements)
        {
            if (string.IsNullOrWhiteSpace(a.Identifier)) continue;
            bool unlocked = a.State;
            items.Add(new(a.Identifier, a.Name ?? a.Identifier, a.Description ?? "", unlocked, unlocked ? a.UnlockTime : null));
        }
        return new(Items: items);
    }

    private static SteamReply Execute(SteamCommand request)
    {
        SteamClient.RunCallbacks();
        if (request.Icon != null)
        {
            try
            {
                foreach (var a in SteamUserStats.Achievements)
                {
                    if (a.Identifier != request.Icon) continue;
                    var icon = a.GetIconAsync(350);
                    while (!icon.Wait(15)) SteamClient.RunCallbacks();
                    if (icon.Result is { } img) return new(Icon: new((uint)img.Width, (uint)img.Height, img.Data));
                    break;
                }
            }
            catch { } // The launcher can fall back to the public icon.
            return new();
        }
        if (request.Reset || request.Changes?.Count > 0)
        {
            foreach (var a in SteamUserStats.Achievements)
            {
                bool desired = false;
                if (!request.Reset && !request.Changes!.TryGetValue(a.Identifier, out desired)) continue;
                if (a.State == desired) continue;
                if (desired) a.Trigger(); else a.Clear();
            }
            if (!SteamUserStats.StoreStats()) return new(Error: "Steam не принял изменения.");
            for (int i = 0; i < 15; i++) { Thread.Sleep(20); SteamClient.RunCallbacks(); }
        }
        return Snapshot();
    }
}
