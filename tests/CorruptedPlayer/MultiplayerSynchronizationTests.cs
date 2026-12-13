using System.Text.Json;
using TheArchitect.TheArchitectCode.Multiplayer;
using TheArchitect.TheArchitectCode.Persistence;

internal static class MultiplayerSynchronizationTests
{
    internal static void Run(Action<string, Action> test)
    {
        static void Check(bool condition, string message = "Multiplayer synchronization assertion failed.")
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        foreach (int count in new[] { 2, 3, 4 })
        {
            test($"{count}-player native protocol freezes entire host party before any peer enters", () =>
            {
                var network = new Network(count);
                network.Start();
                Check(network.Peers.Values.All(peer => peer.State.StartingHostNetId == 10 && !peer.State.Entered));
                network.HeldAcknowledgements.Add(network.PlayerIds[^1]);
                var tasks = network.Peers.Values.Select(peer => peer.Sync.EnsureEntry()).ToArray();
                network.Pump();
                Check(network.Peers.Values.All(peer => !peer.Sync.IsReady && !peer.State.Entered));
                Check(network.LineageReads == 1 && network.ClientLineageReads == 0);
                network.ReleaseAcknowledgements();
                Check(tasks.All(task => task.IsCompletedSuccessfully));
                Check(network.Peers.Values.All(peer => peer.State.EncounterSnapshots.Count == count));
                Check(network.Peers.Values.Select(peer => peer.State.EntryParty!.Digest).Distinct().Count() == 1);
                Check(network.Peers.Values.All(peer => peer.State.EncounterSourceKey == 1700000000));
                // Fresh peers start with their own run ids and adopt the host's.
                Check(network.Peers.Values.Select(peer => peer.State.Id).Distinct().Count() == 1);
            });
        }
        test("client content rejection blocks every peer without local First Visit fallback", () =>
        {
            var network = new Network(3) { RejectContentFor = 20 };
            network.Start();
            var tasks = network.Peers.Values.Select(peer => peer.Sync.EnsureEntry()).ToArray();
            network.Pump();
            Check(tasks.All(task => task.IsFaulted));
            Check(network.Peers.Values.All(peer => !peer.Sync.IsReady && !peer.State.Entered && peer.Errors.Count > 0));
            Check(network.ClientLineageReads == 0 && network.LineageReads == 1);
        });
        test("unexpected client validation exceptions reject instead of silently stalling the host", () =>
        {
            var network = new Network(3) { CrashContentFor = 30 };
            network.Start();
            var tasks = network.Peers.Values.Select(peer => peer.Sync.EnsureEntry()).ToArray();
            network.Pump();
            Check(tasks.All(task => task.IsFaulted));
            Check(network.Peers[10].Errors.Single().Contains("Participant 30") &&
                network.Peers[10].Errors.Single().Contains(nameof(NullReferenceException)));
            Check(network.Peers.Values.All(peer => !peer.State.Entered && peer.Errors.Count > 0));
        });
        test("timeouts name the missing peer, and abandoned runs time out silently", () =>
        {
            var network = new Network(3, TimeSpan.FromMilliseconds(20));
            network.Start();
            network.HeldAcknowledgements.Add(30);
            var host = network.Peers[10].Sync.EnsureEntry();
            network.Pump();
            Check(network.Peers[10].Sync.Describe() == "host is waiting for acknowledgements from 30");
            Check(((Task)host).ContinueWith(_ => { }).Wait(5000) && host.IsFaulted);
            Check(network.Peers[10].Errors.Single().Contains("acknowledgements from 30"));
            var abandoned = new Network(2, TimeSpan.FromMilliseconds(20)) { Current = false };
            abandoned.Start();
            var stale = abandoned.Peers[10].Sync.EnsureEntry();
            abandoned.HeldAcknowledgements.Add(20);
            abandoned.Pump();
            Check(((Task)stale).ContinueWith(_ => { }).Wait(5000) && stale.IsCanceled);
            Check(abandoned.Peers.Values.All(peer => peer.Errors.Count == 0));
        });
        test("clients retry until a lost party packet is delivered instead of timing out", () =>
        {
            var network = new Network(3, TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(10));
            network.DroppedPrepares[30] = 2;
            network.Start();
            var tasks = network.Peers.Values.Select(peer => peer.Sync.EnsureEntry()).ToArray();
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while (!tasks.All(task => task.IsCompleted) && waited.Elapsed < TimeSpan.FromSeconds(5))
            {
                network.Pump();
                Thread.Sleep(5);
            }
            Check(network.DroppedPrepares[30] == 0, "The test did not drop the client's first party packets.");
            Check(tasks.All(task => task.IsCompletedSuccessfully), "Entry did not recover from a lost party packet.");
            Check(network.Peers.Values.All(peer => peer.State.Entered && peer.Errors.Count == 0));
        });
        test("host lineage corruption is broadcast and never replaced with local client snapshots", () =>
        {
            var network = new Network(2) { RejectLineageRead = true };
            network.Start();
            var tasks = network.Peers.Values.Select(peer => peer.Sync.EnsureEntry()).ToArray();
            network.Pump();
            Check(tasks.All(task => task.IsFaulted));
            Check(network.Peers.Values.All(peer => !peer.State.Entered && peer.Errors.Count > 0));
            Check(network.ClientLineageReads == 0);
        });
        test("host absence of a lineage synchronizes First Visit even when clients have different data", () =>
        {
            var network = new Network(3) { Lineage = null };
            network.Start();
            var tasks = network.Peers.Values.Select(peer => peer.Sync.EnsureEntry()).ToArray();
            network.Pump();
            Check(tasks.All(task => task.IsCompletedSuccessfully));
            Check(network.Peers.Values.All(peer => peer.State.Entered && peer.State.EncounterSnapshots.Count == 0));
            Check(network.ClientLineageReads == 0);
        });
        test("native reload transfers the saved party without consulting newer host lineage", () =>
        {
            var original = new Network(2);
            original.Start();
            _ = original.Peers[10].Sync.EnsureEntry();
            _ = original.Peers[20].Sync.EnsureEntry();
            original.Pump();
            var restored = new Network(2) { RejectLineageRead = true };
            foreach (var id in original.PlayerIds)
                restored.Replace(id, ArchitectRun.Deserialize(JsonSerializer.Serialize(original.Peers[id].State)));
            restored.Start();
            var tasks = restored.Peers.Values.Select(peer => peer.Sync.EnsureEntry()).ToArray();
            restored.Pump();
            Check(tasks.All(task => task.IsCompletedSuccessfully));
            Check(restored.LineageReads == 0 && restored.ClientLineageReads == 0);
            Check(restored.Peers.Values.All(peer => peer.State.EntryParty!.Digest == original.Peers[10].State.EntryParty!.Digest));
        });
        test("rejoining one client receives the committed party without reselecting or blocking active peers", () =>
        {
            var network = new Network(3);
            network.Start();
            foreach (var peer in network.Peers.Values) _ = peer.Sync.EnsureEntry();
            network.Pump();
            var frozenDigest = network.Peers[10].State.EntryParty!.Digest;
            var save = ArchitectRun.Deserialize(JsonSerializer.Serialize(network.Peers[20].State));
            network.Replace(20, save);
            network.Peers[20].Sync.Start();
            var ready = network.Peers[20].Sync.EnsureEntry();
            network.Pump();
            Check(ready.IsCompletedSuccessfully && network.Peers.Values.All(peer => peer.Sync.IsReady));
            Check(network.Peers[20].State.EntryParty!.Digest == frozenDigest && network.LineageReads == 1);
        });
        test("saving during prepare preserves the selected party without rerolling after reload", () =>
        {
            var original = new Network(2);
            original.Start();
            original.HeldAcknowledgements.Add(20);
            foreach (var peer in original.Peers.Values) _ = peer.Sync.EnsureEntry();
            original.Pump();
            var digest = original.Peers[10].State.PendingParty!.Digest;
            Check(original.Peers.Values.All(peer => !peer.State.Entered && peer.State.PendingParty != null));
            var restored = new Network(2) { RejectLineageRead = true };
            foreach (var id in original.PlayerIds)
                restored.Replace(id, ArchitectRun.Deserialize(JsonSerializer.Serialize(original.Peers[id].State)));
            restored.Start();
            var tasks = restored.Peers.Values.Select(peer => peer.Sync.EnsureEntry()).ToArray();
            restored.Pump();
            Check(tasks.All(task => task.IsCompletedSuccessfully));
            Check(restored.LineageReads == 0 && restored.Peers.Values.All(peer => peer.State.EntryParty!.Digest == digest));
        });
        test("a host resuming on another PC enters with the saved participants and no identity exchange", () =>
        {
            var original = new Network(2);
            original.Start();
            var restored = new Network(2);
            foreach (var id in original.PlayerIds)
                restored.Replace(id, ArchitectRun.Deserialize(JsonSerializer.Serialize(original.Peers[id].State)));
            restored.Start();
            var tasks = restored.Peers.Values.Select(peer => peer.Sync.EnsureEntry()).ToArray();
            restored.Pump();
            Check(tasks.All(task => task.IsCompletedSuccessfully));
            Check(restored.Peers.Values.All(peer => peer.Errors.Count == 0 && peer.State.EncounterSnapshots.Count == 2));
            Check(restored.LineageReads == 1 && restored.ClientLineageReads == 0);
        });
        test("the starting host cannot change after native saves", () =>
        {
            var network = new Network(2);
            network.Start();
            var save = ArchitectRun.Deserialize(JsonSerializer.Serialize(network.Peers[20].State));
            var migrated = new Network(2);
            migrated.Replace(20, save, host: 20);
            migrated.Peers[20].Sync.Start();
            Check(migrated.Peers[20].Errors.Count == 1 && !migrated.Peers[20].Sync.IsReady);
        });
        test("a client cannot author a frozen party or acknowledge different content", () =>
        {
            var network = new Network(2);
            network.Start();
            network.Peers[10].Sync.Receive(new ArchitectPartyPacket
            {
                Kind = ArchitectPartyMessageKind.Prepare, Seed = 123, Payload = "{}"
            }, 20);
            network.Pump();
            Check(network.Peers.Values.All(peer => peer.Errors.Count > 0 && !peer.State.Entered));
            var mismatched = new Network(2);
            mismatched.Start();
            mismatched.HeldAcknowledgements.Add(20);
            _ = mismatched.Peers[10].Sync.EnsureEntry();
            _ = mismatched.Peers[20].Sync.EnsureEntry();
            mismatched.Pump();
            mismatched.Peers[10].Sync.Receive(new ArchitectPartyPacket
            {
                Kind = ArchitectPartyMessageKind.Acknowledge, Seed = 123, Digest = new string('0', 64)
            }, 20);
            mismatched.Pump();
            Check(mismatched.Peers.Values.All(peer => peer.Errors.Count > 0 && !peer.State.Entered));
        });
        test("large whole-party payloads use bounded reliable chunks and keep exact custom card data", () =>
        {
            var network = new Network(4);
            var members = network.Lineage!.Members.Select(member =>
            {
                var card = JsonSerializer.SerializeToElement(new { id = "CARD.STRIKE_IRONCLAD", custom = new string('x', 45000) });
                var snapshot = new CorruptedPlayerSnapshot("CHARACTER.IRONCLAD", 80, [card],
                    CorruptedPlayerSnapshot.Hash("CHARACTER.IRONCLAD", 80, [card]));
                return member with { Snapshot = snapshot };
            }).ToArray();
            network.Lineage = network.Lineage with { Members = members };
            network.Start();
            var tasks = network.Peers.Values.Select(peer => peer.Sync.EnsureEntry()).ToArray();
            network.Pump();
            Check(tasks.All(task => task.IsCompletedSuccessfully));
            Check(network.LargestPacket <= PartyPayloadBuffer.ChunkSize && network.PrepareChunks > 4);
            Check(network.Peers.Values.All(peer => peer.State.EncounterSnapshots[3].Deck[0].GetProperty("custom").GetString()!.Length == 45000));
        });
    }

