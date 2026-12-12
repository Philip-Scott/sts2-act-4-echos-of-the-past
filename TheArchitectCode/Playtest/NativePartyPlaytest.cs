using Godot;
using System.IO;
using System.Text.Json;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Acts;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.GameOverScreen;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.Unlocks;
using MegaCrit.Sts2.Core.ValueProps;
using TheArchitect.TheArchitectCode.CorruptedPlayerCombat;
using TheArchitect.TheArchitectCode.Lifecycle;
using TheArchitect.TheArchitectCode.Monsters;
using TheArchitect.TheArchitectCode.Persistence;
using TheArchitect.TheArchitectCode.Powers;
using TheArchitect.TheArchitectCode.UI;

namespace TheArchitect.TheArchitectCode.Playtest;

internal static class NativePartyPlaytest
{
    internal static async Task Run(NGame game, bool layoutOnly = false, int? partySize = null,
        bool prototypeOnly = false, bool manual = false, bool downfall = false, bool stanceVfxOnly = false,
        bool audioOnly = false, bool layeringOnly = false, bool encountersOnly = false)
    {
        Require(NativeDemoSafety.Enabled, "party probes require disposable storage and Steam disabled");
        Require(!CommandLineHelper.HasArg("architect-native-party-history") ||
            manual && !downfall, "victory histories require a manual, non-Downfall party inspection");
        Require(!audioOnly || !NativeDemoSafety.SharedVisible && !manual && partySize == 2,
            "audio probes require a private two-player fixture");
        Require(!downfall || manual && partySize == 4, "Downfall inspection requires a manual four-member party");
        if (encountersOnly)
        {
            foreach (var count in Enumerable.Range(1, 4))
                await Exercise(game, count, 0, false, false, eliteDefeatOnly: true);
            await Exercise(game, 1, 0, false, false, encountersOnly: true);
            await Exercise(game, 2, 0, false, false, encountersOnly: true);
            MainFile.Logger.Info("ARCHITECT ENCOUNTERS PASSED: solo/party Elite defeats preserve snapshots and keep the native victory; Elite map node, native rewards, map return, fresh boss combat.");
            game.GetTree().Quit();
            return;
        }
        if (manual)
        {
            Require(NativeDemoSafety.SharedVisible && partySize is >= 1 and <= 4 &&
                !layoutOnly && !prototypeOnly, "manual inspection requires one visible party size");
            await Exercise(game, partySize!.Value, partySize <= 2 ? 0 : 8, false, false,
                manual: true, downfall: downfall);
            return;
        }
        var cases = partySize is { } size ? new[] { (size, size == 2 ? 0 : 8) } :
            layoutOnly ? [(4, 8)] : [(2, 0), (3, 8), (4, 8)];
        foreach (var (count, ascension) in cases)
            await Exercise(game, count, ascension, layoutOnly, prototypeOnly,
                stanceVfxOnly: stanceVfxOnly, audioOnly: audioOnly, layeringOnly: layeringOnly);
        if (layeringOnly)
        {
            MainFile.Logger.Info($"NATIVE CARD LAYERING PASSED: {partySize} corrupted hands yield to native screens.");
            game.GetTree().Quit();
            return;
        }
        if (audioOnly)
            MainFile.Logger.Info("WATCHER AUDIO SMOKE PASSED: native SFX PCM, local-only loops, all-owner cues, Ancient/map/floor and combat/run cleanup.");
        if (stanceVfxOnly || audioOnly)
        {
            game.GetTree().Quit();
            return;
        }
        if (prototypeOnly)
        {
            MainFile.Logger.Info("NATIVE PARTY LAYOUT PROTOTYPE CAPTURED: A/B/C for 2-4 enemies; not a combat-suite result.");
            game.GetTree().Quit();
            return;
        }
        MainFile.Logger.Info(layoutOnly ? "NATIVE PARTY LAYOUT PASSED" :
            $"NATIVE PARTY PASSED: {(partySize?.ToString() ?? "2-4")} humans and saved enemies; counterpart names/targets, AOE, fixed HP, independent turns, separate Elite and boss.");
        game.GetTree().Quit();
    }

