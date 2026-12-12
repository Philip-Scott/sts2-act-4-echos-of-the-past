using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Unlocks;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Managers;
using MegaCrit.Sts2.Core.Saves.Runs;
using TheArchitect.TheArchitectCode.Acts;
using TheArchitect.TheArchitectCode.Encounters;
using TheArchitect.TheArchitectCode.Multiplayer;
using TheArchitect.TheArchitectCode.Persistence;

namespace TheArchitect.TheArchitectCode.Lifecycle;

public static class ArchitectLifecycle
{
    private static readonly MethodInfo SetActs = AccessTools.PropertySetter(typeof(RunState), nameof(RunState.Acts))
        ?? throw new MissingMethodException("The beta RunState.Acts setter changed.");

    // Rooms where an Act 4 defeat outside the Architect fight ended the run as a native victory.
    private static readonly ConditionalWeakTable<AbstractRoom, object> DefeatRooms = new();

    internal static void MarkDefeatRoom(AbstractRoom room) => DefeatRooms.AddOrUpdate(room, room);

    internal static bool IsDefeatRoom(AbstractRoom room) => DefeatRooms.TryGetValue(room, out _);

    public static bool IsEncounter([NotNullWhen(true)] IRunState? run) =>
        run is { CurrentRoom: CombatRoom { Encounter: ArchitectEncounter or CorruptedPlayerEncounter } };

    public static bool IsBossEncounter([NotNullWhen(true)] IRunState? run) =>
        run is { CurrentRoom: CombatRoom { Encounter: ArchitectEncounter } };

    public static void AppendAct(RunState run)
    {
        if (run.Acts.Any(act => act is ArchitectAct))
            return;
        if (run.Acts.Count != 3)
            throw new InvalidOperationException("The Architect requires an ordinary three-act run.");
        var act = (ArchitectAct)ArchitectModels.Act.ToMutable();
        act.InitializeRooms();
        SetActs.Invoke(run, [run.Acts.Append(act).ToArray()]);
    }

    public static void FinishVictory()
    {
        var run = RunManager.Instance.DebugOnlyGetState();
        if (!IsBossEncounter(run) || ArchitectRun.Get(run).Outcome != null || RunManager.Instance.HasRunEnded)
            return;
        var save = RunManager.Instance.OnEnded(true);
        if (NRun.Instance is { } scene)
            ArchitectEnding.ShowGameOverScreen(scene, save);
    }
}

[HarmonyPatch(typeof(ActModel), nameof(ActModel.GenerateRooms), [typeof(Rng), typeof(UnlockState), typeof(bool), typeof(bool)])]
internal static class ArchitectRoomsPatch
{
    private static bool Prefix(ActModel __instance)
    {
        if (__instance is not ArchitectAct act)
            return true;
        act.InitializeRooms();
        return false;
    }
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.EnterNextAct))]
internal static class EnterArchitectActPatch
{
    private static void Prefix(RunManager __instance)
    {
        var run = __instance.DebugOnlyGetState();
        if (run is { CurrentActIndex: 2, Acts.Count: 3 } && !__instance.IsAbandoned)
            ArchitectLifecycle.AppendAct(run);
    }
}