    private sealed record Peer(ArchitectRun State, PartySynchronizer Sync, List<string> Errors);

    private sealed class Network
    {
        internal readonly Dictionary<ulong, Peer> Peers = [];
        internal readonly ulong[] PlayerIds;
        internal readonly HashSet<ulong> HeldAcknowledgements = [];
        private readonly System.Collections.Concurrent.ConcurrentQueue<(ulong Sender, ulong Target, ArchitectPartyPacket Message)> messages = [];
        internal readonly Dictionary<ulong, int> DroppedPrepares = [];
        private readonly List<(ulong Sender, ulong Target, ArchitectPartyPacket Message)> held = [];
        internal CorruptedPartySource? Lineage;
        internal int LineageReads, ClientLineageReads, LargestPacket, PrepareChunks;
        internal ulong? RejectContentFor, CrashContentFor;
        internal bool Current = true;
        private readonly TimeSpan? timeout;
        private readonly TimeSpan? retryInterval;
        internal bool RejectLineageRead;

        internal Network(int count, TimeSpan? timeout = null, TimeSpan? retryInterval = null)
        {
            this.timeout = timeout;
            this.retryInterval = retryInterval;
            PlayerIds = Enumerable.Range(1, count).Select(index => (ulong)index * 10).ToArray();
            var card = JsonSerializer.Deserialize<JsonElement>("""{"id":"CARD.STRIKE_IRONCLAD"}""");
            var members = PlayerIds.Select(id => new CorruptedPartyMember(id,
                new("CHARACTER.IRONCLAD", (int)(80 + id), [card],
                    CorruptedPlayerSnapshot.Hash("CHARACTER.IRONCLAD", (int)(80 + id), [card])))).ToArray();
            Lineage = new CorruptedPartySource { SourceStartTime = 1700000000, Members = members };
            foreach (var id in PlayerIds) Replace(id, new ArchitectRun());
        }

