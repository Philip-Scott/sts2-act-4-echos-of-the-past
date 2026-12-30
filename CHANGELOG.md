# Changelog

## Unreleased

- The Last Wish now starts combat with 8 Plating and 2 Strength, up from 4 and 1.
- Violet Lotus now enchants 3 cards with Calm, up from 2. It is offered only when
  at least 5 cards in your deck can be enchanted, up from 4.
- Forgotten Ritual now starts combat with 2 Ritual, up from 1.

## 1.7.2 Changes

Released December 13, 2026 at 6:23 p.m. PST.

- Fixed Blitz runs stopping after the Act 3 boss. The rewards screen and
  Continue button never appeared, and loading the save failed with an internal
  error.
- Co-op Act 4 entry now recovers when a player misses the party data, instead
  of stalling and failing after 45 seconds. The host's log also records why a
  player rejected the party.
- Fixed some co-op players never receiving the mod's multiplayer messages,
  which blocked Act 4 and hid the Corrupted deck preview. Their logs showed
  "first byte 128 that is not a valid message ID". Every player must update,
  because the mod's messages now use different ids.

## 1.7.1 Changes

Released December 12, 2026 at 12:15 a.m. PST.

- Corrupted Players now come from the game's run history, which Steam Cloud
  syncs, instead of separate mod files. Opponents follow you to another
  computer, and a co-op host who continues a run on a different computer no
  longer blocks the whole party at Act 4.
- Co-op parties are matched by Steam account; the mod no longer keeps its own
  profile identity file.
- Dread and Daily runs now keep their own Corrupted Players, separate from
  Standard.
- Cards from a missing mod become Deprecated Cards that the Corrupted Player can
  still play, instead of blocking Act 4. A missing character makes the visit a
  First Visit.
- The "View Corrupted Deck" reset (10 right clicks) now sets the opponent aside
  without deleting anything.

## 1.7.0 Changes

Released December 11, 2026 at 9:18 p.m. PST.

- Requires Slay the Spire 2 public-beta v0.115.0.
- Dying in Act 4 now unlocks the next Ascension.
- Blitz: new painted icons for the Watcher and the Architect.
- Multiplayer: clearer Act 4 sync errors.
- Multiplayer: no stale sync error after quitting to the menu.
- New flavor text for Orange Pearl.

## 1.6.1 Changes

Released November 25, 2026 at 11:42 a.m. PST.

- Updated for Slay the Spire 2 public-beta v0.114.0, which changed game code
  the mod relies on.
- Fixed a crash when starting or continuing a run after several others in the
  same session: the game's new run preloading could no longer find the mod's
  Calm and Wrath enchantments.

## 1.6.0 Changes

Released November 21, 2026 at 7:51 p.m. PST.

- Blitz runs now continue to Act 4: The Watcher, a Rest Site, the Blitz Shop,
  the Corrupted Player Elite when you have saved opponents, and the Architect.
  Standard runs are unchanged.
- Defeating the Act 3 boss in Blitz grants a Rare card choice and a potion.
- Blitz keeps its own Corrupted Players, separate from other runs. The Blitz
  lobby can view and reset them.
- In Blitz, Corrupted Players gain more HP at Ascension 3 (Tough Enemies) and
  Echo Shard at Ascension 4 (Deadly Enemies).
- In Blitz, The Last Wish grants a random relic instead of 99 Gold.

## 1.5.3 Changes

Released November 17, 2026 at 11:23 p.m. PST.

- Attempt to fix the multiplayer hang regarding the OvervoltedMatrix power, and
  how it interacted with other mods.

## 1.5.2 Changes

Released November 15, 2026 at 8:52 p.m. PST.

- Corrupted Players have new patinated bronze binding circles, with lilac
  afterimages, orbiting glass shards and animated ground ripples.
- The in-game mod thumbnail now uses the corrected Architect's Duel artwork.
  The Steam Workshop thumbnail was updated separately to match.

## 1.5.1 Changes

Released November 13, 2026 at 12:48 p.m. PST.

- Discordant Bow now gives the Corrupted Fool 1 additional Arrow and 7 Aim at
  the start of combat, and 7 Aim at the end of each of its turns. It previously
  gave 12 Aim at the start of combat and 3 at the end of each turn.

## 1.5.0 Changes

Released November 12, 2026 at 11:42 p.m. PST.

- Updated for Slay the Spire 2 public-beta v0.113.0 and BaseLib 3.4.8; 1.4.1
  fails to load on this game version. Corrupted Players keep their card choices,
  extra turns and targetable Osty, the Act 4 map stays compact, and defeating
  the Architect still leads into the bound-party ending before the results.
- The Fool can now be a Corrupted Player. Its character buff is Discordant Bow:
  it gains 12 Aim at the start of combat and 3 Aim at the end of each of its turns.
- A Corrupted Player with arrows shows how many it has ready below its health
  bar, next to its energy and stars.
- Blitz runs end after Act 3; the Architect Act is not added to them.
- Hosts no longer log a warning for every lobby deck-preview message.

## 1.4.1 Changes

Released October 21, 2026 at 11:07 p.m. PDT.

- Fixed card text showing raw code strings, such as calculated damage values
  and energy icons, when another mod adds cards to a card pool. The 1.4.0
  modded relic pool fix also rewrote card pools and failed to load their
  modded cards.
- Corrupted Player cards that are exhausted from hand now burn in place.
  Before, the card vanished before its flames could play.
- Corrupted Player card displays now hand their cards back to the game's card
  pool when they finish. They no longer leave stale entries behind or change
  how recycled cards respond to the mouse in your own hand.