    private static async Task Exercise(NGame game, int count, int ascension, bool layoutOnly, bool prototypeOnly,
        bool manual = false, bool downfall = false, bool stanceVfxOnly = false, bool audioOnly = false,
        bool layeringOnly = false, bool encountersOnly = false, bool eliteDefeatOnly = false)
    {
        CharacterModel[] characters = [ModelDb.Character<Ironclad>(), ModelDb.Character<Defect>(),
            ModelDb.Character<Necrobinder>(), ModelDb.Character<Silent>()];
        var players = Enumerable.Range(0, count).Select(index =>
            Player.CreateForNewRun(characters[index], UnlockState.all, (ulong)index + 1)).ToArray();
        if (stanceVfxOnly)
            WatcherStanceVisualPlaytest.EnchantFixture(players);
        var snapshots = downfall ? NativeDownfallPlaytest.InspectionParty() : players.Select(player => manual || layoutOnly
            ? InspectionSnapshot(player)
            : CorruptedPlayerSnapshot.Capture(player)).ToArray();
        NativePartyHistory? history = null;
        if (CommandLineHelper.GetValue("architect-native-party-history") is { } historyPath)
        {
            var loaded = NativePartyHistory.Load(historyPath, count);
            history = loaded.Configuration;
            players = loaded.Players;
            snapshots = loaded.Opponents;
            ascension = loaded.Ascension;
            characters = players.Select(player => player.Character).ToArray();
        }
        var historyLoadouts = history == null ? null : players.Select(player => player.ToSerializable()).ToArray();
        var run = RunState.CreateForNewRun(players,
            [ModelDb.Act<Overgrowth>().ToMutable(), ModelDb.Act<Hive>().ToMutable(), ModelDb.Act<Glory>().ToMutable()],
            [], GameMode.Standard, false, ascension, history?.Seed ?? $"ARCHITECT-PARTY-{count}-{ascension}");
        var manager = RunManager.Instance;
        manager.SetUpTest(run, new NetSingleplayerGameService(), disableCombatStateSync: true,
            shouldSave: eliteDefeatOnly && count == 1);
        // SetUpTest applies new-run Ascension penalties. Histories already include those changes.
        if (historyLoadouts != null)
            NativePartyHistory.RestoreAfterInitialization(players, historyLoadouts);
        manager.GenerateRooms();
        ArchitectLifecycle.AppendAct(run);
        var state = ArchitectRun.Get(run);
        if (count == 1)
        {
            state.EntrySnapshot = new CorruptedPlayerEnvelope { Revision = 1, Snapshot = snapshots[0] };
            state.Entered = true;
        }
        else
        {
            var participants = players.Select((player, index) =>
                new SuccessorParticipant(player.NetId, Guid.Parse((index + 1).ToString("x32")))).ToArray();
            var origin = new FrozenCorruptedParty
            {
                RunId = $"native-party-{count}-{ascension}", HostNetId = 1,
                HostProfileUuid = participants[0].ProfileUuid, Participants = participants,
                GroupKey = SuccessorGroup.Key(participants.Select(participant => participant.ProfileUuid)),
                Lineage = null
            };
            var frozen = origin with
            {
                Lineage = new CorruptedPartyEnvelope
                {
                    HostProfileUuid = origin.HostProfileUuid, GroupKey = origin.GroupKey, Revision = 1,
                    TerminalRunId = "prior-" + origin.RunId, Outcome = "ArchitectWin",
                    Members = participants.Select((participant, index) =>
                        new CorruptedPartyMember(participant.ProfileUuid, snapshots[index])).Reverse().ToArray()
                }
            };
            frozen.Validate(players.Select(player => player.NetId).ToArray(), 1);
            state.BindOrigin(origin);
            state.EnterParty(frozen);
        }
        var savedCharacters = snapshots.Select(snapshot => ModelDb.All.OfType<CharacterModel>()
            .Single(character => character.Id.ToString() == snapshot.CharacterId));
        await PreloadManager.LoadRunAssets(characters.Take(count).Concat(savedCharacters).Distinct());
        manager.Launch();
        game.RootSceneContainer.SetCurrentScene(NRun.Create(run));
        if (audioOnly)
            WatcherAudioPlaytest.Begin(game);
        await manager.EnterAct(3, doTransition: false);
        if (encountersOnly)
        {
            await ArchitectPlaytest.WaitFor(() => NMapScreen.Instance?.IsOpen == true);
            NMapScreen.Instance!.SetMap(run.Map, run.Rng.Seed, clearDrawings: false);
            NMapScreen.Instance.SetMap(run.Map, run.Rng.Seed, clearDrawings: false);
            await game.AwaitProcessFrame();
            var points = NMapScreen.Instance!.FindChildren("*", "", true, false).OfType<NMapPoint>().ToArray();
            Require(points.Length == 5 && points.All(point => game.GetViewport().GetVisibleRect()
                .Encloses(point.GetGlobalRect().Grow(24f))), "five-node map fits the viewport");
            var bossPoint = points.Single(point => point.Point == run.Map.BossMapPoint);
            var elitePoint = points.Single(point => point.Point.PointType == MegaCrit.Sts2.Core.Map.MapPointType.Elite);
            var bossBounds = bossPoint.GetGlobalRect()
                .Merge(bossPoint.GetNode<Control>("%PlaceholderImage").GetGlobalRect());
            var eliteBounds = elitePoint.GetGlobalRect()
                .Merge(elitePoint.GetNode<Control>("%Icon").GetGlobalRect());
            MainFile.Logger.Info($"ENCOUNTER MAP BOUNDS: boss={bossBounds}, elite={eliteBounds}");
            Require(!bossBounds.Grow(12f).Intersects(eliteBounds.Grow(24f)),
                "the Elite icon and hitbox are separate from the Architect artwork");
            await Task.Delay(4000);
            await NativeDemoPlaytest.Capture("encounters-map");
        }
        if (audioOnly)
            await WatcherAudioPlaytest.Ancient(game, players[0]);
        await ArchitectPlaytest.EnterCorruptedElite(run);
        await Ready(players, 1);
        var combat = players[0].Creature.CombatState!;
        var bossProbe = new Creature(ArchitectModels.Boss.ToMutable(), CombatSide.Enemy, null);
        bossProbe.ScaleMonsterHpForMultiplayer(combat.Encounter, count, 3);
        Require(bossProbe.MaxHp == (int)Creature.ScaleHpForMultiplayer(
                bossProbe.Monster!.MaxInitialHp, combat.Encounter, count, 2),
            $"{count}: native boss HP initialization supports Act 4");
        var enemies = combat.Enemies.Where(creature => creature.Monster is CorruptedPlayer).ToArray();
        var actors = enemies.Select(creature => ((CorruptedPlayer)creature.Monster!).Native!).ToArray();
        if (eliteDefeatOnly)
        {
            Require(enemies.Length == count, "Elite defeat fixture has every corrupted opponent");
            await ExerciseEliteDefeat(run);
            await game.ReturnToMainMenu();
            return;
        }
        if (encountersOnly)
        {
            ArchitectMusicPlaytest.AssertEliteMusic(checkDecoder: true);
            await CreatureCmd.Kill(enemies[0], true);
            await CombatManager.Instance.CheckWinCondition();
            if (enemies.Length > 1)
            {
                ArchitectMusicPlaytest.AssertEliteMusic();
                await CreatureCmd.Kill(enemies.Skip(1).ToArray(), true);
            }
            await ArchitectPlaytest.EnterBossAfterElite(run);
            var music = ArchitectMusicPlaytest.AssertPlaying(checkDecoder: true);
            await NativeDemoPlaytest.Capture("encounters-boss");
            await game.ReturnToMainMenu();
            ArchitectMusicPlaytest.AssertStopped(music);
            return;
        }
        if (layeringOnly)
        {
            await NativeEnemyResourcePlaytest.VerifyScreenLayering(game, players,
                enemies.Select(enemy => CorruptedPlayerTelegraph.Of(enemy.GetCreatureNode()!)).ToArray());
            await game.ReturnToMainMenu();
            return;
        }
        if (stanceVfxOnly)
        {
            await WatcherStanceVisualPlaytest.Run(game, players, actors);
            return;
        }
        if (audioOnly)
        {
            await WatcherAudioPlaytest.Combat(game, players, actors);
            return;
        }
        if (manual)
        {
            Require(enemies.Length == count && combat.Players.Count == count && run.Players.Count == count,
                $"{count}: complete manual party loaded");
            if (history != null)
            {
                foreach (var actor in actors)
                {
                    var expected = snapshots[((CorruptedPlayer)actor.Body.Monster!).FormationIndex];
                    Require(actor.Player.Character.Id.ToString() == expected.CharacterId &&
                        actor.Player.Deck.Cards.Count == expected.Deck.Length &&
                        actor.Body.MaxHp == CorruptedPlayerHealth.CalculateMaxHp(expected.MaxHp,
                            CorruptedAscension.Has(run, AscensionLevel.ToughEnemies)),
                        "history opponent character, complete deck and scaled HP restored");
                }
                history.WriteReceipt(players, snapshots, ascension);
            }
            if (downfall)
                foreach (var actor in actors)
                {
                    actor.AssertIdentity();
                    Require(actor.DownfallInitialized && actor.Cards.Count == 5 &&
                        actor.Cards.All(card => actor.UnsupportedReason(card) == null) &&
                        actor.State.Hand.Cards.Count == 5,
                        $"{actor.Player.Character.Id}: all five Downfall showcase cards ready");
                }
            await NativeDemoPlaytest.Capture($"party-{count}-manual-opening");
            MainFile.Logger.Info($"NATIVE PARTY MANUAL READY: {count} humans and {count} corrupted enemies; unsaved local simulation, no automated turns.");
            return;
        }
        if (prototypeOnly)
        {
            await CorruptedPartyLayoutPrototype.Capture(game, enemies);
            await game.ReturnToMainMenu();
            return;
        }
        Require(enemies.Length == count && combat.Players.Count == count && run.Players.Count == count,
            $"{count}: complete party loaded without enrolling private actors");
        Require(actors.Select(actor => actor.Player.NetId).Distinct().Count() == count,
            $"{count}: all private actors have different identities");
        for (var index = 0; index < count; index++)
        {
            actors[index].AssertIdentity();
            var expected = CorruptedPlayerHealth.CalculateMaxHp(snapshots[count - index - 1].MaxHp,
                CorruptedAscension.Has(run, AscensionLevel.ToughEnemies));
            Require(enemies[index].MaxHp == expected, $"{count}: member {index} has exactly {expected} HP");
            enemies[index].ScaleMonsterHpForMultiplayer(combat.Encounter, count, 3);
            Require(enemies[index].MaxHp == expected, $"{count}: native multiplayer cannot add HP scaling");
            var counterpart = players[count - index - 1];
            Require(((CorruptedPlayer)enemies[index].Monster!).FormationIndex == count - index - 1,
                $"{count}: reversed lineage retains host-first formation");
            Require(enemies[index].Monster!.Title.GetFormattedText() ==
                $"Corrupted {PlatformUtil.GetPlayerName(manager.NetService.Platform, counterpart.NetId)}",
                $"{count}: member {index} is named for its matched human, not its saved character");
            var strike = combat.CreateCard<StrikeIronclad>(actors[index].Player);
            var area = combat.CreateCard<DaggerSpray>(actors[index].Player);
            var random = combat.CreateCard<SwordBoomerang>(actors[index].Player);
            Require(actors[index].SelectTarget(strike) == counterpart.Creature,
                $"{count}: reordered member {index} targets its own human");
            Require(actors[index].SelectTarget(area) == null && actors[index].SelectTarget(random) == null &&
                players.All(player => actors[index].View.HittableEnemies.Contains(player.Creature)),
                $"{count}: AOE and random effects retain the complete opponent pool");
            var counterpartHp = counterpart.Creature.CurrentHp;
            try
            {
                counterpart.Creature.SetCurrentHpInternal(0);
                Require(actors[index].SelectTarget(strike) ==
                    players.First(player => player != counterpart).Creature,
                    $"{count}: dead counterpart falls back to a living human");
            }
            finally
            {
                counterpart.Creature.SetCurrentHpInternal(counterpartHp);
            }
            Require(actors[index].SelectTarget(strike) == counterpart.Creature,
                $"{count}: revived counterpart is preferred again");
            combat.RemoveCard(strike);
            combat.RemoveCard(area);
            combat.RemoveCard(random);
        }
        await NativeDemoPlaytest.Capture($"party-{count}-opening");
        Require(actors.All(actor => actor.Player.Character is not Necrobinder || actor.State.Pets.Count > 0),
            $"{count}: every corrupted Necrobinder starts with Osty");
        foreach (var pet in actors.SelectMany(actor => actor.State.Pets))
            Require(pet.GetCreatureNode() is { IsInteractable: true } petNode && petNode.Hitbox.MouseFilter == Control.MouseFilterEnum.Stop,
                $"{count}: Corrupted Player pet {pet.Monster?.Id.Entry} can be hovered and targeted");
        var panels = enemies.Select(enemy => CorruptedPlayerTelegraph.Of(enemy.GetCreatureNode()!)).ToArray();
        var bindings = enemies.SelectMany(enemy => enemy.GetCreatureNode()!.Visuals
            .FindChildren("BoundEcho*", recursive: true, owned: false).OfType<CorruptedPlayerBinding>()).ToArray();
        Require(bindings.Length == count * 2, $"{count}: every body has two binding layers");
        var geometryBuilds = bindings.Select(binding => binding.GeometryBuildCount).ToArray();
        var effects = enemies.Select(enemy => enemy.GetCreatureNode()!.Visuals
            .GetNode<CorruptedPlayerCorruption>("BoundEcho")).ToArray();
        var compositorUpdates = effects.Select(effect => effect.GeometryUpdateCount).ToArray();
        var refreshes = panels.Select(panel => panel.ContentRefreshCount).ToArray();
        var layoutUpdates = panels.Select(panel => panel.LayoutUpdateCount).ToArray();
        var partyRebuilds = panels[0].PartyLayoutRebuildCount;
        for (var frame = 0; frame < 10; frame++)
            await game.AwaitProcessFrame();
        Require(bindings.Select(binding => binding.GeometryBuildCount).SequenceEqual(geometryBuilds),
            $"{count}: animated bindings retain cached geometry on idle frames");
        Require(panels.Select(panel => panel.ContentRefreshCount).SequenceEqual(refreshes),
            $"{count}: idle party HUDs do not refresh content");
        Require(effects.Select(effect => effect.GeometryUpdateCount).SequenceEqual(compositorUpdates),
            $"{count}: idle compositors do not resubmit geometry uniforms");
        Require(panels.Select(panel => panel.LayoutUpdateCount).SequenceEqual(layoutUpdates) &&
            panels[0].PartyLayoutRebuildCount == partyRebuilds,
            $"{count}: unchanged party positions do not rebuild shared or individual layouts");
        await CorruptionVisualPlaytest.AssertCachedUpdates(game, enemies[0].GetCreatureNode()!);
        var anchor = enemies[0].GetCreatureNode()!;
        var originalPosition = anchor.Position;
        var contentSize = game.GetWindow().ContentScaleSize;
        try
        {
            anchor.Position += new Vector2(12, 0);
            await game.AwaitProcessFrame();
            await game.AwaitProcessFrame();
            Require(panels[0].PartyLayoutRebuildCount > partyRebuilds &&
                panels[0].LayoutUpdateCount > layoutUpdates[0],
                $"{count}: moving an actor invalidates party spacing and panel placement");
            var layoutsBeforeResize = panels[0].LayoutUpdateCount;
            game.GetWindow().ContentScaleSize = contentSize + new Vector2I(80, 40);
            await game.AwaitProcessFrame();
            await game.AwaitProcessFrame();
            Require(panels[0].LayoutUpdateCount > layoutsBeforeResize,
                $"{count}: resizing the viewport invalidates cached panel placement");
            var layoutsBeforePanelResize = panels[0].LayoutUpdateCount;
            panels[0].Size += new Vector2(0, 10);
            await game.AwaitProcessFrame();
            await game.AwaitProcessFrame();
            Require(panels[0].LayoutUpdateCount > layoutsBeforePanelResize,
                $"{count}: deferred panel sizing invalidates cached placement");
        }
        finally
        {
            anchor.Position = originalPosition;
            game.GetWindow().ContentScaleSize = contentSize;
        }
        await game.AwaitProcessFrame();
        await game.AwaitProcessFrame();
        var bounds = panels.Select(panel => panel.GetGlobalTransform() * new Rect2(Vector2.Zero, panel.Size)).ToArray();
        Require(bounds.All(rect => game.GetViewport().GetVisibleRect().Encloses(rect)),
            $"{count}: all party hand previews remain on screen");
        Require(bounds.All(rect => rect.Position.Y >= 99f), $"{count}: previews stay below the top toolbar");
        for (var index = 0; index < bounds.Length; index++)
            Require(bounds.Skip(index + 1).All(other => !bounds[index].Intersects(other)),
                $"{count}: member {index} preview does not overlap another member");
        await VerifyHandHover(game, panels);
        await NativeEnemyResourcePlaytest.VerifyScreenLayering(game, players, panels);
        await NativeEnemyResourcePlaytest.Verify(game, actors.Select(actor => actor.Player).ToArray(), panels);
        await NativeEnemyResourcePlaytest.VerifyFullRelicBar(game, players[0], panels);
        if (layoutOnly)
        {
            await game.ReturnToMainMenu();
            return;
        }

        var finishTargetingProbe = count == 2 ? PrepareTargetingProbe(players, actors) : null;
        await EndTurn(players, 2);
        finishTargetingProbe?.Invoke();
        Require(actors.All(actor => actor.CompletedTurns == 1), $"{count}: every saved member plays one native turn");
        var context = new ThrowingPlayerChoiceContext();
        await PowerCmd.Apply<ExtraTurnPower>(context, enemies[0], 1, enemies[0], null);
        await EndTurn(players, 3);
        Require(actors[0].CompletedTurns == 3 && actors.Skip(1).All(actor => actor.CompletedTurns == 2),
            $"{count}: extra turns do not advance other corrupted players");
        await NativeCombatOwnershipPlaytest.Party(players, actors);

        await CreatureCmd.Kill(enemies[0], force: true);
        Require(actors[0].Cleaned && actors.Skip(1).All(actor => !actor.Cleaned),
            $"{count}: an early death cleans only its own actor");
        Require(!HasEnergyCounter(panels[0]) && panels.Skip(1).All(HasEnergyCounter),
            $"{count}: an early death detaches only its own energy icon");
        Require(!HasStarCounter(panels[0]) && panels.Skip(1).All(HasStarCounter),
            $"{count}: an early death detaches only its own star icon");
        Require(!combat.Enemies.Any(creature => creature.Monster is ArchitectBoss),
            $"{count}: Architect is absent while any corrupted member remains");
        await CreatureCmd.Damage(context, enemies.Skip(1), 10000, ValueProp.Unpowered | ValueProp.Unblockable,
            players[0].Creature);
        Require(!combat.Enemies.Any(creature => creature.Monster is ArchitectBoss) &&
            !combat.Enemies.Any(creature => creature.Monster is CorruptedPlayer) && actors.All(actor => actor.Cleaned),
            $"{count}: the final AoE cleans every actor without spawning the Architect");
        Require(panels.All(panel => !HasEnergyCounter(panel)),
            $"{count}: the final AoE detaches all defeated energy icons");
        Require(panels.All(panel => !HasStarCounter(panel)),
            $"{count}: the final AoE detaches all defeated star icons");
        await ArchitectPlaytest.EnterBossAfterElite(run);
        combat = players[0].Creature.CombatState!;
        var boss = combat.Enemies.Single(creature => creature.Monster is ArchitectBoss);
        Require(boss.MaxHp == (int)Creature.ScaleHpForMultiplayer(boss.Monster!.MaxInitialHp, combat.Encounter, count, 2),
            $"{count}: Architect uses the native final-act boss HP tier");
        await NativeDemoPlaytest.Capture($"party-{count}-boss");
        var limit = (int)Creature.ScaleHpForMultiplayer(ascension >= 8 ? 200 : 300,
            combat.Encounter, count, 2);
        var invincible = boss.GetPower<ArchitectInvinciblePower>()!;
        Require(invincible.Amount == limit && invincible.DisplayAmount == limit &&
            invincible.DynamicVars["Remaining"].IntValue == limit,
            $"{count}: Architect damage cap uses the same native final-act boss scaling as HP ({limit})");
        var bossHp = boss.CurrentHp;
        foreach (var player in players)
            await CreatureCmd.Damage(context, boss, limit - 1, ValueProp.Unpowered | ValueProp.Unblockable,
                player.Creature);
        Require(boss.CurrentHp == bossHp - limit && invincible.DisplayAmount == 0 &&
            invincible.DynamicVars["Remaining"].IntValue == 0 && boss.HpDisplay == HpDisplay.InfiniteWithNumbers,
            $"{count}: human players share one scaled damage budget");
        await EndTurn(players, 2);
        Require(invincible.Amount == limit && invincible.DisplayAmount == limit &&
            invincible.DynamicVars["Remaining"].IntValue == limit && boss.HpDisplay == HpDisplay.Normal,
            $"{count}: the next Architect turn restores the scaled budget without scaling it again");
        await game.ReturnToMainMenu();
    }

