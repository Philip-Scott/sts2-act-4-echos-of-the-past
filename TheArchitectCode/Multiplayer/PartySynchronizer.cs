using System.IO;
using System.Net.Sockets;
using System.Text.Json;
using TheArchitect.TheArchitectCode.Persistence;

namespace TheArchitect.TheArchitectCode.Multiplayer;

public enum ArchitectPartyMessageKind { EntryRequest, Prepare, Acknowledge, Commit, Reject, Failure }

public sealed record ArchitectPartyPacket
{
    public ArchitectPartyMessageKind Kind { get; set; }
    public ulong Seed { get; set; }
    public string Payload { get; set; } = "";
    public string Digest { get; set; } = "";
    public int Index { get; set; }
    public int Count { get; set; } = 1;
}

internal sealed record PartySyncEnvironment(
    ArchitectRun State,
    ulong[] OriginalPlayers,
    ulong LocalPlayer,
    ulong HostPlayer,
    ulong Seed,
    Func<ulong[], CorruptedPartySource?> LoadLineage,
    Action<FrozenCorruptedParty> ValidateContent,
    Action<ArchitectPartyPacket, ulong?> Send,
    Action<string> ShowError,
    Func<bool> IsConnected,
    Action<string>? Log = null,
    Func<bool>? IsCurrent = null,
    TimeSpan? Timeout = null,
    TimeSpan? RetryInterval = null);

// The host selects the Corrupted Party from its own Run History and freezes it; peers only validate content.
internal sealed class PartySynchronizer
{
    private readonly PartySyncEnvironment environment;
    private readonly ArchitectRun state;
    private readonly ulong[] originalPlayers;
    private readonly ulong host;
    private readonly TaskCompletionSource<bool> ready = new();
    private readonly PartyPayloadBuffer payload = new();
    private PartyEntryConsensus? consensus;
    private bool started;
    private bool requested;
    private bool committed;
    private string? error;

    internal bool IsReady => committed && error == null;
    private bool IsHost => environment.LocalPlayer == host;

    internal PartySynchronizer(PartySyncEnvironment environment)
    {
        this.environment = environment;
        state = environment.State;
        originalPlayers = environment.OriginalPlayers.Order().ToArray();
        host = environment.HostPlayer;
    }

    internal void Start()
    {
        if (started)
            return;
        started = true;
        try
        {
            state.BindNetworkOrigin(originalPlayers, host);
            if (state.Entered && state.EntryParty == null)
                throw new JsonException("The saved multiplayer encounter is missing its frozen party.");
        }
        catch (Exception failure)
        {
            Fail(failure);
        }
    }

    internal async Task EnsureEntry()
    {
        Start();
        try
        {
            if (!requested && error == null)
            {
                requested = true;
                if (IsHost)
                    TryPrepare();
                else
                    Send(ArchitectPartyMessageKind.EntryRequest);
            }
        }
        catch (Exception failure)
        {
            Fail(failure);
        }
        var deadline = DateTime.UtcNow + (environment.Timeout ?? TimeSpan.FromSeconds(45));
        var retry = environment.RetryInterval ?? TimeSpan.FromSeconds(5);
        while (!ready.Task.IsCompleted && DateTime.UtcNow < deadline)
        {
            var wait = deadline - DateTime.UtcNow;
            if (await Task.WhenAny(ready.Task, Task.Delay(wait < retry ? wait : retry)) != ready.Task)
                Retry();
        }
        if (!ready.Task.IsCompleted)
        {
            // The run may have been abandoned (quit to menu/reload) while this entry was pending.
            if (environment.IsCurrent?.Invoke() == false)
            {
                Log($"Abandoned pending Architect party synchronization for a run that is no longer active ({Describe()}).");
                ready.TrySetCanceled();
            }
            else
                Fail($"Timed out synchronizing the Architect party ({Describe()}). " +
                    "All original participants must be connected with matching mod content.");
        }
        await ready.Task;
    }

    // Lost packets would otherwise stall entry until the timeout; the host answers repeats idempotently.
    private void Retry()
    {
        if (IsHost || committed || error != null || !requested)
            return;
        Log($"Retrying Architect party synchronization ({Describe()}).");
        try
        {
            if (consensus == null)
                Send(ArchitectPartyMessageKind.EntryRequest);
            else
                Send(ArchitectPartyMessageKind.Acknowledge, digest: consensus.Digest);
        }
        catch (Exception failure)
        {
            Fail(failure);
        }
    }

