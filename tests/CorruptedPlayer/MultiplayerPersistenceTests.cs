using System.Text.Json;
using TheArchitect.TheArchitectCode.Multiplayer;
using TheArchitect.TheArchitectCode.Persistence;

internal static class MultiplayerPersistenceTests
{
    internal static void Run(Action<string, Action> test)
    {
        static void Check(bool value)
        {
            if (!value) throw new InvalidOperationException("Multiplayer persistence assertion failed.");
        }
        static void Reject(Action action)
        {
            try { action(); }
            catch (Exception exception) when (exception is JsonException or InvalidOperationException or NotSupportedException)
            {
                return;
            }
            throw new InvalidOperationException("Expected invalid party data to be rejected.");
        }
        static CorruptedPlayerSnapshot Snapshot(int hp, string card = """{"id":"CARD.STRIKE_IRONCLAD","props":{"custom":"untouched"}}""")
        {
            var deck = new[] { JsonSerializer.Deserialize<JsonElement>(card) };
            return new("CHARACTER.IRONCLAD", hp, deck, CorruptedPlayerSnapshot.Hash("CHARACTER.IRONCLAD", hp, deck));
        }
        var party = new FrozenCorruptedParty { RunId = "run-1", HostNetId = 10, Participants = [10, 20] };
        var members = new[] { new CorruptedPartyMember(10, Snapshot(80)), new CorruptedPartyMember(20, Snapshot(99)) };
        var lineage = new CorruptedPartySource { SourceStartTime = 1700000000, Members = members };
        var frozen = party with { Lineage = lineage };
        ArchitectRun Bound(FrozenCorruptedParty selected)
        {
            var state = new ArchitectRun { Id = selected.RunId };
            state.BindNetworkOrigin(selected.Participants, selected.HostNetId);
            return state;
        }

        test("frozen parties validate the complete original network membership", () =>
        {
            frozen.Validate([20, 10], 10);
            Reject(() => frozen.Validate([10], 10));
            Reject(() => frozen.Validate([10, 20], 20));
            Reject(() => (frozen with { Participants = [10, 10] }).Validate([10, 10], 10));
            Reject(() => (frozen with { Participants = [20, 30] }).Validate([20, 30], 10));
            Reject(() => (frozen with { Lineage = lineage with { Members = [members[0]] } }).Validate([10, 20], 10));
            Reject(() => (frozen with { Lineage = lineage with { Members = [members[0], members[0]] } }).Validate([10, 20], 10));
            Reject(() => (frozen with { SchemaVersion = 1 }).Validate([10, 20], 10));
        });
        test("frozen save round trips preserve full parties and unknown card fields", () =>
        {
            var restored = JsonSerializer.Deserialize<FrozenCorruptedParty>(JsonSerializer.Serialize(frozen))!;
            restored.Validate([10, 20], 10);
            Check(restored.Digest == frozen.Digest);
            Check(restored.Lineage!.Members.Length == 2);
            Check(restored.Lineage.Members[1].Snapshot.MaxHp == 99);
            Check(restored.Lineage.Members[0].Snapshot.Deck[0].GetProperty("props").GetProperty("custom").GetString() == "untouched");
            Check((frozen with { Lineage = lineage with { SourceStartTime = 1700000001 } }).Digest != frozen.Digest);
        });
        test("whole-party validation rejects corruption without reducing membership", () =>
        {
            var corrupt = members[1] with { Snapshot = members[1].Snapshot with { MaxHp = 100 } };
            Reject(() => (frozen with { Lineage = lineage with { Members = [members[0], corrupt] } }).Validate([10, 20], 10));
            Reject(() => (frozen with { Lineage = lineage with { SourceStartTime = -1 } }).Validate([10, 20], 10));
        });
        test("native save extension state freezes the whole encounter and never reselects on reload", () =>
        {
            var state = Bound(frozen);
            state.EnterParty(frozen);
            Check(state.Entered && state.EncounterSourceKey == 1700000000 && state.EncounterSnapshots.Count == 2);
            var restored = ArchitectRun.Deserialize(JsonSerializer.Serialize(state));
            Check(restored.EntryParty!.Digest == frozen.Digest && restored.EncounterSnapshots.Count == 2);
            restored.EnterParty(frozen);
            Reject(() => restored.EnterParty(frozen with { Lineage = lineage with { SourceStartTime = 2 } }));
            Reject(() => restored.EnterParty(party));
            Reject(() => restored.BindNetworkOrigin([10, 20], 20));
            Reject(() => restored.BindNetworkOrigin([10, 30], 10));
            Reject(() => Bound(frozen with { RunId = "other" }).EnterParty(frozen));
            var firstVisit = Bound(party);
            firstVisit.EnterParty(party);
            Reject(() => firstVisit.EnterParty(frozen));
            Check(firstVisit.EncounterSnapshots.Count == 0 && firstVisit.EncounterSourceKey == 0);
        });
        test("single-player v1 entry envelopes load and keep their lineage revision as encounter seed", () =>
        {
            var json = JsonSerializer.Serialize(new
            {
                Id = "legacy", Entered = true, SnapshotRevision = 7,
                EntrySnapshot = new
                {
                    SchemaVersion = 1, Revision = 7, ProfileUuid = Guid.NewGuid(), TerminalRunId = "old",
                    Outcome = "ArchitectWin", Snapshot = Snapshot(80)
                }
            });
            var state = ArchitectRun.Deserialize(json);
            Check(state.EntryParty == null && state.EncounterSnapshots.Count == 1 && state.EncounterSourceKey == 7);
            Check(state.EncounterCounterpartNetId(0) == null);
            state.EntrySnapshot = new CorruptedPlayerSource { SourceStartTime = 1700000000, Revision = 8, Snapshot = Snapshot(90) };
            Check(state.EncounterSnapshots[0].MaxHp == 90 && state.EncounterSourceKey == 1700000000);
        });
        string LegacyParty(bool withLineage, string hostProfile = "10000000-0000-0000-0000-000000000000") =>
            JsonSerializer.Serialize(new
            {
                SchemaVersion = 1, RunId = "legacy-run", HostNetId = 10UL, HostProfileUuid = hostProfile, GroupKey = "group",
                Participants = new object[]
                {
                    new { NetId = 10UL, ProfileUuid = hostProfile },
                    new { NetId = 20UL, ProfileUuid = "20000000-0000-0000-0000-000000000000" }
                },
                Lineage = withLineage ? new
                {
                    SchemaVersion = 1, HostProfileUuid = hostProfile, GroupKey = "group", Revision = 5,
                    TerminalRunId = "old", Outcome = "ArchitectLoss",
                    // Profile order differs from NetId order; migration must follow the profile mapping.
                    Members = new object[]
                    {
                        new { ProfileUuid = "20000000-0000-0000-0000-000000000000", Snapshot = Snapshot(99) },
                        new { ProfileUuid = hostProfile, Snapshot = Snapshot(80) }
                    }
                } : null
            });
        test("v1 multiplayer saves migrate frozen parties from profile identities to NetIds", () =>
        {
            var json = $$"""{"Id":"legacy-run","Entered":true,"StartingHostNetId":10,"OriginalNetworkIds":[10,20],"Origin":{{LegacyParty(false)}},"EntryParty":{{LegacyParty(true)}}}""";
            var state = ArchitectRun.Deserialize(json);
            state.EntryParty!.Validate([10, 20], 10);
            Check(state.EncounterSourceKey == 5 && state.EncounterSnapshots.Count == 2);
            Check(state.EncounterSnapshots[0].MaxHp == 99 && state.EncounterCounterpartNetId(0) == 20);
            Check(state.EncounterSnapshots[1].MaxHp == 80 && state.EncounterCounterpartNetId(1) == 10);
            state.EnterParty(state.EntryParty);
            Reject(() => ArchitectRun.Deserialize(json.Replace("\"20000000-0000-0000-0000-000000000000\",\"Snapshot\"",
                "\"30000000-0000-0000-0000-000000000000\",\"Snapshot\"")));
        });
        test("a v1 save whose host changed PCs before Act 4 loads without any identity requirement", () =>
        {
            // The original failure: the saved origin names a host profile that the new PC no longer has.
            var json = $$"""{"Id":"legacy-run","Entered":false,"StartingHostNetId":10,"OriginalNetworkIds":[10,20],"Origin":{{LegacyParty(false, "99999999-0000-0000-0000-000000000000")}}}""";
            var state = ArchitectRun.Deserialize(json);
            Check(!state.Entered && state.PendingParty == null && state.EntryParty == null);
            state.BindNetworkOrigin([10, 20], 10);
            Check(!JsonSerializer.Serialize(state).Contains("Origin\"") && !JsonSerializer.Serialize(state).Contains("Profile"));
        });
        test("encounter counterparts follow member NetIds across reordered members and reloads", () =>
        {
            var reordered = frozen with { Participants = [20, 10], Lineage = lineage with { Members = members.Reverse().ToArray() } };
            reordered.Validate([20, 10], 10);
            var state = new ArchitectRun { Entered = true, EntryParty = reordered };
            Check(state.EncounterSnapshots[0].MaxHp == 99 && state.EncounterCounterpartNetId(0) == 20);
            Check(state.EncounterSnapshots[1].MaxHp == 80 && state.EncounterCounterpartNetId(1) == 10);
            var restored = ArchitectRun.Deserialize(JsonSerializer.Serialize(state));
            Check(restored.EncounterCounterpartNetId(0) == 20 && restored.EncounterCounterpartNetId(1) == 10);
        });
        test("host entry waits for all exact party acknowledgements", () =>
        {
            var consensus = new PartyEntryConsensus(frozen, [10, 20], 10);
            Check(!consensus.Ready);
            consensus.Acknowledge(10, frozen.Digest);
            Check(!consensus.Ready);
            consensus.Acknowledge(10, frozen.Digest);
            Check(!consensus.Ready);
            Reject(() => consensus.Acknowledge(30, frozen.Digest));
            Reject(() => consensus.Acknowledge(20, party.Digest));
            Check(!consensus.Ready);
            consensus.Acknowledge(20, frozen.Digest);
            Check(consensus.Ready);
            consensus.Reject("missing client character");
            Check(!consensus.Ready);
            Reject(() => consensus.Acknowledge(20, frozen.Digest));
        });
        test("First Visit is an explicit synchronized whole-group decision", () =>
        {
            party.Validate([10, 20], 10);
            var consensus = new PartyEntryConsensus(party, [10, 20], 10);
            consensus.Acknowledge(10, party.Digest);
            Check(!consensus.Ready);
            consensus.Acknowledge(20, party.Digest);
            Check(consensus.Ready && consensus.Party.Lineage == null);
        });
        test("chunked frozen payload handles ordering duplicates and rejects mixing", () =>
        {
            var chunks = new PartyPayloadBuffer();
            Check(chunks.Add(frozen.Digest, 1, 2, "world") == null);
            Check(chunks.Add(frozen.Digest, 1, 2, "world") == null);
            Check(chunks.Add(frozen.Digest, 0, 2, "hello ") == "hello world");
            Reject(() => chunks.Add(party.Digest, 0, 2, "hello "));
            Reject(() => chunks.Add(frozen.Digest, 1, 2, "other"));
            Reject(() => new PartyPayloadBuffer().Add(frozen.Digest, 0, 257, ""));
            Reject(() => new PartyPayloadBuffer().Add(frozen.Digest, 2, 2, ""));
            Reject(() => new PartyPayloadBuffer().Add(frozen.Digest, 0, 1, new string('x', 16001)));
        });
    }
}