// Older saves can already be inside the vanilla Act 3 ending event.
[HarmonyPatch(typeof(RunManager), nameof(RunManager.WinRun))]
internal static class ResumeLegacyArchitectEntryPatch
{
    private static bool Prefix(RunManager __instance, ref Task __result)
    {
        var run = __instance.DebugOnlyGetState();
        if (run is not { CurrentActIndex: 2,
                CurrentRoom: EventRoom { CanonicalEvent: MegaCrit.Sts2.Core.Models.Events.TheArchitect } } ||
            __instance.IsAbandoned)
            return true;
        ArchitectLifecycle.AppendAct(run);
        // The event's callback must return before its room can be exited.
        __instance.ActChangeSynchronizer.SetLocalPlayerReady();
        __result = Task.CompletedTask;
        return false;
    }
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.EnterAct))]
internal static class SynchronizeArchitectEntryPatch
{
    private static bool Prefix(RunManager __instance, int currentActIndex, bool doTransition, ref Task __result)
    {
        var run = __instance.DebugOnlyGetState();
        if (run?.Acts[currentActIndex] is not ArchitectAct || !ArchitectMultiplayer.IsMultiplayer(__instance) ||
            ArchitectMultiplayer.Get(run).IsReady)
            return true;
        __result = Enter();
        return false;

        async Task Enter()
        {
            await ArchitectMultiplayer.Get(run).EnsureEntry();
            await __instance.EnterAct(currentActIndex, doTransition);
        }
    }
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.LoadIntoLatestMapCoord))]
internal static class SynchronizeArchitectReloadPatch
{
    private static bool Prefix(RunManager __instance, AbstractRoom? preFinishedRoom, ref Task __result)
    {
        var run = __instance.DebugOnlyGetState();
        if (run?.Act is not ArchitectAct || !ArchitectMultiplayer.IsMultiplayer(__instance) ||
            ArchitectMultiplayer.Get(run).IsReady)
            return true;
        __result = Load();
        return false;

        async Task Load()
        {
            await ArchitectMultiplayer.Get(run).EnsureEntry();
            await __instance.LoadIntoLatestMapCoord(preFinishedRoom);
        }
    }
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.SetActInternal))]
internal static class CaptureCorruptedPlayerAtEntryPatch
{
    private static void Prefix(RunManager __instance, int actIndex)
    {
        var run = __instance.DebugOnlyGetState();
        if (run?.Acts[actIndex] is not ArchitectAct)
            return;
        if (ArchitectMultiplayer.IsMultiplayer(__instance))
        {
            if (!ArchitectMultiplayer.Get(run).IsReady)
                throw new InvalidOperationException("Act 4 cannot start before every peer validates the host's frozen party.");
        }
        else
            ArchitectRun.Get(run).Enter(CorruptedPlayerStore.HistoryFor(run.GameMode));
    }
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.GenerateMap))]
internal static class UpgradeSavedArchitectMapPatch
{
    private static void Prefix(RunManager __instance)
    {
        var run = __instance.DebugOnlyGetState();
        if (run?.Act is not ArchitectAct || ArchitectRun.Get(run).EncounterSnapshots.Count == 0 ||
            __instance.SavedMapsToLoad is not { } maps ||
            !maps.TryGetValue(run.CurrentActIndex, out var map))
            return;
        // Preserve an already-entered legacy boss room, including its prefinished result.
        if (run.VisitedMapCoords.Any(coord => coord == map.BossPoint.Coord))
            return;
        ArchitectMap.AddCorruptedElite(map);
    }
}

[HarmonyPatch(typeof(NCombatUi), "OnCombatWon")]
internal static class FinishArchitectWithoutRewardsPatch
{
    private static bool Prefix(CombatRoom room)
    {
        if (!ArchitectLifecycle.IsBossEncounter(room.CombatState.RunState))
            return true;
        // Let combat-end notifications finish before recording the result and starting the ending.
        Callable.From(ArchitectLifecycle.FinishVictory).CallDeferred();
        return false;
    }
}