    internal void Receive(ArchitectPartyPacket message, ulong sender)
    {
        if (message.Seed != environment.Seed || !originalPlayers.Contains(sender))
        {
            Log($"Ignored Architect party {message.Kind} from {sender}: " +
                (message.Seed != environment.Seed ? $"seed {message.Seed} != {environment.Seed}" : "not an original participant") + ".");
            return;
        }
        Log($"Received Architect party {message.Kind} from {sender}{ChunkLabel(message)}.");
        Start();
        try
        {
            if (!Enum.IsDefined(message.Kind) || message.Payload.Length > PartyPayloadBuffer.ChunkSize)
                throw new JsonException("Invalid Architect multiplayer message.");
            if (error != null)
            {
                Log($"Ignoring Architect party {message.Kind} from {sender} after an earlier failure: {error}" +
                    (message.Kind is ArchitectPartyMessageKind.Reject or ArchitectPartyMessageKind.Failure
                        ? $" Their reason: {message.Payload}" : ""));
                if (IsHost && sender != host)
                    Send(ArchitectPartyMessageKind.Failure, error, target: sender);
                return;
            }
            if (IsHost)
                ReceiveAsHost(message, sender);
            else
            {
                if (sender != host)
                    throw new JsonException("Only the starting host can synchronize the Architect party.");
                ReceiveAsClient(message);
            }
        }
        catch (Exception failure)
        {
            Fail(failure);
        }
    }

    private void ReceiveAsHost(ArchitectPartyPacket message, ulong sender)
    {
        switch (message.Kind)
        {
            case ArchitectPartyMessageKind.EntryRequest:
                // A peer that reconnects or reaches Act 4 late receives the party that is already frozen.
                if (consensus != null)
                    SendParty(consensus.Party, sender);
                if (committed)
                    Send(ArchitectPartyMessageKind.Commit, digest: consensus!.Digest, target: sender);
                break;
            case ArchitectPartyMessageKind.Acknowledge:
                if (consensus == null)
                    throw new JsonException("Architect party acknowledgement arrived without a prepared party.");
                consensus.Acknowledge(sender, message.Digest);
                if (committed)
                    Send(ArchitectPartyMessageKind.Commit, digest: consensus.Digest, target: sender);
                else if (consensus.Ready)
                    Commit();
                break;
            case ArchitectPartyMessageKind.Reject:
                Fail($"Participant {sender} could not validate the Architect party: {message.Payload}");
                break;
            default:
                throw new JsonException("A client attempted to send a host-only Architect party message.");
        }
    }

    private void ReceiveAsClient(ArchitectPartyPacket message)
    {
        switch (message.Kind)
        {
            case ArchitectPartyMessageKind.Prepare:
                var json = payload.Add(message.Digest, message.Index, message.Count, message.Payload);
                if (json == null)
                    return;
                var party = JsonSerializer.Deserialize<FrozenCorruptedParty>(json)
                    ?? throw new JsonException("The host supplied an empty entry party.");
                Validate(party);
                if (party.Digest != message.Digest)
                    throw new JsonException("The transferred Architect party content hash does not match.");
                if (consensus != null)
                {
                    if (consensus.Digest != party.Digest)
                        throw new JsonException("The host attempted to replace a prepared Architect party.");
                    Send(ArchitectPartyMessageKind.Acknowledge, digest: party.Digest);
                    return;
                }
                if (state.Entered && state.EntryParty?.Digest != party.Digest)
                    throw new JsonException("The host attempted to replace a saved Architect encounter.");
                if (state.PendingParty is { } pending && pending.Digest != party.Digest)
                    throw new JsonException("The host attempted to replace a previously frozen Architect entry.");
                // A fresh run gives every peer its own run id until the host's frozen party names the shared one.
                if (!state.Entered && state.PendingParty == null)
                    state.Id = party.RunId;
                state.PendingParty = party;
                environment.ValidateContent(party);
                consensus = new PartyEntryConsensus(party, originalPlayers, host);
                Send(ArchitectPartyMessageKind.Acknowledge, digest: party.Digest);
                break;
            case ArchitectPartyMessageKind.Commit:
                if (consensus == null || consensus.Digest != message.Digest)
                    throw new JsonException("The host committed an Architect party this peer did not validate.");
                if (committed)
                    return;
                state.EnterParty(consensus.Party);
                committed = true;
                ready.TrySetResult(true);
                break;
            case ArchitectPartyMessageKind.Failure:
                Fail(message.Payload, notifyHost: false);
                break;
            default:
                throw new JsonException("Invalid host Architect synchronization message.");
        }
    }

