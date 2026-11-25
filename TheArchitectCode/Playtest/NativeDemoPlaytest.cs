using System.IO;
using System.Text.Json;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Acts;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Orbs;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Orbs;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.GameOverScreen;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using TheArchitect.TheArchitectCode.CorruptedPlayerCombat;
using TheArchitect.TheArchitectCode.Monsters;
using TheArchitect.TheArchitectCode.Persistence;
using TheArchitect.TheArchitectCode.UI;

namespace TheArchitect.TheArchitectCode.Playtest;

[HarmonyPatch(typeof(NGame), "LaunchMainMenu")]
internal static class NativeDemoPlaytest
{
    private static bool _started;
    private static void Postfix(NGame __instance, Task __result)
    {
        if (_started || !NativeDemoSafety.Enabled)
            return;
        _started = true;
        TaskHelper.RunSafely(RunSmoke(__instance, __result));
    }

    private static async Task RunSmoke(NGame game, Task menuReady)
    {
        try
        {
            await Demonstrate(game, menuReady);
        }
        catch (Exception exception)
        {
            MainFile.Logger.Error($"NATIVE SMOKE FAILED: {exception}");
            game.GetTree().Quit(1);
            throw;
        }
    }

    private static async Task Demonstrate(NGame game, Task menuReady)
    {
        await menuReady;
        if (CommandLineHelper.HasArg("architect-native-1080p"))
        {
            // Render at capture resolution even when the desktop shrinks the window to fit.
            game.GetWindow().ContentScaleSize = new Vector2I(1920, 1080);
            game.GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.Viewport;
        }
        if (NativeDemoSafety.SharedVisible)
        {
            var manualParty = CommandLineHelper.HasArg("architect-native-party-manual");
            game.GetWindow().Unfocusable = !manualParty;
            game.GetViewport().GuiDisableInput = !manualParty;
            game.AddChild(new NativeDemoObserver());
        }
        await Task.Delay(2000);
        if (CommandLineHelper.HasArg("architect-native-save-template"))
        {
            await ArchitectSavePlaytest.ExportTemplate(game);
            return;
        }
        if (CommandLineHelper.HasArg("architect-native-save-input"))
        {
            await ArchitectSavePlaytest.LoadFixture(game);
            return;
        }
        if (CommandLineHelper.HasArg("architect-native-watcher-background"))
        {
            await WatcherBackgroundPlaytest.Run(game);
            return;
        }
        if (CommandLineHelper.HasArg("architect-native-stance-tooltips"))
        {
            await WatcherTooltipPlaytest.RunFocused(game);
            return;
        }
        if (CommandLineHelper.HasArg("architect-native-watcher-audio"))
        {
            await NativePartyPlaytest.Run(game, partySize: 2, audioOnly: true);
            return;
        }
        if (CommandLineHelper.HasArg("architect-native-downfall-party"))
        {
            await NativePartyPlaytest.Run(game, partySize: 4,
                manual: CommandLineHelper.HasArg("architect-native-party-manual"), downfall: true);
            return;
        }
        if (NativeDownfallPlaytest.RequestedCharacter is { } downfallCharacter)
        {
            await NativeDownfallPlaytest.Run(game, downfallCharacter);
            return;
        }
        if (CommandLineHelper.HasArg("architect-native-downfall-matchup"))
        {
            await NativeDownfallPlaytest.Run(game, "Hexaghost", matchup: true);
            return;
        }
        if (CommandLineHelper.HasArg("architect-native-ending"))
        {
            await ArchitectEndingPlaytest.Run(game);
            return;
        }
        if (CommandLineHelper.HasArg("architect-native-deck-preview"))
        {
            await DeckPreviewPlaytest.Run(game);
            return;
        }
        if (CommandLineHelper.HasArg("architect-native-encounters"))
        {
            await NativePartyPlaytest.Run(game, encountersOnly: true);
            return;
        }
        var partySize = Enumerable.Range(1, 4).FirstOrDefault(count =>
            CommandLineHelper.HasArg($"architect-native-party-{count}"));
        if (CommandLineHelper.HasArg("architect-native-card-layering"))
        {
            await NativePartyPlaytest.Run(game, partySize: partySize == 0 ? 4 : partySize, layeringOnly: true);
            return;
        }
        if (CommandLineHelper.HasArg("architect-native-stance-vfx"))
        {
            await WatcherStanceVisualPlaytest.CheckShaderBounds(game);
            await NativePartyPlaytest.Run(game, partySize: 3, stanceVfxOnly: true);
            return;
        }
        if (CommandLineHelper.HasArg("architect-native-party-layout-prototype"))
        {
            await NativePartyPlaytest.Run(game, prototypeOnly: true);
            return;
        }
        if (partySize != 0 || CommandLineHelper.HasArg("architect-native-party") ||
            CommandLineHelper.HasArg("architect-native-party-layout"))
        {
            await NativePartyPlaytest.Run(game, CommandLineHelper.HasArg("architect-native-party-layout"),
                partySize == 0 ? null : partySize,
                manual: CommandLineHelper.HasArg("architect-native-party-manual"));
            return;
        }
        if (CommandLineHelper.HasArg("architect-native-violet-lotus"))
        {
            await NativeVioletLotusPlaytest.Run(game);
            return;
        }
        if (CommandLineHelper.HasArg("architect-native-enchantment-art"))
        {
            await EnchantmentArtPlaytest.Run(game);
            return;
        }
        if (CommandLineHelper.HasArg("architect-native-relic-art"))
        {
            await UnwrittenPlaytest.RenderRelicArt(game);
            return;
        }
        if (CommandLineHelper.HasArg("architect-native-saved-run"))
        {
            await NativeSavedRunPlaytest.Run(game);
            return;
        }
        if (CommandLineHelper.HasArg("architect-native-ancient"))
        {
            await UnwrittenPlaytest.Run(game);
            return;
        }
        if (CommandLineHelper.HasArg("architect-corruption-visuals"))
        {
            await CorruptionVisualPlaytest.Run(game);
            return;
        }
        game.GetWindow().Title = $"The Architect - NATIVE {Path.GetFileName(NativeDemoSafety.RuntimePath)}";
        var run = await game.StartNewSingleplayerRun(Player.CreateForNewRun(ModelDb.Character<Ironclad>(), SaveManager.Instance.GenerateUnlockStateFromProgress(), 1), true,
            [ModelDb.Act<Overgrowth>(), ModelDb.Act<Hive>(), ModelDb.Act<Glory>()],
            [], "ARCHITECT-NATIVE-INTEGRATION", GameMode.Standard, false);
        Require(RunManager.Instance.ShouldSave, "disposable native save path enabled");
        var input = Path.Combine(NativeDemoSafety.RuntimePath, "snapshot-input.json");
        var destination = ProjectSettings.GlobalizePath(SaveManager.Instance.GetProfileScopedPath("TheArchitect/corrupted_player_snapshot.json"));
        Require(destination.StartsWith(NativeDemoSafety.RuntimePath + "/", StringComparison.Ordinal),
            "snapshot destination is disposable");
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        if (CommandLineHelper.HasArg("architect-native-attack-vfx"))
            NativeAttackVfxPlaytest.PrepareSnapshot();
        else
            File.Copy(input, destination, overwrite: true);
        if (CommandLineHelper.HasArg("architect-native-nondefect"))
        {
            CardModel[] probe = [ModelDb.Card<Zap>().ToMutable(), ModelDb.Card<Coolheaded>().ToMutable(),
                ModelDb.Card<Defragment>().ToMutable(), ModelDb.Card<Capacitor>().ToMutable(), ModelDb.Card<Dualcast>().ToMutable()];
            var cards = probe.Select(c => JsonSerializer.SerializeToElement(c.ToSerializable(),
                JsonSerializationUtility.GetTypeInfo<SerializableCard>())).ToArray();
            var character = ModelDb.Character<Ironclad>().Id.ToString();
            CorruptedPlayerStore.Commit("non-defect-probe", "Probe", new CorruptedPlayerSnapshot(character, 80, cards,
                CorruptedPlayerSnapshot.Hash(character, 80, cards)));
        }
        if (CommandLineHelper.HasArg("architect-native-fool"))
            NativeFoolPlaytest.CommitSnapshot();
        var expected = CorruptedPlayerStore.Load() ?? throw new InvalidOperationException("Snapshot input not loaded.");
        if (CommandLineHelper.HasArg("architect-native-attack-vfx"))
        {
            await NativeAttackVfxPlaytest.Run(game, run, expected);
            return;
        }
        await Task.Delay(1500);
        var result = new DevConsole(shouldAllowDebugCommands: true).ProcessCommand("architect");
        if (!result.success || result.task == null)
            throw new InvalidOperationException($"Architect entry failed: {result.msg}");
        await result.task;
        Require(ArchitectRun.Get(run).EntrySnapshot?.Snapshot?.ContentHash == expected.Snapshot!.ContentHash,
            "normal encounter entry captured the real saved snapshot");
        var human = run.Players.Single();
        await UnwrittenPlaytest.ChooseBuildGift(human);
        await WaitFor(() => NMapScreen.Instance?.IsOpen == true);
        // Let the act banner fade so the capture shows the map.
        await Task.Delay(4000);
        await Capture("map");
        var rest = run.Map.StartingMapPoint.Children.Single();
        await RunManager.Instance.EnterMapCoord(rest.coord);
        await Task.Delay(500);
        await Capture("rest");
        await RunManager.Instance.EnterMapCoord(rest.Children.Single().coord);
        await Task.Delay(500);
        await Capture("shop");
        await ArchitectPlaytest.EnterCorruptedElite(run);
        await PlayerTurn(human, 1);
        ArchitectMusicPlaytest.AssertEliteMusic();
        var combat = human.Creature.CombatState!;
        var monster = (CorruptedPlayer)combat.Enemies.Single().Monster!;
        var actor = monster.Native ?? throw new InvalidOperationException("Native actor not bound.");
        actor.AssertIdentity();
        Require(actor.HandPrepared && actor.State.Hand.Cards.Count > 0,
            "opening Corrupted Player hand is already drawn during the first human turn");
        Require(actor.Player.Character.Id.ToString() == expected.Snapshot.CharacterId &&
            actor.Player.Deck.Cards.Count == expected.Snapshot.Deck.Length, "saved character and entire deck restored");
        Require(actor.Player.Deck.Cards.Select(c => (Id: (ModelId?)c.Id, c.CurrentUpgradeLevel))
            .SequenceEqual(expected.Snapshot.RestoreDeck().Select(c => (c.Id, c.CurrentUpgradeLevel))),
            "all saved card IDs and upgrades restored");
        Require(combat.Players.Count == 1 && run.Players.Count == 1, "actor not enrolled in party or co-op scaling");
        Require(actor.Body.GetCreatureNode()?.OrbManager is { } manager &&
            manager.GetNode<Control>("%Orbs").GetChildCount() == actor.State.OrbQueue.Capacity,
            "native orb manager and initial slots attached for the saved character");
        await InspectCorruptedPlayerDisplay(game, actor);
        if (CommandLineHelper.HasArg("architect-native-previews"))
        {
            await NativeMechanicsPlaytest.Run(human, actor, previewsOnly: true);
            game.GetTree().Quit();
            return;
        }
        game.GetViewport().GuiReleaseFocus();
        if (!NativeDemoSafety.SharedVisible)
            Input.WarpMouse(game.GetViewportRect().Size / 2f);
        await Task.Delay(2500);
        await Capture("corrupted-player-display");
        var rngBefore = "";
        actor.TurnStarting += () => rngBefore = AllRng(human);
        actor.TurnFinished += () => Require(rngBefore == AllRng(human), "actor turn left human run/player RNG unchanged");
        var context = new ThrowingPlayerChoiceContext();
        var damageDealt = human.ExtraFields.DamageDealt;
        await HumanPlay<Neutralize>(human, actor.Body);
        Require(human.ExtraFields.DamageDealt == damageDealt + 3, "human damage metric preserved");
        await Capture("opening");
        for (var turn = 1; turn <= 5; turn++)
        {
            PlayerCmd.EndTurn(human, false);
            await PlayerTurn(human, turn + 1);
            Require(actor.CompletedTurns == turn, "native turn and side-end cleanup completed");
            var orbNodes = actor.Body.GetCreatureNode()!.OrbManager!.GetNode<Control>("%Orbs").GetChildren().OfType<NOrb>().ToArray();
            Require(orbNodes.Length >= actor.State.OrbQueue.Capacity &&
                actor.State.OrbQueue.Orbs.All(orb => orbNodes.Any(node => node.Model == orb)),
                "native orb slots and live orb models are rendered");
            actor.AssertIdentity();
            AssertCorruptedPlayerHandPosition(actor);
            if (turn == 1)
                await InspectCorruptedPlayerDisplay(game, actor);
            await Capture($"turn-{turn}");
            await CreatureCmd.Heal(human.Creature, human.Creature.MaxHp);
        }
        Require(actor.Player.RunState.Rng.Shuffle.ToSerializable().counter > 0, "private shuffle RNG advanced");
        Require(ArchitectRun.Get(run).EntrySnapshot!.Snapshot!.ContentHash == expected.Snapshot.ContentHash,
            "native execution preserved the raw captured deck");
        if (CommandLineHelper.HasArg("architect-native-loss"))
        {
            actor.Body.RemoveAllPowersInternalExcept();
            human.Creature.RemoveAllPowersInternalExcept();
            OrbCmd.RemoveSlots(actor.Player, actor.State.OrbQueue.Capacity);
            foreach (var pile in actor.State.AllPiles)
                foreach (var card in pile.Cards.ToArray())
                {
                    pile.RemoveInternal(card);
                    combat.RemoveCard(card);
                }
            actor.State.Hand.AddInternal(combat.CreateCard<TwinStrike>(actor.Player));
            for (var i = 0; i < 4; i++)
                actor.State.Hand.AddInternal(combat.CreateCard<Wound>(actor.Player));
            await CreatureCmd.Damage(context, human.Creature, human.Creature.CurrentHp - 1,
                ValueProp.Unblockable | ValueProp.Unpowered, human.Creature);
            MainFile.Logger.Info("NATIVE loss probe: first hit of native TwinStrike is lethal; remaining hit must not re-target.");
            PlayerCmd.EndTurn(human, false);
            await Finish(game, run, actor, expected.Revision, "ArchitectLoss");
            return;
        }
        await SaveManager.Instance.SaveRun(null);
        var saved = SaveManager.Instance.LoadRunSave().SaveData ?? throw new InvalidOperationException("Disposable room save missing.");
        var oldActor = actor;
        await game.ReturnToMainMenu();
        Require(oldActor.Cleaned, "actor cleaned on save-and-quit");
        run = RunState.FromSerializable(saved);
        await RunManager.Instance.SetUpSavedSingleplayer(run, saved);
        await game.LoadRun(run, saved.PreFinishedRoom);
        human = run.Players.Single();
        await PlayerTurn(human, 1);
        ArchitectMusicPlaytest.AssertEliteMusic();
        combat = human.Creature.CombatState!;
        actor = ((CorruptedPlayer)combat.Enemies.Single(c => c.Monster is CorruptedPlayer).Monster!).Native!;
        actor.TurnStarting += () => rngBefore = AllRng(human);
        actor.TurnFinished += () => Require(rngBefore == AllRng(human), "reloaded actor turn left human run/player RNG unchanged");
        Require(actor.CompletedTurns == 0 && actor.HandPrepared &&
            actor.Player.Deck.Cards.Count == expected.Snapshot.Deck.Length &&
            ArchitectRun.Get(run).EntrySnapshot!.Snapshot!.ContentHash == expected.Snapshot.ContentHash,
            "native room-boundary reload reconstructed the same saved deck without fixture or old actor state");
        if (CommandLineHelper.HasArg("architect-native-fool"))
            await NativeFoolPlaytest.Run(game, human, actor);
        else if (!CommandLineHelper.HasArg("architect-native-nondefect") &&
            !CommandLineHelper.HasArg("architect-native-media"))
            await NativeMechanicsPlaytest.Run(human, actor);
        OrbCmd.RemoveSlots(actor.Player, actor.State.OrbQueue.Capacity);
        await OrbCmd.AddSlots(actor.Player, 2);
        await OrbCmd.Channel<LightningOrb>(context, actor.Player);
        await OrbCmd.Channel<LightningOrb>(context, actor.Player);
        var actorNode = actor.Body.GetCreatureNode()!;
        var orbManager = actorNode.OrbManager!;
        Require(actor.State.OrbQueue.Orbs.Count == 2 && orbManager.Visible,
            "handoff starts with two live lightning orbs");
        var observedOrbCleanup = false;
        void AfterActorRemoved(ICombatState _)
        {
            if (actor.Body.CombatState != null)
                return;
            Require(MegaCrit.Sts2.Core.Nodes.Rooms.NCombatRoom.Instance?.GetCreatureNode(actor.Body) == null && GodotObject.IsInstanceValid(orbManager),
                $"death removed the room lookup while the orb UI still exists (node={MegaCrit.Sts2.Core.Nodes.Rooms.NCombatRoom.Instance?.GetCreatureNode(actor.Body) != null}, " +
                $"orbs={GodotObject.IsInstanceValid(orbManager)}, cleaned={actor.Cleaned})");
            Require(!orbManager.Visible && orbManager.DefaultFocusOwner == actorNode.Hitbox,
                $"dead actor orb UI was hidden and emptied before deferred refresh (visible={orbManager.Visible}, " +
                $"focus={orbManager.DefaultFocusOwner == actorNode.Hitbox}, cleaned={actor.Cleaned})");
            orbManager.UpdateVisuals(OrbEvokeType.None);
            observedOrbCleanup = true;
        }
        combat.CreaturesChanged += AfterActorRemoved;
        if (CommandLineHelper.HasArg("architect-native-poison"))
        {
            await PowerCmd.Apply<PoisonPower>(context, actor.Body, actor.Body.CurrentHp, human.Creature, null);
            PlayerCmd.EndTurn(human, false);
            await WaitFor(() => actor.Cleaned);
        }
        else
        {
            await CreatureCmd.Damage(context, actor.Body, actor.Body.CurrentHp,
                ValueProp.Unblockable | ValueProp.Unpowered, human.Creature);
        }
        combat.CreaturesChanged -= AfterActorRemoved;
        Require(observedOrbCleanup && combat.Players.Count == 1 && run.Players.Count == 1,
            "orb cleanup survived handoff without enrolling the actor in the party");
        Require(actor.Cleaned, "dead actor unsubscribed and cleared native piles");
        await ArchitectPlaytest.EnterBossAfterElite(run);
        var music = ArchitectMusicPlaytest.AssertPlaying(checkDecoder: true);
        combat = human.Creature.CombatState!;
        var boss = combat.Enemies.Single(c => c.Monster is ArchitectBoss);
        await Capture("architect");
        await CreatureCmd.Kill(boss, true);
        await CombatManager.Instance.CheckWinCondition();
        ArchitectMusicPlaytest.AssertStopped(music);
        await Finish(game, run, actor, expected.Revision, "ArchitectWin");
    }