        internal void Replace(ulong id, ArchitectRun state, ulong host = 10)
        {
            var errors = new List<string>();
            var environment = new PartySyncEnvironment(state, PlayerIds, id, host, 123,
                players =>
                {
                    if (id != 10)
                    {
                        ClientLineageReads++;
                        throw new InvalidOperationException("Clients must not consult local successor data.");
                    }
                    LineageReads++;
                    return RejectLineageRead ? throw new JsonException("Corrupt host lineage.") : Lineage;
                },
                party =>
                {
                    if (RejectContentFor == id && party.Lineage != null)
                        throw new JsonException("Required native character/card model is missing.");
                    if (CrashContentFor == id && party.Lineage != null)
                        throw new NullReferenceException("Native model lookup crashed.");
                },
                (packet, target) => Send(id, packet, target), errors.Add, () => true,
                IsCurrent: () => Current, Timeout: timeout, RetryInterval: retryInterval);
            Peers[id] = new Peer(state, new PartySynchronizer(environment), errors);
        }

        internal void Start()
        {
            foreach (var peer in Peers.Values) peer.Sync.Start();
            Pump();
        }

        private void Send(ulong sender, ArchitectPartyPacket packet, ulong? target)
        {
            LargestPacket = Math.Max(LargestPacket, packet.Payload.Length);
            if (packet.Kind == ArchitectPartyMessageKind.Prepare) PrepareChunks++;
            foreach (var recipient in target is { } peer ? [peer] :
                         sender == 10 ? PlayerIds.Where(id => id != sender).ToArray() : new ulong[] { 10 })
            {
                var delivery = (sender, recipient, packet);
                if (packet.Kind == ArchitectPartyMessageKind.Prepare &&
                    DroppedPrepares.TryGetValue(recipient, out var drops) && drops > 0)
                {
                    DroppedPrepares[recipient] = drops - 1;
                    continue;
                }
                if (packet.Kind == ArchitectPartyMessageKind.Acknowledge && HeldAcknowledgements.Contains(sender))
                    held.Add(delivery);
                else
                    messages.Enqueue(delivery);
            }
        }

        internal void ReleaseAcknowledgements()
        {
            HeldAcknowledgements.Clear();
            foreach (var delivery in held) messages.Enqueue(delivery);
            held.Clear();
            Pump();
        }

        internal void Pump()
        {
            int count = 0;
            while (messages.TryDequeue(out var delivery))
            {
                if (++count > 10000) throw new InvalidOperationException("Architect protocol entered a message loop.");
                Peers[delivery.Target].Sync.Receive(delivery.Message, delivery.Sender);
            }
        }
    }
}