    private static bool HasEnergyCounter(CorruptedPlayerTelegraph panel) =>
        GodotObject.IsInstanceValid(panel) && panel.StatusIcon("Energy") is { } icon && icon.IsInsideTree();

    private static CorruptedPlayerSnapshot InspectionSnapshot(Player player)
    {
        var original = CorruptedPlayerSnapshot.Capture(player);
        var pool = ModelDb.AllCards.Where(card => card.Pool == player.Character.CardPool &&
        card.Rarity is CardRarity.Common or CardRarity.Uncommon or CardRarity.Rare)
        .OrderBy(card => card.Id.Entry, StringComparer.Ordinal).ToArray();
        var cards = pool.Where(card => card.Type == CardType.Attack).Take(2)
        .Concat(pool.Where(card => card.Type == CardType.Skill).Take(2))
        .Concat(pool.Where(card => card.Type == CardType.Power).Take(1))
        .Select(card => card.ToMutable()).ToArray();
        Require(cards.Length == 5, $"{player.Character.Id}: inspection deck has five distinct non-basic cards");
        cards[0].UpgradeInternal();
        var deck = cards.Select(card => JsonSerializer.SerializeToElement(card.ToSerializable(),
        JsonSerializationUtility.GetTypeInfo<SerializableCard>())).ToArray();
        MainFile.Logger.Info($"MANUAL PARTY DECK {player.Character.Id}: {string.Join(", ", cards.Select(card => card.Id.Entry))}");
        return original with
        {
        Deck = deck,
        ContentHash = CorruptedPlayerSnapshot.Hash(original.CharacterId, original.MaxHp, deck)
        };
    }