    private static async Task InspectCorruptedPlayerDisplay(NGame game, NativeCorruptedPlayer actor)
    {
        await game.AwaitProcessFrame();
        AssertCorruptedPlayerHandPosition(actor);
        var telegraph = CorruptedPlayerTelegraph.Of(actor.Body.GetCreatureNode()!);
        Require((Control)telegraph is not PanelContainer, "Corrupted Player hand has no background panel");
        Require(telegraph.GetNode<ScrollContainer>("HandScroll").GetThemeStylebox("panel") is StyleBoxEmpty,
            "hand scroll area has no inherited translucent overlay");
        Require(!telegraph.FindChildren("*", "Button", true, false).OfType<Button>()
            .Any(button => button.Text == "Clear"), "hover previews do not need a Clear button");
        foreach (var (character, name) in new (CharacterModel, string)[]
        {
            (ModelDb.Character<Ironclad>(), "Corrupted Ironclad"),
            (ModelDb.Character<Silent>(), "Corrupted Silent"),
            (ModelDb.Character<Defect>(), "Corrupted Defect"),
            (ModelDb.Character<Necrobinder>(), "Corrupted Necrobinder"),
            (ModelDb.Character<Regent>(), "Corrupted Regent")
        })
        {
            var model = (CorruptedPlayer)ArchitectModels.CorruptedPlayer.ToMutable();
            model.Configure(character, 80, Array.Empty<JsonElement>(), "name-check");
            Require(model.Title.GetFormattedText() == name, $"enemy name is exactly {name}");
        }
        var node = actor.Body.GetCreatureNode()!;
        var bodyBounds = node.Visuals.GetNode<Control>("%Bounds").GetGlobalRect();
        Require(node.Hitbox.GetGlobalRect().Encloses(bodyBounds.Grow(10f)),
            "Corrupted Player target hitbox extends beyond the character on every side");
        var healthBar = CorruptedPartyTelegraphLayout.HealthBarTop(node).Y;
        var energy = telegraph.StatusIcon("Energy")
            ?? throw new InvalidOperationException("The Corrupted Player must show its energy icon.");
        Require(energy.GetParent() is NPowerContainer && !telegraph.IsAncestorOf(energy) &&
            energy.GetIndex() < (energy.GetParent().GetChildren().OfType<NPower>().FirstOrDefault()?.GetIndex() ?? int.MaxValue) &&
            energy.GetNode<TextureRect>("Icon").Texture == ResourceLoader.Load<Texture2D>(
                actor.Player.Character.CardPool.EnergyIconPath, null, ResourceLoader.CacheMode.Reuse) &&
            energy.GetNode<Label>("AmountLabel").Text == actor.State.Energy.ToString() &&
            energy.GetGlobalRect().Position.Y > healthBar,
            "compact character energy icon leads the enemy's powers below its health bar");
        energy.EmitSignal(Control.SignalName.MouseEntered);
        energy.EmitSignal(Control.SignalName.MouseExited);
        var face = telegraph.FindChild("CorruptedPlayerCard", true, false) as Button;
        Require((face != null) == (actor.State.Hand.Cards.Count > 0), "only hand cards appear in the telegraph");
        if (face != null)
        {
            // Opening draws fly up from the draw pile icon and land on their faces.
            await WaitFor(() => face.GetChildren().OfType<NCard>().Any(), 10);
            var miniature = face.GetChildren().OfType<NCard>().Single();
            Require(face.Size.IsEqualApprox(new Vector2(96, 128)) &&
                miniature.Scale.IsEqualApprox(Vector2.One * 0.288f) &&
                miniature.GetCurrentSize().X <= face.Size.X && miniature.GetCurrentSize().Y <= face.Size.Y,
                "smaller hand cards fit their clickable faces without retaining oversized input areas");
            var hoverContainer = MegaCrit.Sts2.Core.Nodes.Rooms.NCombatRoom.Instance!.Ui;
            bool HasPreview() => hoverContainer.GetChildren().OfType<Control>()
                .Any(control => control.Name == "CorruptedPlayerCardPreview" && control.Visible);
            game.GetViewport().GuiReleaseFocus();
            face.EmitSignal(Control.SignalName.MouseEntered);
            await game.AwaitProcessFrame();
            Require(HasPreview(), "hovering a Corrupted Player card shows its enlarged preview");
            NativeEnemyResourcePlaytest.AssertPreviewPlacement(
                hoverContainer.GetChildren().OfType<Control>().Single(control =>
                    control.Name == "CorruptedPlayerCardPreview" && control.Visible), face);
            await Capture("corrupted-player-hover");
            face.EmitSignal(Button.SignalName.Pressed);
            face.EmitSignal(Control.SignalName.MouseExited);
            await game.AwaitProcessFrame();
            Require(!HasPreview(), "leaving a clicked card dismisses its preview instead of pinning it");
            face.EmitSignal(Button.SignalName.Pressed);
            await game.AwaitProcessFrame();
            Require(!HasPreview(), "clicking alone does not open a persistent card preview");
            face.GrabFocus();
            await game.AwaitProcessFrame();
            Require(HasPreview(), "keyboard or controller focus still previews a Corrupted Player card");
            game.GetViewport().GuiReleaseFocus();
            await game.AwaitProcessFrame();
            Require(!HasPreview(), "leaving keyboard or controller focus dismisses the preview");
            await NativeEnemyResourcePlaytest.VerifyScreenLayering(game, actor.Body.CombatState!.Players.ToArray(),
                [telegraph]);
        }
        var hand = actor.State.Hand.Cards.ToArray();
        var rng = AllRng(actor.Player);
        foreach (var (name, pile) in new[]
        {
            ("Draw", actor.State.DrawPile),
            ("Discard", actor.State.DiscardPile),
            ("Exhaust", actor.State.ExhaustPile)
        })
        {
            var button = (Button)(telegraph.StatusIcon(name + "Pile")
                ?? throw new InvalidOperationException($"The Corrupted Player must show its {name} pile icon."));
            var icon = button.GetNode<TextureRect>("Icon");
            Require(button.Text.Length == 0 && button.GetParent() is NPowerContainer &&
                button.GetNode<Label>("AmountLabel").Text == pile.Cards.Count.ToString() &&
                icon.Texture != null && icon.Size.IsEqualApprox(new Vector2(40, 40)) &&
                button.GetGlobalRect().Position.Y > healthBar &&
                (face == null || button.GetGlobalRect().Position.Y >= face.GetGlobalRect().End.Y),
                $"{name} is a power-sized pile icon with its count below the health bar");
            Require(!node.FindChildren("*", "NCombatCardPile", true, false).Any(),
                $"{name} icon does not register the human player's pile hotkeys");
            button.EmitSignal(Control.SignalName.MouseEntered);
            button.EmitSignal(Control.SignalName.MouseExited);
            var cards = pile.Cards.ToArray();
            button.EmitSignal(Button.SignalName.Pressed);
            await game.AwaitProcessFrame();
            Require(NCapstoneContainer.Instance?.CurrentCapstoneScreen is NCardPileScreen screen &&
                ReferenceEquals(screen.Pile, pile), $"{name} button opens the Corrupted Player's native pile browser");
            Require(pile.Cards.SequenceEqual(cards) && actor.State.Hand.Cards.SequenceEqual(hand) &&
                AllRng(actor.Player) == rng, $"{name} browsing preserves cards, pile order and RNG");
            NCapstoneContainer.Instance!.Close();
            await game.AwaitProcessFrame();
        }
    }

