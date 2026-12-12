using System.Runtime.CompilerServices;
using System.Text.Json;
using BaseLib.Patches.Saves;
using MegaCrit.Sts2.Core.Runs;

namespace TheArchitect.TheArchitectCode.Persistence;

public sealed partial class ArchitectRun
{
    private static readonly ConditionalWeakTable<IRunState, ArchitectRun> States = new();
    public static ArchitectRun Get(IRunState run) => States.GetOrCreateValue(run);

    public static void Register()
    {
        ExtendedSaveTypes.RegisterSavedValue<IRunState, string>(
            "TheArchitect.Run.v1",
            run => JsonSerializer.Serialize(Get(run)),
            (run, json) =>
            {
                if (string.IsNullOrEmpty(json))
                    return;
                var state = Deserialize(json);
                state.ValidatePlaytestOpponents();
                var players = run.Players.Select(player => player.NetId).ToArray();
                if (state.StartingHostNetId is { } startingHost)
                    state.BindNetworkOrigin(players, startingHost);
                state.EntrySnapshot?.Validate();
                foreach (var party in new[] { state.PendingParty, state.EntryParty }.OfType<FrozenCorruptedParty>())
                {
                    party.Validate(players, party.HostNetId);
                    if (state.Id != party.RunId || state.StartingHostNetId != party.HostNetId)
                        throw new JsonException("Architect saved frozen party does not match its run.");
                }
                if (state.EntryParty != null && !state.Entered)
                    throw new JsonException("Architect saved entry party belongs to an unentered run.");
                States.Remove(run);
                States.Add(run, state);
            },
            (json, writer) => writer.WriteString(json),
            reader => reader.ReadString());
    }

    public void Enter(GameMode mode)
    {
        if (Entered)
            return;
        if (StartingHostNetId != null)
            throw new InvalidOperationException("Multiplayer entry requires the host's synchronized party.");
        EntrySnapshot = RunHistorySource.Solo(mode);
        Entered = true;
    }
}