    private static async Task VerifyHandHover(NGame game, CorruptedPlayerTelegraph[] panels)
    {
        var viewport = game.GetViewport();
        var previews = MegaCrit.Sts2.Core.Nodes.Rooms.NCombatRoom.Instance?.Ui ??
        throw new InvalidOperationException("The party hover probe requires the native preview container.");
        var disabled = viewport.GuiDisableInput;
        try
        {
        viewport.GuiDisableInput = false;
        for (var index = 0; index < panels.Length; index++)
        {
            var cards = panels[index].FindChildren("CorruptedPlayerCard", recursive: true, owned: false)
                .OfType<Button>().ToArray();
            Require(cards.Length > 0, $"{panels.Length}: member {index} has hoverable cards");
            foreach (var card in cards)
            {
                // Layout invalidation re-slots the hand, so a card can still be flying to its face.
                for (var frame = 0; frame < 600 && !card.GetChildren().OfType<NCard>().Any(); frame++)
                    await game.AwaitProcessFrame();
                var model = card.GetChildren().OfType<NCard>().SingleOrDefault()?.Model ??
                    throw new InvalidOperationException($"{panels.Length}: member {index} card never settled on its face");
                var rect = card.GetGlobalTransform() * new Rect2(Vector2.Zero, card.Size);
                foreach (var fraction in new[] { 0.2f, 0.5f, 0.8f })
                {
                    var point = rect.Position + rect.Size * new Vector2(0.5f, fraction);
                    viewport.PushInput(new InputEventMouseMotion { Position = point, GlobalPosition = point }, true);
                    await game.AwaitProcessFrame();
                    await game.AwaitProcessFrame();
                    var hovered = viewport.GuiGetHoveredControl();
                    Require(hovered == card || hovered != null && card.IsAncestorOf(hovered),
                        $"{panels.Length}: member {index} card hover at {point} reaches its face (actual: {hovered?.GetPath()})");
                    Require(previews.GetChildren().OfType<Control>().Any(node =>
                        node.IsVisibleInTree() && node.GetChildren().OfType<NCard>().Any(preview => preview.Model == model)),
                        $"{panels.Length}: member {index} mouse hover opens the full card");
                    var enlarged = previews.GetChildren().OfType<Control>().Single(node =>
                        node.IsVisibleInTree() && node.GetChildren().OfType<NCard>().Any(preview => preview.Model == model));
                    NativeEnemyResourcePlaytest.AssertPreviewPlacement(enlarged, card);
                }
            }
            await NativeDemoPlaytest.Capture($"party-{panels.Length}-member-{index}-hover");
        }
        }
        finally
        {
        viewport.PushInput(new InputEventMouseMotion { Position = new Vector2(10, 700) }, true);
        viewport.GuiDisableInput = disabled;
        }
    }