    private static void AssertCorruptedPlayerHandPosition(NativeCorruptedPlayer actor)
    {
        var node = actor.Body.GetCreatureNode()!;
        var telegraph = CorruptedPlayerTelegraph.Of(node);
        var bar = CorruptedPartyTelegraphLayout.HealthBarTop(node);
        var rect = telegraph.GetGlobalTransform() * new Rect2(Vector2.Zero, telegraph.Size);
        var expectedX = Mathf.Clamp(bar.X - rect.Size.X / 2f,
            16f, Mathf.Max(16f, telegraph.GetViewportRect().Size.X - rect.Size.X - 16f));
        Require(Mathf.IsEqualApprox(rect.Position.X, expectedX),
            "Corrupted Player hand stays centered on its owner's health bar regardless of orb positions");
        Require(rect.End.Y <= bar.Y && (rect.End.Y >= bar.Y - 2f * CorruptedPartyLayoutGeometry.HealthBarGap ||
                Mathf.IsEqualApprox(rect.Position.Y, 12f)),
            $"Corrupted Player hand ({rect.End.Y}) rests directly on its health bar ({bar.Y})");
    }

    private static async Task Finish(NGame game, RunState run, NativeCorruptedPlayer actor, long initialRevision, string outcome)
    {
        await ArchitectEndingPlaytest.Complete(run, outcome);
        await WaitFor(() => NOverlayStack.Instance?.Peek() is NGameOverScreen);
        Require(ArchitectRun.Get(run).Outcome == outcome, $"native outcome preserved: {outcome}");
        Require(actor.Cleaned, "actor cleaned after terminal outcome");
        var committed = CorruptedPlayerStore.Load() ?? throw new InvalidOperationException("Terminal snapshot missing.");
        Require(committed.Revision == initialRevision + 1 && committed.Outcome == outcome &&
            committed.TerminalRunId == ArchitectRun.Get(run).Id, "terminal snapshot committed exactly once");
        Require(CorruptedPlayerStore.Commit(committed.TerminalRunId!, outcome, committed.Snapshot!) == committed.Revision,
            "terminal commit deduplicated");
        await Task.Delay(1500);
        await Capture("result");
        MainFile.Logger.Info($"NATIVE SMOKE PASSED ({outcome}): production actor with real snapshot and native terminal persistence.");
        game.GetTree().Quit();
    }