[HarmonyPatch(typeof(CombatRoom), "StartPreFinishedCombat")]
internal static class ResumeFinishedArchitectPatch
{
    private static bool Prefix(CombatRoom __instance, ref Task __result)
    {
        if (!ArchitectLifecycle.IsBossEncounter(__instance.CombatState.RunState))
            return true;
        Callable.From(ArchitectLifecycle.FinishVictory).CallDeferred();
        __result = Task.CompletedTask;
        return false;
    }
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.OnEnded))]
internal static class ArchitectOutcomePatch
{
    // Act 3 already completed the base run, so any Act 4 defeat still earns native victory progression.
    private static void Prefix(RunManager __instance, ref bool isVictory)
    {
        var run = __instance.DebugOnlyGetState();
        if (run?.Act is not ArchitectAct || __instance.IsAbandoned)
            return;
        if (!ArchitectLifecycle.IsBossEncounter(run))
        {
            if (!isVictory && run.CurrentRoom is { } room)
                ArchitectLifecycle.MarkDefeatRoom(room);
            isVictory = true;
            return;
        }
        var state = ArchitectRun.Get(run);
        if (state.Outcome == null)
        {
            ArchitectEnding.CaptureProgress(run);
            state.Outcome = isVictory ? "ArchitectWin" : "ArchitectLoss";
            if (__instance.ShouldSave)
            {
                try
                {
                    state.SnapshotRevision = ArchitectMultiplayer.IsMultiplayer(__instance)
                        ? ArchitectMultiplayer.RecordOutcome(run, state.Outcome)
                        : CorruptedPlayerStore.Commit(state.Id, state.Outcome,
                            CorruptedPlayerSnapshot.Capture(run.Players.Single()),
                            CorruptedPlayerStore.HistoryFor(run.GameMode));
                }
                catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException or
                    InvalidOperationException or NotSupportedException or OverflowException)
                {
                    MainFile.Logger.Error($"Architect successor was not recorded; previous lineage preserved: {error}");
                    NativeCorruptedPlayerPreflight.Show("The terminal party could not be recorded: " + error.Message);
                }
            }
        }
        isVictory = true;
    }
}

[HarmonyPatch(typeof(AbstractRoom), nameof(AbstractRoom.IsVictoryRoom), MethodType.Getter)]
internal static class ArchitectVictoryRoomPatch
{
    private static void Postfix(AbstractRoom __instance, ref bool __result)
    {
        if (__instance is CombatRoom { Encounter: ArchitectEncounter } room &&
            ArchitectRun.Get(room.CombatState.RunState).Outcome != null ||
            ArchitectLifecycle.IsDefeatRoom(__instance))
            __result = true;
    }
}

[HarmonyPatch(typeof(ProgressSaveManager), "ObtainCharUnlockEpoch")]
internal static class ArchitectCharacterEpochPatch
{
    // Act 3 already awarded the final character epoch; the beta has no Act 4 epoch.
    private static bool Prefix(Player localPlayer, int act) =>
        act != 3 || !ArchitectLifecycle.IsEncounter(localPlayer.RunState);
}

[HarmonyPatch(typeof(RunState), nameof(RunState.IsGameOver), MethodType.Getter)]
internal static class ArchitectGameOverPatch
{
    private static void Postfix(RunState __instance, ref bool __result)
    {
        if (ArchitectLifecycle.IsBossEncounter(__instance) && ArchitectRun.Get(__instance).Outcome != null)
            __result = true;
    }
}

public sealed class ArchitectConsoleCommand : AbstractConsoleCmd
{
    public override string CmdName => "architect";
    public override string Args => "";
    public override string Description => "Playtest Act 4 from the current single-player build, including The Unwritten.";
    public override bool IsNetworked => false;

    public override CmdResult Process(Player? issuingPlayer, string[] args)
    {
        if (args.Length != 0 || issuingPlayer?.RunState is not RunState { Players.Count: 1 } run)
            return new CmdResult(false, "Use 'architect' during a single-player run.");
        if (run.Act is ArchitectAct)
            return new CmdResult(false, "You are already in the Architect Act.");
        ArchitectLifecycle.AppendAct(run);
        NMapScreen.Instance?.SetTravelEnabled(true);
        return new CmdResult(RunManager.Instance.EnterAct(3), true, "Entering Act 4 - The Architect.");
    }

    [HarmonyPatch(typeof(RoomSet), nameof(RoomSet.FromSave))]
    internal static class ArchitectEmptyRoomSetPatch
    {
        private static void Prefix(SerializableRoomSet save)
        {
            if (save.BossId != ArchitectModels.EncounterId)
                return;
            // Native JSON omits empty collections, but RoomSet.FromSave enumerates them.
            save.EventIds ??= [];
            save.NormalEncounterIds ??= [];
            save.EliteEncounterIds ??= [];
            if (!save.EliteEncounterIds.Contains(ArchitectModels.CorruptedEncounterId))
                save.EliteEncounterIds.Add(ArchitectModels.CorruptedEncounterId);
        }
    }
}