    private static bool HasStarCounter(CorruptedPlayerTelegraph panel) =>
        GodotObject.IsInstanceValid(panel) && panel.StatusIcon("Stars") is { } icon && icon.IsInsideTree();

    private static Action PrepareTargetingProbe(Player[] players, NativeCorruptedPlayer[] actors)
    {
        var combat = players[0].Creature.CombatState!;
        var completed = new List<Action>();
        var hp = Array.Empty<int>();
        foreach (var actor in actors)
        {
            foreach (var pile in actor.State.AllPiles)
                foreach (var card in pile.Cards.ToArray())
                {
                    pile.RemoveInternal(card);
                    combat.RemoveCard(card);
                }
            var strike = combat.CreateCard<StrikeIronclad>(actor.Player);
            var area = combat.CreateCard<DaggerSpray>(actor.Player);
            actor.State.Hand.AddInternal(strike);
            actor.State.Hand.AddInternal(area);
            var counterpart = players[actors.Length - Array.IndexOf(actors, actor) - 1];
            var played = 0;
            void BeforeTurn() => hp = players.Select(player => player.Creature.CurrentHp).ToArray();
            void AfterCard(CardModel card)
            {
                Require(card == strike || card == area, "targeting probe plays only its prepared cards");
                for (var index = 0; index < players.Length; index++)
                {
                    var expected = card == area ? 8 : players[index] == counterpart ? 6 : 0;
                    Require(hp[index] - players[index].Creature.CurrentHp == expected,
                        $"{card.Id.Entry}: player {players[index].NetId} receives exactly {expected} damage");
                }
                hp = players.Select(player => player.Creature.CurrentHp).ToArray();
                played++;
            }
            actor.TurnStarting += BeforeTurn;
            actor.CardPlayed += AfterCard;
            completed.Add(() =>
            {
                actor.TurnStarting -= BeforeTurn;
                actor.CardPlayed -= AfterCard;
                Require(played == 2, "each actor executes both its targeted attack and its AOE attack");
            });
        }
        return () =>
        {
            foreach (var finish in completed)
                finish();
        };
    }