    internal static async Task HumanPlay<T>(Player human, Creature? target) where T : CardModel
    {
        var card = human.Creature.CombatState!.CreateCard<T>(human);
        await CardPileCmd.Add(card, PileType.Hand, skipVisuals: true);
        var action = new PlayCardAction(card, target);
        RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(action);
        await action.CompletionTask;
        if (action.Exception != null)
            throw new InvalidOperationException("Native human card action failed.", action.Exception);
    }

    internal static string RngSnapshot(Player player) => JsonSerializer.Serialize(player.RunState.Rng.ToSerializable(),
        JsonSerializationUtility.GetTypeInfo<SerializableRunRngSet>());
    internal static string AllRng(Player player) => RngSnapshot(player) +
        JsonSerializer.Serialize(player.PlayerRng.ToSerializable(), new JsonSerializerOptions { IncludeFields = true });
    internal static async Task PlayerTurn(Player player, int turn, int timeoutSeconds = 60)
    {
        try
        {
            await WaitFor(() =>
                player.PlayerCombatState is { Phase: PlayerTurnPhase.Play } state && state.TurnNumber == turn &&
                CombatManager.Instance.IsPartOfPlayerTurn(player) && !CombatManager.Instance.IsStarting &&
                player.Creature.CombatState is { CurrentSide: CombatSide.Player } combat &&
                NativeCorruptedPlayer.In(combat).All(actor => actor.State.Phase == PlayerTurnPhase.None && actor.HandPrepared),
                timeoutSeconds);
        }
        catch (TimeoutException)
        {
            var combat = player.Creature.CombatState;
            MainFile.Logger.Error($"PlayerTurn {turn} timeout: phase={player.PlayerCombatState?.Phase} " +
                $"turn={player.PlayerCombatState?.TurnNumber} side={combat?.CurrentSide} " +
                $"partOfTurn={CombatManager.Instance.IsPartOfPlayerTurn(player)} starting={CombatManager.Instance.IsStarting} " +
                $"inProgress={CombatManager.Instance.IsInProgress} " +
                $"hand={player.PlayerCombatState?.Hand.Cards.Count} draw={player.PlayerCombatState?.DrawPile.Cards.Count} " +
                $"energy={player.PlayerCombatState?.Energy} executorPaused={RunManager.Instance.ActionExecutor.IsPaused} " +
                $"running={RunManager.Instance.ActionExecutor.CurrentlyRunningAction} " +
                $"actors=[{string.Join(",", combat == null ? [] : NativeCorruptedPlayer.In(combat).Select(actor => $"{actor.State.Phase}/{actor.HandPrepared}"))}] " +
                $"enemies=[{string.Join(",", combat?.Enemies.Select(enemy => $"{enemy.ModelId.Entry}:{enemy.CurrentHp}") ?? [])}]");
            throw;
        }
    }
    private static void Require(bool condition, string description)
    {
        if (!condition)
            throw new InvalidOperationException("NATIVE ASSERTION FAILED: " + description);
        MainFile.Logger.Info("NATIVE ASSERT: " + description);
    }
    private static async Task WaitFor(Func<bool> condition, int timeoutSeconds = 60)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("Native smoke timed out waiting for game progression.");
            await NGame.Instance!.AwaitProcessFrame();
        }
    }
    internal static async Task Capture(string stage)
    {
        var game = NGame.Instance ?? throw new InvalidOperationException("Smoke game missing.");
        if (CommandLineHelper.HasArg("architect-native-media"))
            await Task.Delay(1500);
        await game.AwaitProcessFrame();
        await game.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var error = game.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(NativeDemoSafety.RuntimePath, stage + ".png"));
        if (error != Error.Ok)
            throw new InvalidOperationException($"Smoke capture {stage}: {error}");
        NativeDemoObserver.RecordCapture(stage);
        MainFile.Logger.Info($"NATIVE CAPTURE stage={stage} focused={game.GetWindow().HasFocus()} frames={Engine.GetProcessFrames()}");
    }
}
