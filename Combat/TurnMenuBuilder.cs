using System.Collections.Generic;
using System.Linq;
using SagesOfOzvaram.Maps;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram.Combat
{
    /// <summary>The context a turn menu can be opened under - just Combat today, but Build takes it explicitly so a future non-combat mode (exploration, a shop, ...) has somewhere to plug in without Game1 special-casing it.</summary>
    public enum GameMode
    {
        Combat
    }

    /// <summary>
    /// Builds a unit's turn menu fresh every time it's opened, by checking what's actually true
    /// right now, instead of Game1 showing one fixed, unconditional list of options regardless of
    /// whether they'd do anything: the unit itself (its Class, Speed, active StatusEffects,
    /// whether it's Knocked Down, ...), the current GameMode, the tile it's standing on and the
    /// ones adjacent to it (is there anywhere it could actually move?), and what it has
    /// equipped/carried (any weapons in Inventory?). Game1 calls Build once whenever the turn
    /// menu opens (OpenTurnMenu) and keeps the resulting list until it closes - nothing about a
    /// unit's own turn context changes without the player doing something that reopens the menu
    /// anyway.
    /// </summary>
    public static class TurnMenuBuilder
    {
        /// <summary>Flight levels: one option per level other than the current one, if affordable - "Fly High (1 AP)", "Soar to Sky (2 AP)", "Land (1 AP)", ... Id is "Fly:&lt;level&gt;" (Game1.ConfirmTurnMenuSelection).</summary>
        private static void AddFlightLevelOptions(BaseUnit unit, List<TurnMenuOption> options)
        {
            var current = unit.FlightLevel;
            foreach (var level in new[] { FlightLevel.Sky, FlightLevel.High, FlightLevel.Grounded })
            {
                if (level == current)
                    continue;
                int cost = BaseUnit.FlightLevelChangeAPCost(current, level);
                if (unit.CurrentAP < cost)
                    continue;
                string verb = level switch
                {
                    FlightLevel.Sky => "Soar to Sky",
                    FlightLevel.High => level > current ? "Fly High" : "Descend to High",
                    _ => "Land",
                };
                options.Add(new TurnMenuOption { Id = $"Fly:{level}", Label = $"{verb} ({cost} AP)" });
            }
        }

        public static List<TurnMenuOption> Build(BaseUnit unit, GameMode mode, HexGrid grid, Map map, IEnumerable<BaseUnit> allUnits, IEnumerable<DroppedItem> droppedItems, bool isStandingOnGrass = false,
            IReadOnlyList<BaseUnit> forcedTargets = null)
        {
            var options = new List<TurnMenuOption>();
            bool aggroLocked = forcedTargets != null && forcedTargets.Count > 0;

            // Pinning: on request, the ENTIRE turn menu collapses while active - nothing else
            // (not even View Map) is reachable, since the Roachlin is fully committed to its
            // pinned target. The real choice this is meant to create: End the turn still
            // Pinning (keeps the "cannot escape" lock on the target going into its own next
            // turn, but gains nothing this turn) vs. Syphon (cash in the damage/heal/self-buff
            // benefit, but that FORCES an immediate Release right after - no more Syphon, no
            // more End, just Release - so the lock doesn't survive past this same turn either
            // way). `StatusEffect.SyphonedThisPin` tracks which half of that choice already
            // happened for THIS pin. Syphon still needs its own AP/MP affordable right now, same
            // "don't offer what can't work" rule every other option here follows - End/Release
            // have no cost, so no check on either. Hardcodes RaceAttacks.RoachlinSyphon rather
            // than looking up "whichever move this unit's own race would use for Syphon" since
            // only the Dusk Roachlin has this whole mechanic cluster at all right now.
            var pinning = unit.StatusEffects.FirstOrDefault(e => e.Name == "Pinning");
            if (pinning != null)
            {
                if (pinning.SyphonedThisPin)
                {
                    options.Add(new TurnMenuOption { Id = "Release", Label = "Release" });
                }
                else
                {
                    if (unit.CurrentAP >= RaceAttacks.RoachlinSyphon.APCost && unit.CurrentMP >= RaceAttacks.RoachlinSyphon.MPCost)
                        options.Add(new TurnMenuOption { Id = "Syphon", Label = "Syphon" }); // physical - Silence doesn't block it
                    bool canGuardWhilePinning = unit.CurrentAP >= unit.GuardAPCost;
                    options.Add(new TurnMenuOption { Id = "End", Label = canGuardWhilePinning ? "Guard" : "End" });
                }
                return options;
            }

            // Grab (the Gloamraven Ossuary's signature ability, on request - "architecturally
            // similar to... Pinning, but standalone"): the GRABBER's own side - its turn menu
            // collapses to just its flight-level options, Let Go and End while it's holding a captive (on request -
            // no Attack, Abilities or Move; talons are full). Descend only while actually
            // airborne. Mirrors Pinning's own early-return shape above, just under a different
            // status name.
            var grabbing = unit.StatusEffects.FirstOrDefault(e => e.Name == "Grabbing" && e.GrabbedTarget != null && e.GrabbedTarget.IsAlive);
            if (grabbing != null)
            {
                var grabOptions = new List<TurnMenuOption>();
                AddFlightLevelOptions(unit, grabOptions);
                grabOptions.Add(new TurnMenuOption { Id = "LetGo", Label = "Let Go" });
                // End: keep holding and pass the turn (on request) - always available, no cost.
                grabOptions.Add(new TurnMenuOption { Id = "End", Label = "End" });
                return grabOptions;
            }

            // Grab, the CAPTIVE's own side: held aloft in the Ossuary's talons, its own turn menu
            // collapses to just Struggle (an escape-chance roll, see Game1.ExecuteStruggle) and
            // End - nothing else is reachable while held.
            var grabbed = unit.StatusEffects.FirstOrDefault(e => e.Name == "Grabbed" && e.GrabbedBy != null && e.GrabbedBy.IsAlive);
            if (grabbed != null)
            {
                var captiveOptions = new List<TurnMenuOption>();
                if (unit.CurrentAP >= BaseUnit.GrabStruggleAPCost)
                    captiveOptions.Add(new TurnMenuOption { Id = "Struggle", Label = "Struggle" });
                captiveOptions.Add(new TurnMenuOption { Id = "End", Label = "End" });
                return captiveOptions;
            }

            // Attack: shown only if the unit actually has a move it can afford right now - its
            // race's innate move is always in AvailableMoves (see RaceAttacks), but AP cost
            // varies per move/weapon-switch, so this is a real affordability check, not an
            // assumption that something's always usable.
            bool hasAffordableAttack = unit.AvailableMovesWithSource
                .Any(entry => unit.GetEffectiveAPCost(entry.Move, entry.SourceWeapon) <= unit.CurrentAP);
            if (hasAffordableAttack)
                options.Add(new TurnMenuOption { Id = "Attack", Label = "Attack" });

            // Cards: only a "Summoner" unit (a real HeroClass) actually has a deck/hand to draw
            // from - a summoned creature (HeroClass.None) doesn't, so it never sees this option.
            // Layered on top of that is a real check that the class has any spells to begin with
            // (SpellCatalog.GetSpellsForClass) rather than just assuming every HeroClass does.
            if (unit.Class != HeroClass.None && SpellCatalog.GetSpellsForClass(unit.Class).Count > 0)
                options.Add(new TurnMenuOption { Id = "Cards", Label = unit.IsSilenced ? "Cards (Silenced)" : "Cards" });

            // Abilities: granted innately by Rank/Race/unit identity (see Combat.AbilityCatalog),
            // NOT drawn/equipped - its own category, distinct from Attack/Cards/Items. Shown only
            // once the unit actually has at least one AND can currently afford at least one of
            // them, same "don't offer what can't work" rule every option here already follows.
            // isStandingOnGrass (computed by the caller against Objects.GrassPatch/Game1._grassPatches
            // - Combat has no visibility into the Objects namespace's real grass-object instances)
            // is passed through to GetAbilitiesFor since Consume Grass (the Aetherfluff Beetle's
            // own ability) is only ever actually grantable while true - see AbilityCatalog.ConsumeGrass.
            bool hasAffordableAbility = AbilityCatalog.GetAbilitiesFor(unit, isStandingOnGrass)
                .Any(ability => unit.GetEffectiveAPCost(ability, null) <= unit.CurrentAP && ability.MPCost <= unit.CurrentMP
                    && !(ability.IsBulwark && unit.BulwarkCooldownRemaining > 0));
            // Aggro lock (Game1.AggroLock.cs/ENRAGED): a fixated unit may only attack its target,
            // move toward it, or buff/heal ITSELF - no Abilities or Pick Up (neither is a
            // self-buff/heal, so both stay cut on request), no Guard (plain End only, and - on a
            // follow-up request - not even that while it still has some way to act on its
            // fixation, see the End/Guard block below). Items stays available despite the lock:
            // every item action (Equip/Unequip/Use a consumable) only ever affects the unit's
            // own inventory/HP/MP/AP, never another unit, so it already satisfies "can buff/heal
            // itself, but not target other units" by construction - on request, "they CAN...
            // buff themselves with potions, etc."
            if (hasAffordableAbility && !aggroLocked)
                options.Add(new TurnMenuOption { Id = "Abilities", Label = unit.IsSilenced ? "Abilities (Silenced)" : "Abilities" });

            // Items: shown once the unit actually has something to manage - a weapon in
            // Inventory, a consumable (e.g. a potion from Conjure Potions), or (once it exists)
            // a piece of Equipment. See Game1.OpenItemsMenu for where these get combined into
            // one list.
            if (unit.Inventory.Count > 0 || unit.Consumables.Count > 0)
                options.Add(new TurnMenuOption { Id = "Items", Label = "Items" });

            // Actions: our first one is "Pick Up" - shown once a dropped item (e.g. Meat from a
            // slain Wild beast - see Game1's death sweep, or a Weapon Disarm just knocked loose -
            // on request, "weapons should count as items... which SHOULD add that item to the
            // map, which can be picked up by another unit") is on the unit's own tile or exactly
            // one tile away, the unit can afford the flat 1 AP cost, AND there's actual item-box
            // room for it (BaseUnit.CanCarryConsumable/CanCarryWeapon) - not shown at all
            // otherwise, same "don't offer what can't work" rule every other option here already
            // follows. A single top-level option rather than its own submenu, since there's only
            // one kind of Action right now - see BaseUnit.PickUpAPCost/Game1.ExecutePickUp.
            var unitHex = grid.WorldToHex(unit.Position);
            bool canPickUp = unit.CanPickUpItems && unit.CurrentAP >= BaseUnit.PickUpAPCost && droppedItems.Any(d =>
                grid.GetDistance(unitHex.col, unitHex.row, grid.WorldToHex(d.Position).col, grid.WorldToHex(d.Position).row) <= 1
                && ((d.Item is ConsumableItem consumable && unit.CanCarryConsumable(consumable))
                    || (d.Item is Weapon weapon && unit.CanCarryWeapon(weapon))
                    || (d.Item is WeaponCache && WeaponCache.CarryableFor(unit).Count > 0)));
            // Toggles (e.g. Halo of Tez): a free "End <name>" option for each one active.
            foreach (var toggle in unit.StatusEffects.Where(e => e.ToggleOffLabel != null))
                options.Add(new TurnMenuOption { Id = "ToggleOff:" + toggle.Name, Label = toggle.ToggleOffLabel });

            if (canPickUp && !aggroLocked)
                options.Add(new TurnMenuOption { Id = "PickUp", Label = "Pick Up" });

            // End always displays as Guard once it's affordable - same action either way
            // (ending the turn), just a more useful default label when there's AP to spare.
            // Bug fix: NEVER while Knocked Down, regardless of AP - bracing defensively makes no
            // sense while flat on the ground, so this always shows (and - see
            // Game1.ConfirmTurnMenuSelection's matching check - actually behaves as) plain "End"
            // for a Knocked Down unit instead.
            bool canGuard = !unit.IsKnockedDown && unit.CurrentAP >= unit.GuardAPCost && !aggroLocked;

            // Aggro lock (ENRAGED), on request: "I noticed 'End' is available when Enraged. This
            // should not be available... They cannot end, guard, or target other units." While
            // fixated, End (and therefore Guard, which is just End with a stance attached) is
            // withheld entirely as long as the unit still has some way to act on its fixation
            // this turn - an affordable attack that actually reaches a forced target right now,
            // or at least one step it could take that gets it closer to one. Only once NEITHER
            // is true does End reappear
            // (always plain, never Guard - canGuard above is already forced false while
            // aggroLocked) as a last-resort fallback, mirroring the same "sits tight" outcome the
            // AI side of aggro lock already accepts when its forced target can't be reached or
            // attacked (Game1.AggroLock.cs) - a human player needs an explicit menu option for
            // that same outcome instead of it just happening automatically.
            bool mustKeepActingOnAggro = aggroLocked
                && (CanReachForcedTarget(unit, grid, forcedTargets) || CanStepTowardForced(unit, grid, map, allUnits, forcedTargets));
            if (!mustKeepActingOnAggro)
                options.Add(new TurnMenuOption { Id = "End", Label = canGuard ? "Guard" : "End" });

            // Move: while Knocked Down this slot is "Stand Up" instead (standing up is itself
            // the fix for not being able to move, regardless of Speed/PreventsMovement below).
            // Otherwise it only appears at all if: the unit's Speed is actually enough to move at
            // all (> 1 - a Speed of 0 or 1 means immobile), no active StatusEffect specifically
            // blocks movement (PreventsMovement - e.g. a future Rooted, distinct from a
            // RestrictsActions effect like Stun/Sleep, which bypasses this whole menu already
            // rather than reaching here at all), the unit still has AP to spend, AND its current
            // tile actually has at least one adjacent, passable, unoccupied tile to step onto - a
            // unit fully boxed in has nothing to gain from opening the movement UI either way.
            if (unit.IsKnockedDown)
            {
                options.Add(new TurnMenuOption { Id = "Move", Label = "Stand Up" });
            }
            else if (unit.Speed > 1 && unit.CurrentAP > 0 && !unit.StatusEffects.Any(e => e.PreventsMovement))
            {
                var start = grid.WorldToHex(unit.Position);
                var occupied = allUnits.Where(u => u != unit).Select(u => grid.WorldToHex(u.Position)).ToHashSet();
                bool canMove = grid.GetNeighbors(start.col, start.row)
                    .Any(hex => Pathfinder.IsPassable(grid, map, hex.col, hex.row, occupied));
                if (canMove)
                    options.Add(new TurnMenuOption { Id = "Move", Label = "Move" });
            }

            // Height & Flight, on request: Ascend/Descend, 1 AP each, for a flying unit only
            // (BaseUnit.CanFly - e.g. the Gloamraven Ossuary). Not gated by aggroLocked, same as
            // Move above (vertical movement, same spirit as "can move toward it"). Descend only
            // shown once actually above ground (FlightAltitude > 0) - "don't offer what can't
            // work," same rule every other option here already follows; Ascend has no upper cap
            // yet (a real ceiling system is still deferred), so it's always offered once CanFly
            // and affordable.
            // Reworked on request into three set levels (Grounded/High/Sky) - one "Fly:" option
            // per other level, costing 1 AP per level crossed. See AddFlightLevelOptions.
            if (unit.CanFly && !unit.IsKnockedDown)
                AddFlightLevelOptions(unit, options);

            // View Map: a free-look camera pan, not a real action - always available.
            options.Add(new TurnMenuOption { Id = "ViewMap", Label = "View Map" });

            return options;
        }

        /// <summary>
        /// Whether `unit` has at least one adjacent, passable, unoccupied tile that's strictly
        /// closer to the nearest of `forcedTargets` than its current position - the same shape
        /// Game1.AggroLock.cs's own IsMoveTowardForced/DistanceToNearest use, duplicated here
        /// (TurnMenuBuilder is static and outside Game1) just for the End/Guard gate above. Not
        /// meant to be as exhaustive as the real movement handler's own Pathfinder.GetReachableTiles
        /// check (which can cross several tiles per AP and is the actual authority once "Move" is
        /// actually selected) - this only needs to answer "is taking a first step even possible,"
        /// so one hex of lookahead is enough.
        /// </summary>
        /// <summary>
        /// Whether `unit` can currently afford a move whose range actually reaches at least one
        /// of `forcedTargets` right now - a more precise signal than "has SOME affordable attack"
        /// for the End/Guard gate above, since a unit could easily have an affordable move that
        /// simply doesn't reach its forced target yet (still needs to close the distance first).
        /// </summary>
        private static bool CanReachForcedTarget(BaseUnit unit, HexGrid grid, IReadOnlyList<BaseUnit> forcedTargets)
        {
            var unitHex = grid.WorldToHex(unit.Position);
            return unit.AvailableMovesWithSource.Any(entry =>
                unit.GetEffectiveAPCost(entry.Move, entry.SourceWeapon) <= unit.CurrentAP
                && forcedTargets.Any(t => entry.Move.GetTargetingDistance(unit, t, grid.GetDistance(unitHex.col, unitHex.row, grid.WorldToHex(t.Position).col, grid.WorldToHex(t.Position).row))
                    <= entry.Move.GetEffectiveRange(unit, entry.SourceWeapon)));
        }

        private static bool CanStepTowardForced(BaseUnit unit, HexGrid grid, Map map, IEnumerable<BaseUnit> allUnits, IReadOnlyList<BaseUnit> forcedTargets)
        {
            if (unit.CurrentAP <= 0 || unit.Speed <= 1 || unit.StatusEffects.Any(e => e.PreventsMovement))
                return false;

            var start = grid.WorldToHex(unit.Position);
            int DistanceToNearestForced((int col, int row) hex) =>
                forcedTargets.Min(t =>
                {
                    var th = grid.WorldToHex(t.Position);
                    return grid.GetDistance(hex.col, hex.row, th.col, th.row);
                });

            var occupied = allUnits.Where(u => u != unit).Select(u => grid.WorldToHex(u.Position)).ToHashSet();
            int startDistance = DistanceToNearestForced(start);
            return grid.GetNeighbors(start.col, start.row)
                .Where(hex => Pathfinder.IsPassable(grid, map, hex.col, hex.row, occupied))
                .Any(hex => DistanceToNearestForced(hex) < startDistance);
        }
    }
}