    private static async Task EndTurn(Player[] players, int nextTurn)
    {
        foreach (var player in players)
            PlayerCmd.EndTurn(player, false);
        await Ready(players, nextTurn);
    }

    private static async Task ExerciseEliteDefeat(RunState run)
    {
        var music = ArchitectMusicPlaytest.AssertEliteMusic();
        var state = ArchitectRun.Get(run);
        Require(CorruptedPlayerStore.Commit($"elite-defeat-prior-{run.Players.Count}", "ArchitectWin",
            CorruptedPlayerSnapshot.Capture(run.Players[0])) != null, "seed the previous solo opponent");
        if (state.EntryParty is { } party)
            CorruptedPartyStore.Commit(CorruptedPlayerStore.ProfileDirectory, party.HostProfileUuid,
                party, "ArchitectWin", party.Lineage!.Members);
        var directory = CorruptedPlayerStore.ProfileDirectory;
        var before = Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
            .ToDictionary(path => path, File.ReadAllBytes);

        if (run.Players.Count > 1)
        {
            await CreatureCmd.Kill(run.Players[0].Creature, true);
            await CombatManager.Instance.CheckWinCondition();
            Require(!run.IsGameOver && state.Outcome == null && !ArchitectEnding.IsActive(run) &&
                NOverlayStack.Instance?.Peek() is not NGameOverScreen,
                "one dead party member does not end the Elite fight or capture decks");
            ArchitectMusicPlaytest.AssertEliteMusic();
        }
        await CreatureCmd.Kill(run.Players.Where(player => !player.Creature.IsDead)
            .Select(player => player.Creature).ToArray(), true);
        await CombatManager.Instance.CheckWinCondition();
        await ArchitectPlaytest.WaitFor(() => NOverlayStack.Instance?.Peek() is NGameOverScreen screen &&
            screen.GetNode<NGameOverContinueButton>("%ContinueButton").IsEnabled);
        ArchitectMusicPlaytest.AssertStopped(music);
        Require(run.IsGameOver && run.CurrentRoom?.IsVictoryRoom == true &&
            state.Outcome == null && state.SnapshotRevision == null && !ArchitectEnding.IsActive(run),
            "Elite defeat uses the native victory screen without an Architect outcome or corruption ending");
        if (RunManager.Instance.ShouldSave)
            Require(RunManager.Instance.History is { Win: true },
                "Elite defeat keeps the Act 3 victory, so Ascension still unlocks");
        Require(before.Keys.Order().SequenceEqual(Directory.GetFiles(directory, "*", SearchOption.AllDirectories).Order()) &&
            before.All(file => File.ReadAllBytes(file.Key).SequenceEqual(file.Value)),
            "Elite defeat preserves every solo/party snapshot and backup byte-for-byte");
        await NativeDemoPlaytest.Capture($"elite-defeat-{run.Players.Count}");
        MainFile.Logger.Info($"ELITE DEFEAT PASSED: {run.Players.Count} players; native victory; no capture or lineage changes.");
    }

    private static async Task Ready(Player[] players, int turn)
    {
        var deadline = DateTime.UtcNow.AddSeconds(180);
        while (players.Any(player => player.PlayerCombatState is not { Phase: PlayerTurnPhase.Play } state ||
                   state.TurnNumber != turn || !CombatManager.Instance.IsPartOfPlayerTurn(player)) ||
               CombatManager.Instance.IsStarting ||
               NativeCorruptedPlayer.In(players[0].Creature.CombatState!).Any(actor => !actor.HandPrepared))
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("Native party smoke timed out waiting for a complete player turn.");
            await NGame.Instance!.AwaitProcessFrame();
        }
    }

    private static void Require(bool condition, string description)
    {
        if (!condition)
            throw new InvalidOperationException("NATIVE PARTY ASSERTION FAILED: " + description);
        MainFile.Logger.Info("NATIVE PARTY ASSERT: " + description);
    }
}