    private void TryPrepare()
    {
        if (!requested || consensus != null)
            return;
        var party = state.EntryParty ?? state.PendingParty;
        if (state.Entered && party == null)
            throw new JsonException("The saved multiplayer encounter is missing its frozen party.");
        party ??= new FrozenCorruptedParty
        {
            RunId = state.Id,
            HostNetId = host,
            Participants = originalPlayers,
            Lineage = environment.LoadLineage(originalPlayers)
        };
        Validate(party);
        state.PendingParty = party;
        environment.ValidateContent(party);
        consensus = new PartyEntryConsensus(party, originalPlayers, host);
        consensus.Acknowledge(host, consensus.Digest);
        SendParty(party);
        if (consensus.Ready)
            Commit();
    }

    private void Validate(FrozenCorruptedParty party)
    {
        party.Validate(originalPlayers, host);
        if (party.RunId != state.Id && (state.Entered || state.PendingParty != null))
            throw new JsonException("The host's party belongs to a different run.");
    }

    private void Commit()
    {
        state.EnterParty(consensus!.Party);
        Send(ArchitectPartyMessageKind.Commit, digest: consensus.Digest);
        committed = true;
        ready.TrySetResult(true);
    }

    private void SendParty(FrozenCorruptedParty party, ulong? target = null)
    {
        var json = JsonSerializer.Serialize(party);
        var count = (json.Length + PartyPayloadBuffer.ChunkSize - 1) / PartyPayloadBuffer.ChunkSize;
        if (count > PartyPayloadBuffer.MaximumChunks)
            throw new JsonException("The Corrupted Party exceeds the supported 4 MB synchronization limit.");
        for (int index = 0; index < count; index++)
        {
            int offset = index * PartyPayloadBuffer.ChunkSize;
            Send(ArchitectPartyMessageKind.Prepare,
                json.Substring(offset, Math.Min(PartyPayloadBuffer.ChunkSize, json.Length - offset)),
                party.Digest, target, index, count);
        }
    }

    private void Send(ArchitectPartyMessageKind kind, string body = "", string digest = "",
        ulong? target = null, int index = 0, int count = 1)
    {
        var message = new ArchitectPartyPacket
        {
            Kind = kind, Seed = environment.Seed, Payload = body, Digest = digest, Index = index, Count = count
        };
        Log($"Sending Architect party {kind} to {(target is { } peer ? peer.ToString() : IsHost ? "all clients" : "host")}" +
            $"{ChunkLabel(message)}.");
        environment.Send(message, target);
    }

    private static string ChunkLabel(ArchitectPartyPacket message) =>
        message.Kind == ArchitectPartyMessageKind.Prepare ? $" (chunk {message.Index + 1}/{message.Count})" : "";

    private void Log(string message) => environment.Log?.Invoke($"[{environment.LocalPlayer}] {message}");

    // Summarizes which peer/step the protocol is still waiting on, for timeout diagnostics.
    internal string Describe()
    {
        if (committed)
            return "committed";
        if (IsHost)
        {
            if (!requested)
                return "host has not started entry";
            if (consensus == null)
                return "host has not prepared the party";
            var missing = consensus.Missing.ToArray();
            return missing.Length > 0
                ? $"host is waiting for acknowledgements from {string.Join(", ", missing)}"
                : "host is committing";
        }
        if (consensus == null)
            return payload.Progress is { } progress
                ? $"client received {progress} party chunks from host {host}"
                : $"client is waiting for the party from host {host}";
        return $"client is waiting for host {host} to commit";
    }

    private void Fail(Exception failure)
    {
        if (failure is not (JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or
            NotSupportedException or FormatException or SocketException or TimeoutException))
        {
            Log($"Unexpected Architect party synchronization exception: {failure}");
            Fail($"{failure.GetType().Name}: {failure.Message}");
            return;
        }
        Fail(failure.Message);
    }

    private void Fail(string reason, bool notifyHost = true)
    {
        if (error != null)
            return;
        error = ("Architect multiplayer synchronization failed: " + reason)[..Math.Min(
            PartyPayloadBuffer.ChunkSize, "Architect multiplayer synchronization failed: ".Length + reason.Length)];
        consensus?.Reject(error);
        Log(error);
        if (environment.IsConnected() && (IsHost || notifyHost))
            Send(IsHost ? ArchitectPartyMessageKind.Failure : ArchitectPartyMessageKind.Reject, error);
        ready.TrySetException(new InvalidOperationException(error));
        environment.ShowError(error);
    }
}
