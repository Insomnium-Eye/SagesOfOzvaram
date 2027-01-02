using Microsoft.Xna.Framework;
using SagesOfOzvaram.Combat;
using SagesOfOzvaram.Objects;
using SagesOfOzvaram.UI;
using SagesOfOzvaram.Units;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SagesOfOzvaram
{
    /// <summary>
    /// Content for the Tile menu's inspect panels (see Game1.TileMenu.cs): the rich, clickable
    /// lines describing a tile and everything on it, a unit's full sheet, and every tooltip
    /// those lines open. Descriptions read live game values (constants, StatusEffect fields,
    /// Move stats), so they stay in step with the actual rules.
    /// </summary>
    public partial class Game1
    {
        // ================================================================ tile panel

        private static (string name, string description) GetTerrainInfo(string type) => type switch
        {
            "grass" => ("Grass", "Open grassland. Its tufts can be grazed and catch fire easily."),
            "dirt" => ("Dirt", "Bare, packed earth. Turns to mud when it rains."),
            "water" => ("Water", "Shallow water. Wading through it is slow."),
            "forest" => ("Forest", "Thick woodland where trees take root."),
            "mountain" => ("Mountain", "Sheer rock. Nothing can cross it."),
            "wall" => ("Arena Wall", "A solid wall splitting the arena. Nothing crosses it - not even sight or spells."),
            "stone" => ("Stone", "Hard, flat stone."),
            "desert" => ("Desert", "Dry, shifting sand."),
            "lava" => ("Lava", "Molten rock."),
            _ => (string.IsNullOrEmpty(type) ? "Unknown" : char.ToUpper(type[0]) + type.Substring(1), "Unremarkable ground."),
        };

        private List<RichLine> BuildTileInspectLines((int col, int row) hex)
        {
            var lines = new List<RichLine>();
            var tile = _map.GetTile(hex.col, hex.row);
            string type = tile?.Type ?? "grass";
            bool isMud = IsMudTile(hex.col, hex.row);
            bool raining = IsRainingOn(hex.col, hex.row);

            var (name, description) = isMud
                ? ("Mud", "Rain has churned this dirt into sticky mud.")
                : GetTerrainInfo(type);

            var headerLine = new RichLine().Add(name, RichColors.Header).Add($"  ({hex.col}, {hex.row})", RichColors.Muted);
            // Height & Flight, on request ("on the tile data, it should show their height") -
            // the tile's own ground height, shown once it's actually non-flat (every current map
            // is 0 everywhere, so this stays hidden today - future-proofing, not dead weight).
            if (tile != null && tile.Height != 0.0)
                headerLine.Add($"  Height: {tile.Height:0.#} ({tile.Height * 2:0.#}m)", RichColors.Muted);
            lines.Add(headerLine);
            lines.Add(new RichLine().Add(description, RichColors.Muted));

            // -- Effects of standing here
            lines.Add(new RichLine());
            lines.Add(new RichLine().Add("Effects here:", RichColors.Header));
            var effects = new List<RichLine>();
            if (type == "mountain" || tile?.Passable == false)
                effects.Add(Bullet().Add("Impassable", RichColors.Bad,
                    new Tooltip("Impassable").Line("No unit can enter this tile.")));
            if (type == "water")
                effects.Add(Bullet().Add("Slow wading: +1 AP", RichColors.Bad,
                    new Tooltip("Water").Line("Moving onto a water tile costs 1 extra AP on top of the normal movement cost.")));
            if (isMud)
                effects.Add(Bullet().Add("Muddy", RichColors.Condition, MuddyTooltip()));
            if (raining)
                effects.Add(Bullet().Add("Raining", RichColors.Condition, RainTooltip(tile?.Roofed == true)));
            if (tile?.Roofed == true)
                effects.Add(Bullet().Add("Roofed", RichColors.Good,
                    new Tooltip("Roofed").Line("Covered from above. Rain can't reach units standing here, so they don't get Wet.")));
            if (_trees.Any(t => t.Tile == hex))
                effects.Add(Bullet().Add("Blocked by a tree", RichColors.Bad,
                    new Tooltip("Blocked").Line("A tree stands here. Units can't enter until it's cut down or burned away.")));
            if (DescribeLightBeam(hex) is string beamText)
                effects.Add(Bullet().Add("Pillar of light", RichColors.Good, new Tooltip("Pillar of light").Line(beamText)));
            if (_flameTiles.Any(f => f.Tile == hex))
                effects.Add(Bullet().Add("On fire", RichColors.Bad, FlamesTooltip(_flameTiles.First(f => f.Tile == hex))));
            if (_brambles.Any(b => b.Tile == hex))
                effects.Add(Bullet().Add("Brambles underfoot", RichColors.Bad, BrambleTooltip(_brambles.First(b => b.Tile == hex))));
            if (tile != null)
                foreach (var kv in tile.StatModifiers)
                    effects.Add(Bullet().Add($"{kv.Key} {(kv.Value >= 0 ? "+" : "")}{kv.Value}", RichColors.Clickable,
                        new Tooltip(kv.Key).Line("A custom modifier set on this tile with the dev console.")
                            .Line("Not applied to combat yet.", RichColors.Muted)));
            if (effects.Count == 0)
                effects.Add(Bullet().Add("None", RichColors.Muted));
            lines.AddRange(effects);

            // -- Objects
            lines.Add(new RichLine());
            lines.Add(new RichLine().Add("Objects:", RichColors.Header));
            var objects = new List<RichLine>();
            foreach (var tree in _trees.Where(t => t.Tile == hex))
            {
                var line = Bullet().Add("Tree", RichColors.Clickable, TreeTooltip(tree)).Add($" ({tree.HP}/{Tree.MaxHP} HP)");
                var conditions = new List<(string, Color, Tooltip)>();
                if (tree.IsWet) conditions.Add(("Wet", RichColors.Condition, ObjectWetTooltip(tree, isTree: true)));
                if (tree.IsBurning) conditions.Add(("Burning", RichColors.Bad, TreeBurningTooltip()));
                AddConditions(line, conditions);
                objects.Add(line);
            }
            foreach (var projectile in _projectiles.Where(p => p.Tile == hex))
                objects.Add(Bullet().Add(projectile.Move.Name, RichColors.Bad, ProjectileTooltip(projectile))
                    .Add($" (cast by {projectile.Caster.Name})", RichColors.Muted));
            foreach (var flame in _flameTiles.Where(f => f.Tile == hex))
                objects.Add(Bullet().Add("Flames", RichColors.Bad, FlamesTooltip(flame))
                    .Add($" ({flame.TurnsRemaining} turn{(flame.TurnsRemaining == 1 ? "" : "s")} left)"));
            foreach (var bramble in _brambles.Where(b => b.Tile == hex))
                objects.Add(Bullet().Add("Brambles", RichColors.Bad, BrambleTooltip(bramble))
                    .Add($" ({bramble.TurnsRemaining} turn{(bramble.TurnsRemaining == 1 ? "" : "s")} left)"));
            foreach (var grass in _grassPatches.Where(g => g.Tile == hex))
            {
                var line = Bullet().Add("Grass", RichColors.Clickable, GrassTooltip());
                var conditions = new List<(string, Color, Tooltip)>();
                if (grass.IsWet) conditions.Add(("Wet", RichColors.Condition, ObjectWetTooltip(grass, isTree: false)));
                AddConditions(line, conditions);
                objects.Add(line);
            }
            if (_arenaCardPickups.Any(p => p.Tile == hex))
                objects.Add(Bullet().Add("Face-down card", RichColors.Clickable).Add(" (walk over it for a random spell)", RichColors.Muted));
            foreach (var dropped in _droppedItems.Where(d => _hexGrid.WorldToHex(d.Position) == hex))
                objects.Add(Bullet().Add(dropped.Item.Name, RichColors.Clickable, ItemTooltip(dropped.Item)).Add(" (dropped)", RichColors.Muted));
            var viewerTeam = GetTeamRoot(_playerUnit);
            foreach (var trap in _placedTraps.Where(t => t.Tile == hex && GetTeamRoot(t.Owner) == viewerTeam))
                objects.Add(Bullet().Add(trap.Name, RichColors.Clickable, TrapTooltip(trap)).Add(" (your trap)", RichColors.Muted));
            if (tile != null)
                foreach (var obj in tile.Objects)
                {
                    string objName = string.IsNullOrEmpty(obj.Type) ? obj.Id : char.ToUpper(obj.Type[0]) + obj.Type.Substring(1);
                    var tip = new Tooltip(objName).Line(obj.Blocking ? "Blocks movement." : "Doesn't block movement.");
                    objects.Add(Bullet().Add(objName, RichColors.Clickable, tip));
                }
            if (objects.Count == 0)
                objects.Add(Bullet().Add("None", RichColors.Muted));
            lines.AddRange(objects);

            // -- Units (hidden units are never listed, so this can't reveal them)
            lines.Add(new RichLine());
            lines.Add(new RichLine().Add("Units:", RichColors.Header));
            var unitLines = new List<RichLine>();
            foreach (var unit in _units.Where(u => _hexGrid.WorldToHex(u.Position) == hex))
            {
                var visibility = GetUnitVisibilityToPlayer(unit);
                if (visibility == UnitVisibility.Hidden)
                    continue;
                if (visibility == UnitVisibility.Silhouette)
                {
                    unitLines.Add(Bullet().Add("Unknown Entity", RichColors.Clickable,
                        new Tooltip("Unknown Entity").Line("Something is there, but it's too far away to identify. Move closer to reveal it.")));
                    continue;
                }

                var target = unit;
                string who = unit == _playerUnit ? " (you)" : GetTeamRoot(unit) == viewerTeam ? " (ally)" : "";
                var line = Bullet()
                    // Clicking the name jumps to its "Inspect" option (full sheet).
                    .Add(unit.Name, RichColors.Clickable, onClick: () => HighlightInspectOption(target))
                    .Add(who, RichColors.Muted)
                    .Add(unit.IsAlive ? $"  {unit.HP}/{unit.EffectiveMaxHP} HP" : "  dead");
                // Height & Flight, on request ("there is no visual or data indicator of the
                // ossuary's height. On the tile data, it should show their height") - a flying
                // unit currently airborne over this tile shows how high, right where a player
                // would naturally look to find out what's hovering above a given spot.
                if (unit.IsAlive && unit.CanFly && unit.FlightAltitude > 0)
                    line.Add($"  (flying {BaseUnit.FlightLevelName(unit.FlightLevel)}, {unit.FlightAltitude * 2:0.#}m up)", RichColors.Condition);
                if (unit.IsAlive)
                {
                    var effectSpans = unit.StatusEffects
                        .Select(e => (e.Name, StatusColor(e), StatusEffectTooltip(unit, e)))
                        .ToList();
                    AddConditions(line, effectSpans, label: "");
                }
                unitLines.Add(line);
            }
            if (unitLines.Count == 0)
                unitLines.Add(Bullet().Add("None", RichColors.Muted));
            lines.AddRange(unitLines);

            return lines;
        }

        private static RichLine Bullet() => new RichLine().Add("  ");

        /// <summary>Appends "  Conditions: A, B" (or just "  A, B" with an empty label) with each name clickable.</summary>
        private static void AddConditions(RichLine line, List<(string name, Color color, Tooltip tip)> conditions, string label = "Conditions: ")
        {
            if (conditions.Count == 0)
                return;
            line.Add("  " + label, RichColors.Muted);
            for (int i = 0; i < conditions.Count; i++)
            {
                if (i > 0) line.Add(", ", RichColors.Muted);
                line.Add(conditions[i].name, conditions[i].color, conditions[i].tip);
            }
        }

        // ================================================================ object tooltips

        private static Tooltip GrassTooltip() => new Tooltip("Grass", RichColors.Good)
            .Line("A herbivore's simplest meal. Grazing creatures such as the Aetherfluff Beetle can eat it (Consume Grass), leaving a pinch of Mana Powder behind.")
            .Line("Dry grass catches fire easily, and fire spreads from tuft to tuft. Grass that burns away leaves bare dirt.", RichColors.Muted);

        private Tooltip TreeTooltip(Tree tree) => new Tooltip("Tree", RichColors.Good)
            .Line($"A sturdy tree, {tree.HeightUnits:0.0} units tall ({tree.HeightUnits * 2:0} m). Blocks movement and can be cut down by attacks ({tree.HP}/{Tree.MaxHP} HP).")
            .Line($"Nearby flames can set it alight: {FlameTileTreeAdjacentIgniteChance * 100f:0}% chance per round from an adjacent burning tile.", RichColors.Muted);

        private Tooltip TreeBurningTooltip() => new Tooltip("Burning", RichColors.Bad)
            .Line("This tree is on fire.")
            .Modifier($"Takes {TreeBurnDamagePerTick} damage each round", false)
            .Line("Rain or water puts it out.", RichColors.Muted);

        /// <summary>A traveling projectile on the map (e.g. Fireball): what it is, where it's going, and what its explosion will do.</summary>
        private Tooltip ProjectileTooltip(TravelingProjectile projectile)
        {
            var move = projectile.Move;
            var spec = move.Projectile;
            int damage = move.GetDamage(projectile.Caster);
            int tilesLeft = projectile.Path.Count - 1 - projectile.PathIndex;

            var tip = new Tooltip(move.Name, RichColors.Bad)
                .Line($"{spec.MapDescription} It explodes when it reaches that tile, or the moment it touches a unit or obstacle.")
                .Line(new RichLine().Add("Damage: ", RichColors.Muted).Add($"{damage} ").Add(move.DamageType.ToString(), DamageTypeColor(move.DamageType), DamageTypeTooltip(move.DamageType, null))
                    .Add($" at the centre", RichColors.Muted));
            foreach (var line in DescribeBlastRings(spec, damage))
                tip.Line(line, RichColors.Muted);
            if (move.InflictsStatusEffect != null)
                tip.Line(new RichLine().Add("Afflictions: ", RichColors.Muted).Add(move.InflictsStatusEffect, RichColors.Bad)
                    .Add($" - {spec.InnerStatusChance * 100f:0}% near, {spec.OuterStatusChance * 100f:0}% far", RichColors.Muted));
            if (spec.PlacesFlames)
                tip.Modifier("Sets the blast area alight", false);
            tip.Line($"Moves {spec.TilesPerTurn} tile per turn - {tilesLeft} tile{(tilesLeft == 1 ? "" : "s")} from its target. Cast by {projectile.Caster.Name}.", RichColors.Muted);
            return tip;
        }

        /// <summary>One line per blast band: "0-1 tiles: 39 damage, knocked back 3".</summary>
        private static IEnumerable<string> DescribeBlastRings(ProjectileSpec spec, int damage)
        {
            int from = 0;
            foreach (var ring in spec.GetRings())
            {
                string span = from == ring.MaxDistance ? $"{from} tile{(from == 1 ? "" : "s")}" : $"{from}-{ring.MaxDistance} tiles";
                string knock = ring.Knockback.HasValue ? $", {ring.Knockback} Knockback ({ring.KnockbackTiles} tiles)" : "";
                yield return $"  {span}: {(int)Math.Round(damage * ring.DamageMultiplier)} damage ({ring.DamageMultiplier * 100f:0}%){knock}";
                from = ring.MaxDistance + 1;
            }
        }

        private Tooltip FlamesTooltip(FlameTile flame) => new Tooltip("Flames", RichColors.Bad)
            .Line("Burning ground. Each round:")
            .Modifier($"A unit standing here takes {FlameTileDamage} Fire damage and starts Burning", false)
            .Modifier($"Adjacent units have a {FlameTileAdjacentIgniteChance * 100f:0}% chance to start Burning", false)
            .Modifier("Spreads to nearby grass and trees", false)
            .Line($"Burns out in {flame.TurnsRemaining} turn{(flame.TurnsRemaining == 1 ? "" : "s")}, leaving bare dirt. Rain or water puts it out at once and saves the grass.", RichColors.Muted);

        private Tooltip BrambleTooltip(Bramble bramble) => new Tooltip("Brambles", RichColors.Bad)
            .Line("A patch of thorns. Passable - but any unit that walks through it, every time:")
            .Modifier($"Takes {BrambleDamage} Sharp damage", false)
            .Modifier($"Slowed {BrambleSpeedReductionPercent * 100f:0}% for {BrambleSpeedReductionTurns} turns", false)
            .Modifier("Starts Bleeding", false)
            .Line($"Easily destroyed - any attack that lands on a unit standing here clears it instantly. Otherwise withers away in {bramble.TurnsRemaining} turn{(bramble.TurnsRemaining == 1 ? "" : "s")}.", RichColors.Muted);

        private Tooltip BrambleTrailTooltip() => new Tooltip("Bramble Trail", RichColors.Bad)
            .Line("Always active - no AP/MP cost, nothing to activate.")
            .Modifier("Leaves a patch of Brambles on every tile this unit walks onto", false)
            .Line("See Brambles for what the patch itself does to anyone who walks through it.", RichColors.Muted);

        /// <summary>Wet on a map object (Objects.MapObject.WetTurnsRemaining) - Trees and GrassPatches. Mirrors the rules in Tree.TakeDamage and TryIgniteTile/TryIgniteTree.</summary>
        private Tooltip ObjectWetTooltip(Objects.MapObject obj, bool isTree)
        {
            var tip = new Tooltip("Wet", RichColors.Condition)
                .Line("Soaked by rain or water. A condition: neither a buff nor an affliction.");
            if (isTree)
            {
                tip.Modifier("Can't catch fire", true)
                   .Modifier("Puts out burning", true)
                   .Modifier("-30% Fire damage taken", true)
                   .Modifier("+50% Electric damage taken", false);
            }
            else
            {
                tip.Modifier("Can't catch fire from spreading flames", true)
                   .Modifier("Puts out burning", true);
            }
            tip.Line(DescribeObjectWetDuration(obj), RichColors.Muted);
            return tip;
        }

        private string DescribeObjectWetDuration(Objects.MapObject obj)
        {
            if (obj.WetTurnsRemaining < 0)
                return _weather != null && _weather.IsRaining
                    ? $"Stays wet while it rains, then dries {WeatherSystem.WetLingerTurns} turns later."
                    : $"Dries in {Math.Max(1, _weather?.WetTurnsRemaining ?? 1)} turn(s).";
            return $"Dries in {obj.WetTurnsRemaining} turn{(obj.WetTurnsRemaining == 1 ? "" : "s")}.";
        }

        private Tooltip MuddyTooltip()
        {
            var tip = new Tooltip("Muddy", RichColors.Condition)
                .Line("Rain turned this dirt to mud. Any unit standing here is Muddy:");
            foreach (var part in GetStatusEffectDescriptorParts(_playerUnit, StatusEffect.CreateMuddy()))
                tip.Modifier(part, false);
            tip.Line($"Dries {WeatherSystem.MudLingerTurns} turns after the rain stops.", RichColors.Muted);
            return tip;
        }

        private Tooltip RainTooltip(bool roofed)
        {
            var tip = new Tooltip("Raining", RichColors.Condition)
                .Line(roofed ? "It's raining, but this tile is roofed: units here stay dry."
                             : "Units and objects out in the rain become Wet. Flames are put out at the end of every turn.");
            if (_weather != null)
                tip.Line($"{_weather.RainTurnsRemaining} turn{(_weather.RainTurnsRemaining == 1 ? "" : "s")} of rain left.", RichColors.Muted);
            return tip;
        }

        private static Tooltip ItemTooltip(Item item)
        {
            var tip = new Tooltip(item.Name);
            if (!string.IsNullOrEmpty(item.Description))
                tip.Line(item.Description);
            if (item is ConsumableItem c)
            {
                if (c.HealHP > 0) tip.Modifier($"Restores {c.HealHP} HP", true);
                if (c.RestoreMP > 0) tip.Modifier($"Restores {c.RestoreMP} MP", true);
                if (c.GrantAP > 0) tip.Modifier($"Grants {c.GrantAP} AP", true);
            }
            tip.Line($"Pick it up ({BaseUnit.PickUpAPCost} AP) from this tile or next to it.", RichColors.Muted);
            return tip;
        }

        private static Tooltip TrapTooltip(Trap trap)
        {
            var tip = new Tooltip(trap.Name)
                .Line("Hidden from enemies. Goes off when ANY unit steps on it - yours included - and stops them there.");
            if (trap.FlatDamage > 0)
                tip.Modifier($"{trap.FlatDamage} {trap.DamageType} damage" + (trap.BlastRadius > 0 ? $" to everyone within {trap.BlastRadius} tiles" : ""), false);
            foreach (var effect in trap.AppliedEffects)
                tip.Modifier($"Inflicts {effect.Name}", false);
            return tip;
        }

        // ================================================================ unit sheet

        private string DescribeUnitIdentity(BaseUnit unit)
        {
            string race = unit.Race.DisplayName();
            if (unit.Class != HeroClass.None)
                return $"A level {unit.Level} {race} {unit.Class} ({unit.Experience}/{unit.ExpToNextLevel} EXP).";
            if (unit.Owner != null)
                return $"A level {unit.Level} {race}, summoned by {unit.Owner.Name}.";
            return $"A level {unit.Level} {race}.";
        }


        private List<RichLine> BuildUnitInspectLines(BaseUnit unit)
        {
            var lines = new List<RichLine>();

            if (GetUnitVisibilityToPlayer(unit) != UnitVisibility.Full)
            {
                lines.Add(new RichLine().Add("Unknown Entity", RichColors.Header));
                lines.Add(new RichLine().Add("You can't identify this from here. Move closer to reveal it.", RichColors.Muted));
                return lines;
            }

            lines.Add(new RichLine().Add(unit.Name, RichColors.Header).Add(unit.IsAlive ? "" : "  (dead)", RichColors.Bad));
            lines.Add(new RichLine().Add(DescribeUnitIdentity(unit), RichColors.Muted));
            lines.Add(TypeLine(unit));
            if (GetTeamOutlineColor(unit).HasValue)
                lines.Add(new RichLine().Add("Faction: ", RichColors.Muted).Add((unit.Owner ?? unit).Class.ToString()));

            // Racial traits
            var race = RaceCatalog.GetModifiers(unit.Race);
            var traits = new RichLine().Add("Racial traits: ", RichColors.Muted);
            int traitCount = 0;
            void Trait(string text, Color color, Tooltip tip)
            {
                if (traitCount++ > 0) traits.Add(", ", RichColors.Muted);
                traits.Add(text, color, tip);
            }
            string raceName = unit.Race.DisplayName();
            if (race.StrengthBonus != 0) Trait($"{SignedNumber(race.StrengthBonus)} STR", race.StrengthBonus > 0 ? RichColors.Good : RichColors.Bad, StrengthTooltip(unit));
            if (race.DefenseBonus != 0) Trait($"{SignedNumber(race.DefenseBonus)} DEF", race.DefenseBonus > 0 ? RichColors.Good : RichColors.Bad, DefenseTooltip(unit));
            if (race.ResistanceBonus != 0) Trait($"{SignedNumber(race.ResistanceBonus)} RES", race.ResistanceBonus > 0 ? RichColors.Good : RichColors.Bad, ResistanceTooltip(unit));
            if (race.EvasionBonus != 0) Trait($"{SignedNumber(race.EvasionBonus)} EVA", race.EvasionBonus > 0 ? RichColors.Good : RichColors.Bad, EvasionTooltip(unit));
            foreach (var (damageType, mod) in race.DamageVulnerabilities)
                Trait(mod >= 0 ? $"Weak to {damageType} (+{mod * 100f:0}%)" : $"Resists {damageType} ({mod * 100f:0}%)",
                      mod >= 0 ? RichColors.Bad : RichColors.Good, DamageTypeTooltip(damageType, unit));
            if (traitCount > 0)
                lines.Add(traits);

            // Stats
            lines.Add(new RichLine());
            lines.Add(new RichLine().Add("Stats", RichColors.Header).Add("  (click any stat)", RichColors.Muted));
            lines.Add(new RichLine()
                .Add($"HP {unit.HP}/{unit.EffectiveMaxHP}", StatColor(unit.EffectiveMaxHP, unit.MaxHP), HpTooltip(unit)).Add("   ")
                .Add($"MP {unit.CurrentMP}/{unit.MaxMP}", RichColors.Clickable, MpTooltip(unit)).Add("   ")
                .Add($"AP {unit.CurrentAP}/{unit.MaxAP}", RichColors.Clickable, ApTooltip(unit)));
            lines.Add(new RichLine()
                .Add($"STR {unit.EffectiveStrength}", StatColor(unit.EffectiveStrength, unit.Strength + race.StrengthBonus), StrengthTooltip(unit)).Add("   ")
                .Add($"INT {unit.EffectiveIntelligence}", StatColor(unit.EffectiveIntelligence, unit.Intelligence), IntelligenceTooltip(unit)).Add("   ")
                .Add($"DEF {unit.TotalDefense}", StatColor(unit.TotalDefense, unit.Defense + race.DefenseBonus), DefenseTooltip(unit)).Add("   ")
                .Add($"RES {unit.TotalResistance}", StatColor(unit.TotalResistance, unit.Resistance + race.ResistanceBonus), ResistanceTooltip(unit)));
            lines.Add(new RichLine()
                .Add($"ACC {unit.EffectiveAccuracy}", StatColor(unit.EffectiveAccuracy, unit.Accuracy), AccuracyTooltip(unit)).Add("   ")
                .Add($"EVA {unit.EffectiveEvasion}", StatColor(unit.EffectiveEvasion, unit.Evasion + race.EvasionBonus), EvasionTooltip(unit)).Add("   ")
                .Add($"SPD {unit.EffectiveSpeed}", StatColor(unit.EffectiveSpeed, unit.Speed), SpeedTooltip(unit)));
            if (unit.ShieldPoints > 0)
                lines.Add(new RichLine().Add($"Shield {unit.ShieldPoints}", RichColors.Good,
                    new Tooltip("Shield").Line($"Absorbs the next {unit.ShieldPoints} damage before HP is lost.")));
            if (unit != _playerUnit)
                lines.Add(new RichLine().Add($"Aggression toward you: {unit.GetAggro(_playerUnit)}/20", RichColors.Clickable,
                    new Tooltip("Aggression").Line("How much this unit wants to attack you (0-20).")
                        .Line($"At {AggroForcedTargetThreshold} or more it's forced to target you.", RichColors.Muted)));

            // Height & Flight, on request: shows a flying unit's current altitude above ground -
            // grounded (FlightAltitude 0) reads plainly rather than "+0.0 units", since that's
            // the default/common state, not something actively achieved.
            if (unit.CanFly)
            {
                string altitudeText = unit.FlightAltitude > 0
                    ? $"{BaseUnit.FlightLevelName(unit.FlightLevel)} - {unit.FlightAltitude * 2:0.#}m above the ground"
                    : "Grounded";
                lines.Add(new RichLine().Add("Flight: ", RichColors.Muted).Add(altitudeText));
            }

            // Attacks
            lines.Add(new RichLine());
            lines.Add(new RichLine().Add("Attacks", RichColors.Header));
            var attacks = unit.AvailableMovesWithSource.ToList();
            if (attacks.Count == 0)
                lines.Add(Bullet().Add("None", RichColors.Muted));
            foreach (var (move, weapon) in attacks)
            {
                var line = MoveLine(unit, move, weapon).Add("   from ", RichColors.Muted);
                if (weapon != null)
                {
                    line.Add(weapon.Name, RichColors.Clickable, WeaponTooltip(unit, weapon, move))
                        .Add(weapon == unit.EquippedWeapon ? " (equipped)" : " (carried)", RichColors.Muted);
                    foreach (var modifier in weapon.Modifiers)
                        line.Add(" ").Add(modifier.Name, ModifierColor, ObjectModifierTooltip(modifier));
                }
                else
                    line.Add(unit.Race.DisplayName(), RichColors.Clickable, RaceTooltip(unit.Race));
                lines.Add(line);
            }

            // Abilities
            lines.Add(new RichLine());
            lines.Add(new RichLine().Add("Abilities", RichColors.Header));
            var abilities = AbilityCatalog.GetAbilitiesWithSourceFor(unit, IsStandingOnGrass(unit));
            if (abilities.Count == 0)
                lines.Add(Bullet().Add("None", RichColors.Muted));
            foreach (var (ability, source) in abilities)
            {
                var line = MoveLine(unit, ability, null).Add("   from ", RichColors.Muted);
                if (source == AbilitySource.Race)
                    line.Add(unit.Race.DisplayName(), RichColors.Clickable, RaceTooltip(unit.Race));
                else
                    line.Add($"{unit.Rank} rank", RichColors.Clickable, RankTooltip(unit.Rank));
                lines.Add(line);
            }
            if (unit.LeavesBrambleTrail)
                lines.Add(Bullet().Add("Bramble Trail", RichColors.Clickable, BrambleTrailTooltip())
                    .Add("  (Passive)", RichColors.Muted)
                    .Add("   from ", RichColors.Muted)
                    .Add(unit.Race.DisplayName(), RichColors.Clickable, RaceTooltip(unit.Race)));

            // Decks: which spell cards this unit can cast
            lines.Add(new RichLine());
            lines.Add(new RichLine().Add("Decks", RichColors.Header));
            if (unit.Decks.Count == 0)
                lines.Add(Bullet().Add("None", RichColors.Muted));
            foreach (var deck in unit.Decks)
            {
                var tip = DeckTooltip(deck);
                lines.Add(Bullet()
                    .AddIcon(GetClassIcon(deck.Class), "", tooltip: tip)
                    .Add(" ")
                    .Add(deck.Class.ToString(), RichColors.Clickable, tip)
                    .Add(deck.AllCards ? "  all cards" : $"  {deck.CardNames.Count} card{(deck.CardNames.Count == 1 ? "" : "s")} only", RichColors.Muted));
            }

            // Buffs / Afflictions / Conditions
            AddEffectSection(lines, unit, "Buffs", StatusEffectType.Buff, extra: PassiveBuffLines(unit));
            AddEffectSection(lines, unit, "Afflictions", StatusEffectType.Affliction);
            AddEffectSection(lines, unit, "Conditions", StatusEffectType.Neutral);

            return lines;
        }

        private RichLine MoveLine(BaseUnit unit, Move move, Weapon weapon)
        {
            var line = Bullet().Add(move.Name, RichColors.Clickable, MoveTooltip(unit, move, weapon));
            string cost = move.MPCost > 0 ? $"{unit.GetEffectiveAPCost(move, weapon)} AP, {move.MPCost} MP" : $"{unit.GetEffectiveAPCost(move, weapon)} AP";
            line.Add($"  {cost}", RichColors.Muted);
            if (IsDamagingMove(move))
                line.Add("  ").Add(move.DamageType.ToString(), DamageTypeColor(move.DamageType), DamageTypeTooltip(move.DamageType, null));
            if (move.HasSecondaryDamage)
                line.Add(" + ", RichColors.Muted).Add(move.SecondaryDamageType.ToString(), DamageTypeColor(move.SecondaryDamageType), DamageTypeTooltip(move.SecondaryDamageType, null));
            return line;
        }

        private static bool IsDamagingMove(Move move) =>
            move.BaseDamage > 0 || move.StrengthDivisor > 0f || move.IntelligenceDivisor > 0f;

        private List<RichLine> PassiveBuffLines(BaseUnit unit)
        {
            var extra = new List<RichLine>();
            var passiveShield = unit.Inventory
                .Where(w => w.ShieldPassiveDefResBonusPercent.HasValue)
                .OrderByDescending(w => w.ShieldPassiveDefResBonusPercent.Value)
                .FirstOrDefault();
            if (passiveShield != null)
            {
                float pct = passiveShield.ShieldPassiveDefResBonusPercent.Value * 100f;
                extra.Add(Bullet().Add($"{passiveShield.Name} (carried)", RichColors.Good,
                    new Tooltip(passiveShield.Name, RichColors.Good)
                        .Line("A carried shield. Always active while it's in the inventory.")
                        .Modifier($"+{pct:0}% DEF and RES mitigation", true)));
            }
            return extra;
        }

        private void AddEffectSection(List<RichLine> lines, BaseUnit unit, string title, StatusEffectType type, List<RichLine> extra = null)
        {
            lines.Add(new RichLine());
            lines.Add(new RichLine().Add(title, RichColors.Header));
            var effects = unit.StatusEffects.Where(e => e.Type == type).ToList();
            foreach (var effect in effects)
            {
                var line = Bullet().Add(effect.Name, StatusColor(effect), StatusEffectTooltip(unit, effect));
                if (effect.TurnsRemaining > 0)
                    line.Add($"  {effect.TurnsRemaining} turn{(effect.TurnsRemaining == 1 ? "" : "s")}", RichColors.Muted);
                lines.Add(line);
            }
            if (extra != null)
                lines.AddRange(extra);
            if (effects.Count == 0 && (extra == null || extra.Count == 0))
                lines.Add(Bullet().Add("None", RichColors.Muted));
        }

        // ================================================================ status effects

        private static Color StatusColor(StatusEffect effect) => effect.Type switch
        {
            StatusEffectType.Buff => RichColors.Good,
            StatusEffectType.Affliction => RichColors.Bad,
            _ => RichColors.Condition,
        };

        private static string GetStatusEffectDescription(StatusEffect effect)
        {
            if (effect.EffectiveFamily == StatusEffect.FrostbiteFamily)
                return "Frozen flesh. Every action (any AP spent) deals Frost damage, and the cold slows the body and dulls the senses. Frost damage refreshes it; Fire damage eases it by one severity, and thaws Weak Frostbite completely.";
            if (effect.EffectiveFamily == StatusEffect.BurningFamily)
                return "On fire. Takes damage at the end of each of its own turns. The fire worsens every few turns and can spread to adjacent units.";
            return effect.Name switch
            {
                StatusEffect.WetName => "Soaked by rain or water. Fire hurts less, Electric hurts more, and fire can't take hold.",
                StatusEffect.MuddyName => "Bogged down in mud: slower and easier to hit.",
                StatusEffect.BeachedName => "Out of the water: sluggish and clumsy on land.",
                StatusEffect.AquaticSurgeName => "In its element: faster, sharper, and harder to pin down in the water.",
                StatusEffect.SubmergedName => "Hidden beneath the surface. Ends the instant it attacks - returns at the start of its next turn if still in water.",
                "Guarding" => "Braced against attacks until its next turn.",
                StatusEffect.GuardedName => "Watched over by a guardian: takes 10% less damage from every source.",
                StatusEffect.SilencedName => "Can't cast spells or use abilities (Summon Portal, Consume Grass...). Attacks, Syphon and items still work."
                    + (effect.Rolling != null ? $" Lasts {effect.Rolling.Describe()}; {effect.TurnsServed} served so far." : ""),
                "Channeling" => "Gathering power for a channeled spell. Stun, Sleep or Silence will break it, wasting the MP.",
                StatusEffect.IceNovaName => "Chilled by a wave of frost: a little slower and a little easier to hit.",
                "Knocked Down" => "Flat on the ground. Must spend AP to stand up before moving, and its attacks are far less accurate.",
                "Poisoned" => "Poison in the blood saps HP every turn.",
                "Weak Bleed" => "An open wound that loses HP every turn.",
                "Stunned" => "Dazed and unable to act.",
                "Deep Sleep" => "Fast asleep: can't act, but recovers HP each turn.",
                "Snared" => "Caught in a snare and unable to move.",
                "Weak Root" => "Rooted in place and unable to dodge.",
                "Weak Blind" => "Vision clouded: attacks are less accurate.",
                "Pinning" => "Holding a target pinned to the ground.",
                "Grabbing" => $"Holding {effect.GrabbedTarget?.Name ?? "a target"} aloft in its talons.",
                "Grabbed" => $"Held aloft in {effect.GrabbedBy?.Name ?? "its"}'s talons - can Struggle to break free.",
                _ => null,
            };
        }

        private Tooltip StatusEffectTooltip(BaseUnit unit, StatusEffect effect)
        {
            var tip = new Tooltip(effect.Name, StatusColor(effect));
            string kind = effect.Type switch
            {
                StatusEffectType.Buff => "Buff",
                StatusEffectType.Affliction => "Affliction",
                _ => "Condition (neither a buff nor an affliction)",
            };
            tip.Line(kind, RichColors.Muted);

            string description = GetStatusEffectDescription(effect);
            if (description != null)
                tip.Line(description);

            bool? helps = effect.Type == StatusEffectType.Buff ? true : effect.Type == StatusEffectType.Affliction ? false : (bool?)null;
            if (effect.Name == "Guarding")
                tip.Modifier($"+{unit.GetGuardBonusPercent():0}% DEF and RES mitigation", true);
            else
                foreach (var part in GetStatusEffectDescriptorParts(unit, effect))
                    tip.Modifier(part, helps ?? PartHelps(part));

            if (effect.BlocksFamilies != null)
                foreach (var family in effect.BlocksFamilies)
                    tip.Modifier($"Immune to {family}", true);
            if (effect.RemovesFamiliesOnApply != null)
                foreach (var family in effect.RemovesFamiliesOnApply)
                    tip.Modifier($"Removes {family}", true);
            if (effect.CannotBeDispelled)
                tip.Line("Can't be dispelled.", RichColors.Muted);

            if (effect.TurnsRemaining > 0)
                tip.Line($"{effect.TurnsRemaining} turn{(effect.TurnsRemaining == 1 ? "" : "s")} left.", RichColors.Muted);
            else if (effect.Name == StatusEffect.WetName)
                tip.Line($"Lasts while it rains, then {WeatherSystem.WetLingerTurns} more turns.", RichColors.Muted);
            else if (effect.TurnsRemaining < 0)
                tip.Line("Lasts until removed.", RichColors.Muted);

            if (effect.Source != null && effect.Source != unit)
                tip.Line($"From: {effect.Source.Name}", RichColors.Muted);
            return tip;
        }

        /// <summary>For a Condition's modifier parts (neither buff nor affliction): is this particular part good or bad for the unit? "-30% Fire dmg taken" helps, "+50% Electric dmg taken" hurts, "-3 Speed" hurts.</summary>
        private static bool? PartHelps(string part)
        {
            bool negative = part.StartsWith("-");
            if (part.Contains("dmg taken"))
                return negative;
            return negative ? false : (bool?)null;
        }

        // ================================================================ moves & damage types

        private Tooltip MoveTooltip(BaseUnit unit, Move move, Weapon weapon)
        {
            var tip = new Tooltip(move.Name, RichColors.Clickable);
            if (!string.IsNullOrEmpty(move.Description))
                tip.Line(move.Description, RichColors.Muted);

            string cost = $"{unit.GetEffectiveAPCost(move, weapon)} AP" + (move.MPCost > 0 ? $", {move.MPCost} MP" : "");
            tip.Line(new RichLine().Add("Cost: ", RichColors.Muted).Add(cost));
            tip.Line(new RichLine().Add("Range: ", RichColors.Muted).Add(move.Range <= 0 ? "Self" : $"{move.Range} tile{(move.Range == 1 ? "" : "s")}"));

            if (move.HitsRadiusAroundSelf > 0)
                tip.Line(new RichLine().Add("Area: ", RichColors.Muted).Add($"everything within {move.HitsRadiusAroundSelf} tiles of the user"));
            else if (move.HitsAllAdjacent)
                tip.Line(new RichLine().Add("Area: ", RichColors.Muted).Add("every adjacent enemy"));
            else if (move.HitsCone)
                tip.Line(new RichLine().Add("Area: ", RichColors.Muted).Add("a cone in the chosen direction"));
            if (!move.RequiresTarget)
                tip.Line("No target needed.", RichColors.Muted);

            if (IsDamagingMove(move))
            {
                int damage = move.GetDamage(unit, null, weapon);
                string scaling = move.IntelligenceDivisor > 0f ? " (scales with INT)" : move.StrengthDivisor > 0f ? " (scales with STR)" : "";
                tip.Line(new RichLine().Add("Damage: ", RichColors.Muted).Add($"{damage} ").Add(move.DamageType.ToString(), DamageTypeColor(move.DamageType)).Add(scaling, RichColors.Muted));
                if (move.HasSecondaryDamage)
                    tip.Line(new RichLine().Add("  + ", RichColors.Muted).Add($"{move.GetSecondaryDamage(unit)} ")
                        .Add(move.SecondaryDamageType.ToString(), DamageTypeColor(move.SecondaryDamageType))
                        .Add($" ({move.SecondaryBaseDamage} + {move.SecondaryStrengthScaling:0.##} per STR)", RichColors.Muted));
                if (move.Unavoidable)
                    tip.Line(new RichLine().Add("Accuracy: ", RichColors.Muted).Add("Unavoidable", RichColors.Good, UnavoidableTooltip()));
                else
                    tip.Line(new RichLine().Add("Accuracy: ", RichColors.Muted).Add($"{move.GetHitChance(unit, null, weapon) * 100f:0}% before the target's EVA"));
                if (move.CritChance > 0f)
                    tip.Line(new RichLine().Add("Critical: ", RichColors.Muted).Add($"{move.CritChance * 100f:0}% chance, x{move.CritMultiplier:0.##} damage"));
            }
            if (move.InflictsStatusEffect != null && move.Projectile == null)
            {
                string duration = move.StatusDurationTurns > 0 ? $" for {move.StatusDurationTurns} turns" : "";
                tip.Modifier($"{move.StatusEffectChance * 100f:0}% chance to inflict {move.InflictsStatusEffect}{duration}{AfflictionScalingNote(move.StatusEffectChance, move.DamageType)}", null);
            }
            if (move.SecondaryStatusEffect != null)
                tip.Modifier($"{move.SecondaryStatusEffectChance * 100f:0}% chance to inflict {move.SecondaryStatusEffect}{AfflictionScalingNote(move.SecondaryStatusEffectChance, move.HasSecondaryDamage ? move.SecondaryDamageType : move.DamageType)}", null);
            string healTypeText = move.HealType.HasValue ? $" ({move.HealType.Value} healing)" : "";
            if (move.HealFlat > 0) tip.Modifier($"Heals {move.HealFlat} HP{healTypeText}", true);
            if (move.HealPercentMaxHP > 0f) tip.Modifier($"Heals {move.HealPercentMaxHP * 100f:0}% max HP{healTypeText}", true);
            if (move.GrantedAP > 0) tip.Modifier($"Grants {move.GrantedAP} AP", true);
            if (move.KnockbackBase > 0) tip.Modifier($"Knocks the target back {move.KnockbackBase} tile{(move.KnockbackBase == 1 ? "" : "s")}", null);
            if (move.IgnitesGrassInRadius) tip.Modifier("Sets grass in the area alight", null);
            if (move.IsMultiHit)
                tip.Modifier($"Fires {move.HitCountMin}-{move.HitCountMax} hits; each rolls its own hit and crit{(move.PerHitDamageVariance > 0f ? $", damage +/-{move.PerHitDamageVariance * 100f:0}%" : "")}", null);
            if (move.MisfireChance > 0f)
                tip.Modifier($"Each hit: {move.MisfireChance * 100f:0}% chance to misfire onto a random tile within {move.MisfireRadius} of the target (hits whoever is there, allies too)", null);
            if (move.DamageByTargetAggro != null)
                tip.Modifier($"Damage set by the target's aggression toward you: {move.GetAggroDamage(0)} under 5, {move.GetAggroDamage(5)}-{move.GetAggroDamage(9)} at 5-9, {move.GetAggroDamage(10)}-{move.GetAggroDamage(14)} at 10-14, {move.GetAggroDamage(15)}-{move.GetAggroDamage(19)} at 15-19, {move.GetAggroDamage(20)} at 20 (the most aggression a unit can hold){(move.AggroDamagePercentPerInt > 0f ? $"; +{move.AggroDamagePercentPerInt * 100f:0.#}% per point of INT" : "")}", null);
            if (move.DamagePerTargetMP > 0f)
                tip.Modifier($"+{move.DamagePerTargetMP:0.##} damage per point of the target's MP - none if it has no mana", null);
            if (move.TeleportsCaster)
                tip.Modifier($"Teleports you to {(move.RequiresUnoccupiedTile ? "an empty" : "a")} tile within {move.Range}, then hits everything adjacent", null);
            if (move.IsChanneled)
                tip.Modifier($"Channeled: {move.ChannelOtherUnitTurns} turns (MP spent up front)", null);
            if (move.Projectile != null)
            {
                var p = move.Projectile;
                tip.Modifier($"Slow projectile: {p.InitialTiles} tiles, then {p.TilesPerTurn} per turn", null);
                tip.Modifier($"Blast radius {p.ExplosionRadius}{(p.PlacesFlames ? ", leaves flames" : "")}", null);
                if (p.Rings != null)
                    foreach (var line in DescribeBlastRings(p, move.GetDamage(unit)))
                        tip.Line(line, RichColors.Muted);
                if (move.InflictsStatusEffect != null)
                    tip.Modifier($"{move.InflictsStatusEffect}: {p.InnerStatusChance * 100f:0}% near, {p.OuterStatusChance * 100f:0}% far", null);
            }
            if (move.Chains) tip.Modifier($"Chains {move.ChainJumpsMin}-{move.ChainJumpsMax} times to units within {move.ChainRange} tiles of the last hit, for {move.ChainDamageMultiplier * 100f:0}% damage (allies too). Arcs are Unavoidable", null);
            tip.Line($"From: {(weapon != null ? weapon.Name : unit.Race.DisplayName() + " (race)")}", RichColors.Muted);
            return tip;
        }

        /// <summary>Suffix for a move's status chance: which stats scale it (see Move.GetStatusEffectChance).</summary>
        private static string AfflictionScalingNote(float baseChance, DamageType sourceType) =>
            baseChance >= 1f ? "" : sourceType.IsPhysical()
                ? " (base; raised by your STR, lowered by target DEF)"
                : " (base; raised by your INT, lowered by target RES)";

        private static Tooltip UnavoidableTooltip() => new Tooltip("Unavoidable")
            .Line("Always hits. Ignores the attacker's Accuracy and the target's Evasion entirely.", RichColors.Muted);

        private static Color DamageTypeColor(DamageType type) => type switch
        {
            DamageType.Fire => new Color(255, 140, 60),
            DamageType.Water => new Color(90, 170, 255),
            DamageType.Frost => new Color(170, 220, 255),
            DamageType.Electric => new Color(255, 235, 90),
            DamageType.Poison => new Color(150, 220, 90),
            DamageType.Light => new Color(255, 245, 190),
            DamageType.Dark => new Color(120, 80, 150),
            DamageType.Magical => new Color(200, 150, 255),
            _ => new Color(220, 220, 220),
        };

        private static string GetDamageTypeDescription(DamageType type) => type switch
        {
            DamageType.Sharp => "Blades, points, claws, bites and arrows.",
            DamageType.Blunt => "Bludgeoning blows from maces, staves, shields and fists.",
            DamageType.Magical => "Raw arcane energy.",
            DamageType.Light => "Holy, radiant power.",
            DamageType.Dark => "Shadow magic, Light's opposite.",
            DamageType.Electric => "Lightning and shock. Deals +50% damage to Wet targets.",
            DamageType.Poison => "Toxins and venom.",
            DamageType.Frost => "Biting cold. Refreshes Frostbite on a target that has it.",
            DamageType.Fire => "Flames and heat. Deals -30% damage to Wet targets and can't make them burn. Eases Frostbite by one severity.",
            DamageType.Water => "Water magic. Water douses fire.",
            _ => "",
        };

        /// <summary>A damage type's tooltip. Given `unit`, also lists how much more or less of it that unit takes, and why.</summary>
        private Tooltip DamageTypeTooltip(DamageType type, BaseUnit unit)
        {
            var tip = new Tooltip($"{type} damage", DamageTypeColor(type))
                .Line(GetDamageTypeDescription(type))
                .Line(type.IsPhysical() ? "Physical: reduced by the target's DEF." : "Non-physical: reduced by the target's RES.", RichColors.Muted);
            if (unit != null)
            {
                if (RaceCatalog.GetModifiers(unit.Race).DamageVulnerabilities.TryGetValue(type, out float raceMod))
                    tip.Modifier($"{(raceMod >= 0 ? "+" : "")}{raceMod * 100f:0}% taken ({unit.Race.DisplayName()})", raceMod < 0);
                foreach (var effect in unit.StatusEffects.Where(e => e.DamageTypeTakenModifiers != null))
                    if (effect.DamageTypeTakenModifiers.TryGetValue(type, out float mod))
                        tip.Modifier($"{(mod >= 0 ? "+" : "")}{mod * 100f:0}% taken ({effect.Name})", mod < 0);
            }
            return tip;
        }

        // ================================================================ stats

        private static Color StatColor(int effective, int baseline) =>
            effective > baseline ? RichColors.Good : effective < baseline ? RichColors.Bad : RichColors.Clickable;

        /// <summary>Shared stat-tooltip shape: description, then "Base X", then each named contribution, then extra notes.</summary>
        private static Tooltip StatTooltip(string title, string description, int baseValue, IEnumerable<(string source, int amount)> contributions, params string[] notes)
        {
            var tip = new Tooltip(title).Line(description).Line(new RichLine().Add("Base ", RichColors.Muted).Add(baseValue.ToString()));
            foreach (var (source, amount) in contributions.Where(c => c.amount != 0))
                tip.Modifier($"{SignedNumber(amount)} from {source}", amount > 0);
            foreach (var note in notes.Where(n => !string.IsNullOrEmpty(n)))
                tip.Line(note, RichColors.Muted);
            return tip;
        }

        private static IEnumerable<(string, int)> EffectContributions(BaseUnit unit, Func<StatusEffect, int> selector) =>
            unit.StatusEffects.Select(e => (e.Name, selector(e)));

        private Tooltip HpTooltip(BaseUnit unit) => StatTooltip("HP - Health",
            "Damage removes HP. At 0 the unit dies.", unit.MaxHP,
            EffectContributions(unit, e => e.MaxHPBonus), "Effects above change Max HP.");

        private static Tooltip MpTooltip(BaseUnit unit) => new Tooltip("MP - Mana")
            .Line("Spent to cast spells and some abilities.")
            .Line(new RichLine().Add("Max ", RichColors.Muted).Add(unit.MaxMP.ToString()));

        private static Tooltip ApTooltip(BaseUnit unit) => new Tooltip("AP - Action Points")
            .Line("Spent on moving, attacking, casting, using items and Guarding. Refills at the start of each of the unit's turns.")
            .Line(new RichLine().Add("Max ", RichColors.Muted).Add(unit.MaxAP.ToString()));

        private Tooltip StrengthTooltip(BaseUnit unit) => StatTooltip("STR - Strength",
            "Raises the damage of physical weapon attacks, and the chance that afflictions from physical hits (e.g. Bleeding) land.", unit.Strength,
            new[] { ($"race ({unit.Race.DisplayName()})", RaceCatalog.GetModifiers(unit.Race).StrengthBonus) }
                .Concat(EffectContributions(unit, e => e.StrengthBonus)));

        private Tooltip IntelligenceTooltip(BaseUnit unit) => StatTooltip("INT - Intelligence",
            "Raises the damage of spells and magical weapons, and the chance that afflictions from magical hits land.", unit.Intelligence,
            EffectContributions(unit, e => e.IntelligenceBonus));

        private Tooltip DefenseTooltip(BaseUnit unit) => StatTooltip("DEF - Defense",
            "Reduces physical (Sharp and Blunt) damage taken, with diminishing returns, and the chance that afflictions from physical hits land.", unit.Defense,
            new[] { ($"race ({unit.Race.DisplayName()})", RaceCatalog.GetModifiers(unit.Race).DefenseBonus) }
                .Concat(EffectContributions(unit, e => e.DefenseBonus)),
            $"Blocks {unit.EffectiveDefense:0}% of physical damage right now (including shields and Guard).");

        private Tooltip ResistanceTooltip(BaseUnit unit) => StatTooltip("RES - Resistance",
            "Reduces non-physical damage taken (magic, elements, poison), with diminishing returns, and the chance that afflictions from magical hits land.", unit.Resistance,
            new[] { ($"race ({unit.Race.DisplayName()})", RaceCatalog.GetModifiers(unit.Race).ResistanceBonus) }
                .Concat(EffectContributions(unit, e => e.ResistanceBonus)),
            $"Blocks {unit.ResistanceMitigationPercent:0}% of non-physical damage before shields and Guard.");

        private Tooltip AccuracyTooltip(BaseUnit unit)
        {
            var reduction = unit.StatusEffects.Where(e => e.AccuracyReductionPercent > 0f).OrderByDescending(e => e.AccuracyReductionPercent).FirstOrDefault();
            return StatTooltip("ACC - Accuracy",
                "Each point adds 0.1% hit chance to this unit's attacks.", unit.Accuracy,
                EffectContributions(unit, e => e.AccuracyBonus),
                reduction != null ? $"-{reduction.AccuracyReductionPercent * 100f:0}% from {reduction.Name} (only the strongest reduction counts)." : null,
                unit.IsKnockedDown ? "Knocked Down: attacks also lose 75% of their hit chance." : null);
        }

        private Tooltip EvasionTooltip(BaseUnit unit)
        {
            var reduction = unit.StatusEffects.Where(e => e.EvasionReductionPercent > 0f).OrderByDescending(e => e.EvasionReductionPercent).FirstOrDefault();
            var zeroer = unit.StatusEffects.FirstOrDefault(e => e.ZeroesEvasion);
            return StatTooltip("EVA - Evasion",
                "Each point takes 0.1% off the hit chance of attacks against this unit.", unit.Evasion,
                new[] { ($"race ({unit.Race.DisplayName()})", RaceCatalog.GetModifiers(unit.Race).EvasionBonus) },
                reduction != null ? $"-{reduction.EvasionReductionPercent * 100f:0}% from {reduction.Name} (only the strongest reduction counts)." : null,
                zeroer != null ? $"{zeroer.Name}: Evasion is 0." : null);
        }

        private Tooltip SpeedTooltip(BaseUnit unit) => StatTooltip("SPD - Speed",
            "Decides turn order (faster units act first). Every 15 Speed also lets the unit move 1 more tile per AP.", unit.Speed,
            EffectContributions(unit, e => e.SpeedBonus),
            unit.SpeedReductionTurnsRemaining > 0 ? $"Slowed: -{unit.SpeedReductionPercent * 100f:0}% for {unit.SpeedReductionTurnsRemaining} more turn(s)." : null,
            $"Moves {unit.TilesPerAP} tile{(unit.TilesPerAP == 1 ? "" : "s")} per AP right now.");

        // ================================================================ types, races, ranks, weapons, decks

        private RichLine TypeLine(BaseUnit unit)
        {
            var line = new RichLine().Add("Type: ", RichColors.Muted);
            var types = unit.Types;
            for (int i = 0; i < types.Count; i++)
            {
                if (i > 0) line.Add(", ", RichColors.Muted);
                string type = types[i];
                if (i == 0)
                    line.Add(type, RichColors.Clickable, RaceTooltip(unit.Race));
                else if (type == "Spellcaster")
                    line.Add(type, new Color(200, 150, 255), SpellcasterTooltip(unit));
                else
                    line.Add(type);
            }
            return line;
        }

        private Tooltip RaceTooltip(Race race)
        {
            var mods = RaceCatalog.GetModifiers(race);
            var tip = new Tooltip(race.DisplayName()).Line("Race", RichColors.Muted);
            bool any = false;
            void Stat(int value, string stat)
            {
                if (value == 0) return;
                tip.Modifier($"{SignedNumber(value)} {stat}", value > 0);
                any = true;
            }
            Stat(mods.StrengthBonus, "STR");
            Stat(mods.DefenseBonus, "DEF");
            Stat(mods.ResistanceBonus, "RES");
            Stat(mods.EvasionBonus, "EVA");
            foreach (var (damageType, mod) in mods.DamageVulnerabilities)
            {
                tip.Modifier($"{(mod >= 0 ? "+" : "")}{mod * 100f:0}% {damageType} damage taken", mod < 0);
                any = true;
            }
            if (!any)
                tip.Line("No stat modifiers.", RichColors.Muted);

            var innate = RaceAttacks.GetInnateMoves(race);
            if (innate.Count > 0)
                tip.Line(new RichLine().Add("Innate attacks: ", RichColors.Muted).Add(string.Join(", ", innate.Select(m => m.Name))));
            return tip;
        }

        private static Tooltip RankTooltip(UnitRank rank) => new Tooltip($"{rank} rank")
            .Line("A unit's rank sets its maximum AP and how far it can see, and unlocks some abilities.")
            .Modifier($"{RankCatalog.GetMaxAP(rank)} max AP", null)
            .Modifier($"{RankCatalog.GetViewRange(rank)} tile view range", null)
            .Line("Elite and Hero rank units can Summon Portal.", RichColors.Muted);

        private static Tooltip WeaponTooltip(BaseUnit unit, Weapon weapon, Move move)
        {
            var tip = new Tooltip(weapon.Name);
            if (!string.IsNullOrEmpty(weapon.Description))
                tip.Line(weapon.Description);
            if (weapon.Type.HasValue)
                tip.Line(new RichLine().Add("Weapon type: ", RichColors.Muted).Add(weapon.Type.Value.ToString()));
            tip.Line(weapon == unit.EquippedWeapon
                ? "Equipped: its attacks cost their normal AP."
                : "Carried, not equipped: using its attacks costs +1 AP to draw it.", RichColors.Muted);
            if (move != null && weapon.SpecialistAttacks.Contains(move) && weapon.Type.HasValue)
                tip.Line($"{move.Name} is a specialist attack: only classes trained in {weapon.Type.Value}s ({unit.Class} here) can use it.", RichColors.Muted);
            foreach (var modifier in weapon.Modifiers)
            {
                tip.Line(new RichLine().Add(modifier.Name, ModifierColor).Add(modifier.Source != null ? $" (by {modifier.Source.Name})" : "", RichColors.Muted));
                foreach (var effect in modifier.DescribeEffects())
                    tip.Modifier(effect, true);
            }
            return tip;
        }

        private static readonly Color ModifierColor = new Color(200, 160, 255);

        /// <summary>Tooltip for an ObjectModifier on an item (e.g. "Enchanted").</summary>
        private static Tooltip ObjectModifierTooltip(ObjectModifier modifier)
        {
            var tip = new Tooltip(modifier.Name, ModifierColor);
            if (!string.IsNullOrEmpty(modifier.Description))
                tip.Line(modifier.Description);
            if (modifier.Source != null)
                tip.Line($"Applied by {modifier.Source.Name}.", RichColors.Muted);
            foreach (var effect in modifier.DescribeEffects())
                tip.Modifier(effect, true);
            if (modifier.HasOnHitDamage)
                tip.Line($"The extra {modifier.OnHitDamageType} damage is reduced by the target's RES.", RichColors.Muted);
            return tip;
        }

        private Tooltip SpellcasterTooltip(BaseUnit unit)
        {
            var tip = new Tooltip("Spellcaster", new Color(200, 150, 255))
                .Line("Casts spell cards beyond a single hero class's own deck: specific cards, other classes' cards, or several decks at once.");
            foreach (var deck in unit.Decks)
                tip.Modifier(deck.AllCards ? $"{deck.Class}: all cards" : $"{deck.Class}: {string.Join(", ", deck.CardNames)}", null);
            return tip;
        }

        private Tooltip DeckTooltip(DeckAccess deck)
        {
            var cards = deck.GetCards();
            var tip = new Tooltip($"{deck.Class} deck")
                .Line(deck.AllCards ? $"Can cast every {deck.Class} spell card." : $"Can cast only these {deck.Class} spell cards:", RichColors.Muted);
            if (cards.Count == 0)
                tip.Line("  (no matching cards)", RichColors.Muted);
            foreach (var card in cards)
                tip.Line(new RichLine().Add("  " + card.Name, RichColors.Clickable)
                    .Add(card.Effect != null && card.Effect.MPCost > 0 ? $"  {card.Effect.MPCost} MP" : "", RichColors.Muted));
            return tip;
        }

        /// <summary>The class's avatar (Content/imgs/Avatar), used as its deck icon. Null if not loaded - callers fall back to text.</summary>
        private Microsoft.Xna.Framework.Graphics.Texture2D GetClassIcon(HeroClass heroClass)
        {
            int index = (int)heroClass; // AvatarFileNames is in HeroClass order: Sorcerer, Warrior, Cleric, Hunter
            return _avatarTextures != null && index >= 0 && index < _avatarTextures.Length ? _avatarTextures[index] : null;
        }
    }
}