- Ring of the Viper no longer grants extra Artifact stacks based on party size.
  Each corrupted Silent receives the intended amount in multiplayer.

## 1.4.0 Changes

Released October 19, 2026 at 10:45 p.m. PDT.

- Corrupted Players now carry a character buff: Singeing Ichor (Ironclad),
  Ring of the Viper (Silent), Tarnished Crown (Regent), Fractured Urn
  (Necrobinder) and Overvolted Matrix (Defect).
- At Ascension 9 and above, Corrupted Players also gain Echo Shard: +1 energy
  at the start of each turn.
- Corrupted Player hand previews overlap cards so up to 10 fit without
  scrolling; the scroll arrows are removed.
- Corrupted Player hands now animate like the player's hand: cards are drawn
  from their draw pile one at a time, kept cards slide into place, discards fly
  to their discard pile and exhausted cards burn away.
- Corrupted Player hands now rest directly on each Corrupted Player's health
  bar, centered over it, instead of above its head.
- Corrupted Player energy, stars and draw, discard and exhaust piles now show
  as compact icons ahead of its buffs below the health bar. Hover them for
  details; click a pile to view it.
- Corrupted Players with no cards in hand no longer show a "No cards" label.
- Corrupted Players have larger target hitboxes, making them easier to click.
- Increased Corrupted Player HP to 3.5 times saved maximum HP at Ascension 0-7
  and 4.1 times at Ascension 8+.
- Every co-op participant now saves the complete Corrupted Party locally, so
  anyone in the group can host the next run against the same opponents.
- Fixed Whistle and other stuns targeting a player in Corrupted Player fights:
  the player now gains Stunned and cannot draw cards until the end of their
  next turn, but can still play cards, use potions and end the turn.
- Renamed the Ritual Dagger relic to Forgotten Ritual.
- The Architect's intents sit lower on screen.
- Fixed Corrupted Players stopping mid-fight in three- and four-player runs:
  native enemy block scaling had no Act 4 tier and threw every time they
  gained block.
- Corrupted Player hand cards drawn over another creature now still respond to
  hover, and only one enlarged card is shown at a time.
- The corrupted Regent renders slightly smaller so his hand preview clears the
  relic bar.
- Custom power icons now load their own art instead of the missing-icon
  placeholder.

## 1.3.0 Changes

Released October 12, 2026 at 2:19 p.m. PDT.

- Corrupted Players now appear in a separate Elite fight between the Shop and
  the Architect, only when saved opponents exist. Winning grants normal Elite
  rewards and returns to the map before a fresh Architect combat.
- Increased Corrupted Player HP to 2.5 times saved maximum HP at Ascension 0-7
  and 3.1 times at Ascension 8+, rounded up with no additional multiplayer scaling.
- Losing the Corrupted Player Elite now shows the normal game-over screen and
  preserves the previous saved opponents. Only wins or losses against the
  Architect boss capture player decks and play the corruption ending.
- Fixed Act 4 map icons losing their interior details. Shop and campfire icons
  now retain light and dark contrast instead of appearing as solid silhouettes.
- Updated the Watcher's map portrait and hover outline.
- Clarified empty and unavailable Corrupted Deck preview messages.
- Replaced the Architect soundtrack with RYS's "The Heart OST but it's Metal".
  Each boss fight starts at the intro and loops during combat.
- Corrupted Players use their own section of the soundtrack. After victory,
  the track plays through its ending once, continuing across rewards and the map.
- Restored the game's run-ending music after the Architect's final strike,
  without changing the recorded win or loss.

## 1.2.1 Changes

Released October 7, 2026 at 10:35 p.m. PDT.

- Fixed a multiplayer resume black screen caused by deck-preview cleanup accessing
  an already-freed lobby screen. The same cleanup error when starting a new
  multiplayer run is also fixed.
- Multiplayer Continue previews now show the full saved party's Corrupted Decks
  before the other players rejoin, including runs that have not reached Act 4.
  Once opponents are selected, the preview keeps using the decks saved with the run.
- Added a recovery shortcut for broken Corrupted Decks. Right-click "View Corrupted
  Deck" 10 times in a row to clear the saved opponent and its backups. Exhaust
  effects start on the fourth click; the tenth burns away the button.
- Solo resets affect only the active profile's opponent. Co-op resets are
  host-only and affect only that exact party.
- Using the recovery shortcut on a Continue screen also clears that run's frozen
  opponent without deleting the run or changing the players' decks. Co-op
  Continue resets close the lobby so everyone can rejoin with the corrected save.

## 1.2.0 Changes

Released September 16, 2026 at 2:23 p.m. PDT.

Changes since 1.1.0, released September 14, 2026 at 10:00 a.m. PDT.

- The Watcher replaces The Unwritten as the Act 4 Ancient!
- Expanded Ancient gifts to 12 relics across 3 different categories: Preparation, Discipline, and
  Transcendence.
- Added Scry and Wrath/Calm enchantments and stances. Wrath increases Attack damage
  dealt and enemy damage received by 50%; leaving Calm grants 1 Energy.
- Added "The Hollow Pulse" boss music.

## 1.1.0 Changes

Released September 14, 2026 at 10:00 a.m. PDT.

- Performance improvements, specially on Multiplayer
- Corrupted Players can use native co-op cards.
- Corrupted Players can use installed modded cards, enchantments, and BaseLib card
  modifiers through the native combat engine.
  - Downfall 0.1.16 support.
- You can inspect saved Corrupted Decks from the solo Continue menu and co-op
  load-game screen.
- Improved placement of corrupted players for multiplayers.
- Corrupted players now tracks stars
- The Architect's Invincible counter now displays the remaining damage allowance
  for the turn.
