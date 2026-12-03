// Rule v2.0 (contract 35, docs/powers_api.md): the biome holds no power any more; every power is a switch and values in ONE saved
// settings object that applies whatever the biome. This file is the table the menu page iterates (PowerSettings.All), the read and
// write API of every power, the presets, and Resolve(), which turns the saved settings (plus the command line) into the RuleTraits
// and the SimConfig tweaks of a round. Storage: SaveData.GetPower* / SetPower* ("pio.Pw.<Id>.On", "pio.Pw.<Id>.<ValueId>",
// "pio.Pw.<Id>.Choice"); the round time and the country size stay in SaveData (RoundSeconds, CountryScale) and are exposed here as
// external Choice rows. Display texts (French and English) are listed in the table below and merged into Strings (Strings.Fr / En).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PainterIO.Core;

namespace PainterIO.Runtime
{
    /// <summary>Stable ids of the rows and of their values (the strings PowerSettings and SaveData use).</summary>
    public static class PowerIds
    {
        // Biome powers (Core TraitId of the same name).
        public const string Inertia = "Inertia";
        public const string Coalescence = "Coalescence";
        public const string Propagation = "Propagation";
        public const string ScorchedEarth = "ScorchedEarth";
        public const string Conduction = "Conduction";
        public const string ArcReach = "ArcReach";
        public const string KillInheritance = "KillInheritance";
        // Field bonuses and lasso.
        public const string BoostBonus = "BoostBonus";
        public const string ShieldBonus = "ShieldBonus";
        /// <summary>Rule v2.5 (docs/skills/SKILLS_CONTRACT.md section 9): the Bomb field bonus (same string as SkillIds.BombBonus).</summary>
        public const string BombBonus = "BombBonus";
        public const string Lasso = "Lasso";
        public const string SelfCross = "SelfCross";
        // Base rules.
        public const string SparkSpeed = "SparkSpeed";
        public const string BorderRide = "BorderRide";
        public const string SeveredDomain = "SeveredTerritory";   // value kept for saved data (PlayerPrefs, Strings keys, PowerDemos video)
        public const string BridgeBand = "BridgeBand";
        public const string ConquestGoal = "ConquestGoal";
        // Round and bots.
        public const string RoundDuration = "RoundDuration";
        public const string CountryScale = "CountryScale";
        public const string BotDifficulty = "BotDifficulty";

        // Value ids.
        public const string TurnRateDeg = "TurnRateDeg";
        public const string MaxHoleArea = "MaxHoleArea";
        public const string Interval = "Interval";
        public const string Rings = "Rings";
        public const string Duration = "Duration";
        public const string HomeSpeedFactor = "HomeSpeedFactor";
        public const string ContactScale = "ContactScale";
        public const string Share = "Share";
        public const string SpawnInterval = "SpawnInterval";
        public const string Factor = "Factor";
        public const string Delay = "Delay";
        public const string HalfWidth = "HalfWidth";
        public const string Percent = "Percent";
        /// <summary>Rule v2.5: the radius of the Bomb's explosion (u).</summary>
        public const string Radius = "Radius";
    }

    public enum PowerKind
    {
        /// <summary>An on/off switch only (Lasso).</summary>
        Switch,
        /// <summary>A switch and one or two values (the biome powers, the bonuses, border ride, conquest goal).</summary>
        SwitchWithValues,
        /// <summary>One value, no switch (spark speed factor, bridge band half width).</summary>
        ValueOnly,
        /// <summary>One choice among a few options (severed domain, round time, country size).</summary>
        Choice,
    }

    /// <summary>Where a row goes in the page.</summary>
    public enum PowerGroup { BiomePower, FieldBonus, Lasso, BaseRule, Round, Bots }

    /// <summary>How a value is shown (PowerSettings.FormatValue).</summary>
    public enum PowerUnit { None, Seconds, Percent, PercentPoints, Degrees, Factor, Area, Distance }

    /// <summary>One value of a row: range, step, default and display data.</summary>
    public sealed class PowerValue
    {
        public readonly string Id;
        public readonly double Min, Max, Step, Default;
        public readonly PowerUnit Unit;
        public readonly int Decimals;

        /// <summary>For the trait rows: 1 = TraitSpec.P1, 2 = P2 (0 for the other rows).</summary>
        public readonly int TraitParam;

        /// <summary>Strings key of the label of the value (French and English exist), "power.&lt;RowId&gt;.v.&lt;ValueId&gt;".</summary>
        public string LabelKey { get; internal set; }

        public PowerValue(string id, double min, double max, double step, double def, PowerUnit unit, int decimals, int traitParam)
        {
            Id = id;
            Min = min;
            Max = max;
            Step = step;
            Default = def;
            Unit = unit;
            Decimals = decimals;
            TraitParam = traitParam;
        }

        /// <summary>Number of steps from Min to Max.</summary>
        public int StepCount => (int)Math.Round((Max - Min) / Step);

        /// <summary>The nearest step of the range (clamped; NaN gives the default).</summary>
        public double Snap(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return Default;
            value = Math.Max(Min, Math.Min(Max, value));
            double snapped = Min + Math.Round((value - Min) / Step, MidpointRounding.AwayFromZero) * Step;
            return Math.Round(Math.Max(Min, Math.Min(Max, snapped)), 6);
        }
    }

    /// <summary>One row of the powers table.</summary>
    public sealed class PowerDef
    {
        public readonly string Id;
        public readonly PowerKind Kind;
        public readonly PowerGroup Group;

        /// <summary>Strings keys of the name and of the one-line description (French and English exist), "power.&lt;Id&gt;.name" / ".desc".</summary>
        public readonly string NameKey, DescKey;

        /// <summary>The default of the switch (true for every power, bonus and the lasso, and for border ride and conquest goal).</summary>
        public readonly bool DefaultOn;

        /// <summary>The values of the row (empty for a Switch or a Choice).</summary>
        public readonly IReadOnlyList<PowerValue> Values;

        /// <summary>The Core trait of a biome power row, else null.</summary>
        public readonly TraitId? Trait;

        /// <summary>Choice rows: the Strings key of each option, the number each stands for (seconds, area factor), the default index.</summary>
        public readonly IReadOnlyList<string> ChoiceKeys;
        public readonly IReadOnlyList<double> ChoiceNumbers;
        public readonly int DefaultChoice;

        /// <summary>True for the rows stored in SaveData rather than in the power keys (the round time and the country size).</summary>
        public bool External => Id == PowerIds.RoundDuration || Id == PowerIds.CountryScale;

        /// <summary>The row has an on/off switch (Switch, SwitchWithValues).</summary>
        public bool HasSwitch => Kind == PowerKind.Switch || Kind == PowerKind.SwitchWithValues;

        internal PowerDef(string id, PowerKind kind, PowerGroup group, bool defaultOn, TraitId? trait, PowerValue[] values,
                          string[] choiceKeys, double[] choiceNumbers, int defaultChoice)
        {
            Id = id;
            Kind = kind;
            Group = group;
            NameKey = "power." + id + ".name";
            DescKey = "power." + id + ".desc";
            DefaultOn = defaultOn;
            Trait = trait;
            Values = Array.AsReadOnly(values ?? new PowerValue[0]);
            ChoiceKeys = Array.AsReadOnly(choiceKeys ?? new string[0]);
            ChoiceNumbers = Array.AsReadOnly(choiceNumbers ?? new double[0]);
            DefaultChoice = defaultChoice;
        }

        /// <summary>The value of that id, null when the row has none.</summary>
        public PowerValue Value(string valueId)
        {
            for (int k = 0; k < Values.Count; k++)
            {
                if (Values[k].Id == valueId) return Values[k];
            }
            return null;
        }
    }

    /// <summary>A preset is data: the powers it switches on and its spark speed factor; everything else of the power rows goes to its default.</summary>
    public sealed class PowerPreset
    {
        public readonly string Id;
        public readonly string NameKey;
        public readonly IReadOnlyList<string> On;
        public readonly double SparkFactor;

        internal PowerPreset(string id, double sparkFactor, params string[] on)
        {
            Id = id;
            NameKey = "power.preset." + id;
            SparkFactor = sparkFactor;
            On = Array.AsReadOnly(on);
        }
    }

    /// <summary>
    /// What the saved settings (and the command line) give a round: the trait set and the config tweaks. ApplyTo copies them into
    /// a SimConfig. The round time and the country size are not part of it (GameSession sets them).
    /// </summary>
    public sealed class ResolvedPowers
    {
        public RuleTraits Traits = RuleTraits.Classic;
        public bool LassoOn;
        public bool SelfCrossOn = true;
        public BonusSpec Boost, Shield;

        /// <summary>Rule v2.5: the Bomb field bonus (Duration unused, always 0) and the radius of its explosion (SimConfig.BombBonus, SimConfig.BombRadius).</summary>
        public BonusSpec Bomb = new BonusSpec(false, TraitDefaults.BonusSpawnInterval, 0.0);
        public double BombRadius = TraitDefaults.BombRadius;

        public double SparkSpeedFactor = Tuning.SparkSpeedFactor;
        public double BridgeBandHalfWidth = TraitDefaults.KillInheritanceBandHalfWidth;
        public bool BorderRideOn = true;
        public double BorderRideFactor = 3.0, BorderRideDelay = 1.0;
        public SeveredDomainRule Severed = SeveredDomainRule.Neutral;

        /// <summary>The conquest goal as a share of the conquerable cells, 0 when the goal is off (SimConfig.ConquestShare).</summary>
        public double ConquestShare = Conquest.DefaultShare;

        /// <summary>
        /// Rule v2.1 (docs/skills/SKILLS_CONTRACT.md): the round is played with the skill tree (PowerSettings.TreeActive).
        /// The skill switches of the page are then ignored: Traits is classic (no skill trait, no Inertia), the lasso and
        /// the field bonuses (Boost, Shield, Bomb) are off here, and the caller gives each participant its own skills (GameSession.TreeSkills, set
        /// as SimConfig.Skills after CapSpeedFor and ApplyTo). The conquest goal is the page's in both modes; the border
        /// ride (rule v2.3), the severed domain and the bridge band (rule v2.4) and the spark (rule v2.8) are skills of the
        /// tree: the round then has the rule on, severed land neutral, the default band and the default spark factor
        /// (unused: each participant's own spark, or none, applies).
        /// </summary>
        public bool TreeMode;

        /// <summary>
        /// Rule v2.1, per player since v2.3: lowers the border ride factor of each of these players that would outrun
        /// what the Simulation's HeadGrace check allows (it throws otherwise). Per player the engine multiplies its own
        /// skills (PlayerSkills.MaxOwnSpeedFactor: the larger of Conduction and the away speed of rule v2.8 x (1 +
        /// KillSpeedBoost cap)), the Boost factor when that player can be boosted and its border ride factor; the product
        /// must stay within PowerSettings.MaxSpeedProduct. With the tree's largest values (away 1.8, kill cap 0.3, Boost
        /// 1.3, border ride 3) it is 1.8 x 1.3 x 1.3 x 3 = 9.126 &lt; 9.8, so no factor is lowered today.
        /// Call it before ApplyTo (and before Matches) with the skills of the round: it changes the entries of 'skills'.
        /// A player lowered to 1 or less keeps a factor just above 1, so it still owns the skill (it rides, without gain).
        /// </summary>
        public void CapSpeedFor(PlayerSkills[] skills)
        {
            if (skills == null || !BorderRideOn) return;
            for (int k = 0; k < skills.Length; k++)
            {
                PlayerSkills s = skills[k];
                if (s == null || !s.HasBorderRide) continue;
                double others = s.MaxOwnSpeedFactor * (s.HasBoost ? TraitDefaults.BoostSpeedFactor : 1.0);
                if (others * s.BorderRideFactor > PowerSettings.MaxSpeedProduct)
                    s.BorderRideFactor = Math.Max(1.0001, PowerSettings.MaxSpeedProduct / others);
            }
        }

        /// <summary>
        /// Copies everything into the config: traits, spark factor, bridge band, severed rule, conquest share, border ride, lasso (per exit) and bonuses.
        /// In TreeMode this is only the base of the config: the caller then sets SimConfig.Skills (GameSession.TreeSkills).
        /// </summary>
        public void ApplyTo(SimConfig config)
        {
            config.Traits = Traits ?? RuleTraits.Classic;
            config.SparkSpeedFactor = SparkSpeedFactor;
            config.InheritanceBandHalfWidth = BridgeBandHalfWidth;
            config.SeveredDomain = Severed;
            config.ConquestShare = ConquestShare;
            config.BorderRide = BorderRideOn ? BorderRideRule.On : BorderRideRule.Off;
            config.BorderRideFactor = BorderRideFactor;
            config.BorderRideDelay = BorderRideDelay;
            config.SelfCrossAllowed = SelfCrossOn;
            config.LassoEnabled = LassoOn && SelfCrossOn;
            config.LassoMode = LassoMode.PerExit;
            config.BoostBonus = Boost;
            config.ShieldBonus = Shield;
            config.BombBonus = Bomb;
            config.BombRadius = BombRadius;
        }

        /// <summary>Canonical text for logs: the traits, the lasso, the bonuses and the base values that differ.</summary>
        public string Key
        {
            get
            {
                var sb = new StringBuilder();
                if (TreeMode)
                {
                    // The skills are per participant (GameSession.SkillsKey names them); only the base values are global.
                    sb.Append("skill-tree");   // rule v2.8: the spark too is per participant
                    return sb.ToString();
                }
                sb.Append(Traits != null ? Traits.ToString() : "classic");
                if (!SelfCrossOn) sb.Append(" self-cross-lethal");
                if (LassoOn) sb.Append(" lasso");
                if (Boost.Enabled) sb.Append(" boost(").Append(Num(Boost.SpawnInterval)).Append(',').Append(Num(Boost.Duration)).Append(')');
                if (Shield.Enabled) sb.Append(" shield(").Append(Num(Shield.SpawnInterval)).Append(',').Append(Num(Shield.Duration)).Append(')');
                if (Bomb.Enabled) sb.Append(" bomb(").Append(Num(Bomb.SpawnInterval)).Append(',').Append(Num(BombRadius)).Append(')');
                sb.Append(" spark=").Append(Num(SparkSpeedFactor));
                return sb.ToString();
            }
        }

        /// <summary>
        /// True when a running simulation's config already carries these powers (GameSession.RefreshAttractTraits). In
        /// TreeMode only the base rules are compared here: the skills are per participant (SimConfig.Skills), and a config
        /// does not say which mode built it, so GameSession compares the mode and the skills itself (GameSession.SkillsKey:
        /// null for a round of the page's rules, else the text of every participant's skills).
        /// </summary>
        public bool Matches(SimConfig applied)
        {
            if (applied == null) return false;
            RuleTraits want = Traits ?? RuleTraits.Classic;
            if (applied.LassoMode != LassoMode.PerExit) return false;
            if (!TreeMode)
            {
                if (!want.Equals(applied.Traits ?? RuleTraits.Classic)) return false;
                if (applied.SelfCrossAllowed != SelfCrossOn) return false;
                if (applied.LassoEnabled != (LassoOn && SelfCrossOn)) return false;
                if (!SameBonus(applied.BoostBonus, Boost) || !SameBonus(applied.ShieldBonus, Shield)) return false;
                if (!SameBonus(applied.BombBonus, Bomb) || (Bomb.Enabled && applied.BombRadius != BombRadius)) return false;
            }
            if (applied.BorderRide != (BorderRideOn ? BorderRideRule.On : BorderRideRule.Off)) return false;
            if (BorderRideOn && (applied.BorderRideFactor != BorderRideFactor || applied.BorderRideDelay != BorderRideDelay)) return false;
            if (applied.SeveredDomain != Severed || applied.ConquestShare != ConquestShare) return false;
            if (applied.InheritanceBandHalfWidth != BridgeBandHalfWidth) return false;
            if (!want.Has(TraitId.SparkSpeed) && applied.SparkSpeedFactor != SparkSpeedFactor) return false;
            return true;
        }

        private static string Num(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        private static bool SameBonus(BonusSpec a, BonusSpec b)
        {
            return a.Enabled == b.Enabled && (!a.Enabled || (a.SpawnInterval == b.SpawnInterval && a.Duration == b.Duration));
        }
    }

    public static class PowerSettings
    {

        /// <summary>Largest product of the speed factors a head can reach that Resolve allows (Simulation's HeadGrace check at 60 Hz, with a margin).</summary>
        internal const double MaxSpeedProduct = 9.8;

        // Display texts, filled by the table below (declared first so the table can register into them).
        private static readonly Dictionary<string, string> textFr = new Dictionary<string, string>();
        private static readonly Dictionary<string, string> textEn = new Dictionary<string, string>();

        private static readonly List<KeyValuePair<PowerValue, string[]>> pendingLabels = new List<KeyValuePair<PowerValue, string[]>>();

        private static readonly PowerDef[] all = BuildTable();
        private static readonly PowerPreset[] presets = BuildPresets();

        /// <summary>Every row, in page order (group by group).</summary>
        public static IReadOnlyList<PowerDef> All => all;

        /// <summary>The four presets (Classic, Liquid, Fire, Electric).</summary>
        public static IReadOnlyList<PowerPreset> Presets => presets;

        /// <summary>The French (0) or English (1) texts of the table, merged into Strings by its static constructor.</summary>
        public static IReadOnlyDictionary<string, string> Texts(int language) => language == Strings.English ? textEn : textFr;

        public static PowerDef Get(string id)
        {
            PowerDef d = Find(id);
            if (d == null) throw new ArgumentOutOfRangeException(nameof(id), id, "unknown power id");
            return d;
        }

        public static PowerDef Find(string id)
        {
            for (int k = 0; k < all.Length; k++)
            {
                if (all[k].Id == id) return all[k];
            }
            return null;
        }

        /// <summary>The rows of a group, in page order.</summary>
        public static List<PowerDef> InGroup(PowerGroup group)
        {
            var list = new List<PowerDef>();
            for (int k = 0; k < all.Length; k++)
            {
                if (all[k].Group == group) list.Add(all[k]);
            }
            return list;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Read and write.

        /// <summary>The switch of a row. A row without a switch is always on.</summary>
        public static bool IsOn(string id)
        {
            PowerDef d = Get(id);
            if (id == PowerIds.Lasso && !IsOn(PowerIds.SelfCross)) return false;
            return d.HasSwitch ? SaveData.GetPowerBool(id + ".On", d.DefaultOn) : true;
        }

        /// <summary>Sets the switch (raises SaveData.Changed). No-op for a row without a switch.</summary>
        public static void SetOn(string id, bool on)
        {
            PowerDef d = Get(id);
            if (id == PowerIds.Lasso && on && !IsOn(PowerIds.SelfCross)) return;
            if (!d.HasSwitch) return;
            SaveData.Batch(() =>
            {
                if (id == PowerIds.SelfCross && !on)
                    SaveData.SetPowerBool(PowerIds.Lasso + ".On", Get(PowerIds.Lasso).DefaultOn, false);
                SaveData.SetPowerBool(id + ".On", d.DefaultOn, on);
            });
        }

        /// <summary>A value of a row, snapped to its step (the default when never set).</summary>
        public static double GetValue(string id, string valueId)
        {
            PowerValue v = ValueOf(id, valueId);
            float stored = SaveData.GetPowerFloat(id + "." + valueId, (float)v.Default, (float)v.Min, (float)v.Max);
            return v.Snap(stored);
        }

        /// <summary>Sets a value (clamped and snapped to its step; raises SaveData.Changed).</summary>
        public static void SetValue(string id, string valueId, double value)
        {
            PowerValue v = ValueOf(id, valueId);
            SaveData.SetPowerFloat(id + "." + valueId, (float)v.Default, (float)v.Min, (float)v.Max, (float)v.Snap(value));
        }

        /// <summary>The selected option index of a Choice row (RoundDuration and CountryScale read SaveData).</summary>
        public static int GetChoice(string id)
        {
            PowerDef d = Get(id);
            if (d.Kind != PowerKind.Choice) throw new InvalidOperationException(id + " is not a Choice row");
            if (id == PowerIds.RoundDuration) return NearestIndex(d.ChoiceNumbers, SaveData.RoundSeconds);
            if (id == PowerIds.CountryScale) return CountryScale.IndexOf(SaveData.CountryScale);
            return SaveData.GetPowerInt(id + ".Choice", d.DefaultChoice, 0, d.ChoiceKeys.Count - 1);
        }

        /// <summary>Selects an option of a Choice row (clamped; raises SaveData.Changed).</summary>
        public static void SetChoice(string id, int index)
        {
            PowerDef d = Get(id);
            if (d.Kind != PowerKind.Choice) throw new InvalidOperationException(id + " is not a Choice row");
            index = Math.Max(0, Math.Min(d.ChoiceKeys.Count - 1, index));
            if (id == PowerIds.RoundDuration) SaveData.RoundSeconds = (float)d.ChoiceNumbers[index];
            else if (id == PowerIds.CountryScale) SaveData.CountryScale = (int)d.ChoiceNumbers[index];
            else SaveData.SetPowerInt(id + ".Choice", d.DefaultChoice, 0, d.ChoiceKeys.Count - 1, index);
        }

        /// <summary>The Strings key of an option of a Choice row.</summary>
        public static string ChoiceKey(string id, int index) => Get(id).ChoiceKeys[index];

        /// <summary>A value as the page shows it: "6 s", "+30 %" style text in the given language (-1: the current one).</summary>
        public static string FormatValue(PowerValue v, double value, int language = -1)
        {
            if (language < 0) language = Strings.Language;
            string number = Strings.Decimal(value, v.Decimals, language);
            switch (v.Unit)
            {
                case PowerUnit.Seconds: return Strings.FormatIn(language, "options.seconds_value", number);
                case PowerUnit.Percent: return Strings.FormatIn(language, "fmt.percent", Strings.Decimal(value * 100.0, 0, language));
                case PowerUnit.PercentPoints: return Strings.FormatIn(language, "fmt.percent", number);
                case PowerUnit.Degrees: return Strings.FormatIn(language, "power.unit.deg", number);
                case PowerUnit.Factor: return Strings.FormatIn(language, "options.factor_value", number);
                case PowerUnit.Area: return Strings.FormatIn(language, "power.unit.area", number);
                case PowerUnit.Distance: return Strings.FormatIn(language, "power.unit.dist", number);
                default: return number;
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Presets and reset.

        /// <summary>
        /// Applies a preset by id (Classic, Liquid, Fire or Electric; case-insensitive): every biome power, bonus and the lasso
        /// goes to its default values, the preset's powers are switched on and the spark speed factor is set. Border ride,
        /// severed domain, bridge band, conquest goal, round time, country size and bot difficulty are not touched. One
        /// SaveData.Changed. Returns false for an unknown name.
        /// </summary>
        public static bool ApplyPreset(string name)
        {
            PowerPreset preset = FindPreset(name);
            if (preset == null) return false;
            SaveData.Batch(() =>
            {
                for (int k = 0; k < all.Length; k++)
                {
                    PowerDef d = all[k];
                    if (!IsPresetRow(d)) continue;
                    ResetRow(d);
                    SetOn(d.Id, Array.IndexOf(ToArray(preset.On), d.Id) >= 0);
                }
                SetValue(PowerIds.SparkSpeed, PowerIds.Factor, preset.SparkFactor);
            });
            return true;
        }

        /// <summary>The id of the preset whose switches and spark factor equal the current ones, else null (for the page's highlight).</summary>
        public static string MatchingPreset()
        {
            for (int p = 0; p < presets.Length; p++)
            {
                bool same = Math.Abs(GetValue(PowerIds.SparkSpeed, PowerIds.Factor) - presets[p].SparkFactor) < 1e-6;
                for (int k = 0; same && k < all.Length; k++)
                {
                    if (!IsPresetRow(all[k])) continue;
                    same = IsOn(all[k].Id) == (Array.IndexOf(ToArray(presets[p].On), all[k].Id) >= 0);
                }
                if (same) return presets[p].Id;
            }
            return null;
        }

        /// <summary>
        /// Every power, base rule and the bot difficulty back to its default (every biome power, the three bonuses and the lasso on,
        /// border ride and conquest goal on, bot difficulty 20 percent, spark factor 1.8, ...). The round time and the country size (SaveData) are not
        /// touched. One SaveData.Changed.
        /// </summary>
        public static void ResetToDefaults()
        {
            SaveData.Batch(() =>
            {
                for (int k = 0; k < all.Length; k++)
                {
                    if (!all[k].External) ResetRow(all[k]);
                }
                // Rule v2.1: the two options of the top of the page go back to their defaults too (tree on, biome mix off).
                SkillProgress.TreeOn = true;
                SkillProgress.BiomeMixOn = false;
            });
        }

        // ------------------------------------------------------------------------------------------------------------
        // Resolution.

        /// <summary>
        /// The trait set and config tweaks of a round from the saved settings, whatever the biome. With commandLine (the default)
        /// the command line applies on top: -classic (every power off), -traits "&lt;key&gt;" (the exact trait set; "default" keeps
        /// the saved one), -trait Id=0|1 (adds with the TraitDefaults parameters or removes one trait, in order), -sparkFactor.
        /// -lasso is applied by the caller (GameSession.CreateRound takes it as a parameter).
        /// </summary>
        public static ResolvedPowers Resolve(bool commandLine = true)
        {
            bool On(string id) => IsOn(id);
            double Value(string id, PowerValue value) => GetValue(id, value.Id);
            BonusSpec Bonus(string id)
            {
                PowerDef power = Get(id);
                return new BonusSpec(On(id), Value(id, power.Value(PowerIds.SpawnInterval)), Value(id, power.Value(PowerIds.Duration)));
            }
            var r = new ResolvedPowers();
            var specs = new List<TraitSpec>();
            for (int k = 0; k < all.Length; k++)
            {
                PowerDef d = all[k];
                if (!d.Trait.HasValue || !On(d.Id)) continue;
                double p1 = double.NaN, p2 = double.NaN;
                for (int v = 0; v < d.Values.Count; v++)
                {
                    double value = Value(d.Id, d.Values[v]);
                    if (d.Values[v].TraitParam == 1) p1 = value;
                    else if (d.Values[v].TraitParam == 2) p2 = value;
                }
                specs.Add(new TraitSpec(d.Trait.Value, p1, p2));
            }
            r.Traits = new RuleTraits(specs);
            r.SelfCrossOn = IsOn(PowerIds.SelfCross);
            r.LassoOn = On(PowerIds.Lasso);
            r.Boost = Bonus(PowerIds.BoostBonus);
            r.Shield = Bonus(PowerIds.ShieldBonus);
            // Rule v2.5: the Bomb has a radius instead of a duration (its BonusSpec.Duration stays 0, as SimConfig's).
            r.Bomb = new BonusSpec(On(PowerIds.BombBonus), GetValue(PowerIds.BombBonus, PowerIds.SpawnInterval), 0.0);
            r.BombRadius = GetValue(PowerIds.BombBonus, PowerIds.Radius);
            r.SparkSpeedFactor = GetValue(PowerIds.SparkSpeed, PowerIds.Factor);
            r.BridgeBandHalfWidth = GetValue(PowerIds.BridgeBand, PowerIds.HalfWidth);
            r.BorderRideOn = IsOn(PowerIds.BorderRide);
            r.BorderRideFactor = GetValue(PowerIds.BorderRide, PowerIds.Factor);
            r.BorderRideDelay = GetValue(PowerIds.BorderRide, PowerIds.Delay);
            r.Severed = SeveredOf(GetChoice(PowerIds.SeveredDomain));
            r.ConquestShare = IsOn(PowerIds.ConquestGoal) ? GetValue(PowerIds.ConquestGoal, PowerIds.Share) : 0.0;

            if (commandLine)
            {
                if (LaunchArgs.Classic)
                {
                    r.LassoOn = false;
                    r.Boost.Enabled = false;
                    r.Shield.Enabled = false;
                    r.Bomb.Enabled = false;
                }
                string key = LaunchArgs.TraitsKey;
                if (BiomeTraitTable.IsDefaultKeyword(key)) key = null;
                r.Traits = BiomeTraitTable.Compose(r.Traits, BiomeId.Liquid, LaunchArgs.Classic, key, LaunchArgs.TraitToggles);
                if (LaunchArgs.SparkFactor.HasValue) r.SparkSpeedFactor = LaunchArgs.SparkFactor.Value;
            }

            // Rule v2.1: with the skill tree the skill switches of the page are ignored (each participant plays its own
            // skills, GameSession.TreeSkills) and Inertia is off; the base rules above stay the page's. The speed bound
            // then depends on the skills of the round's players: the caller applies it (ResolvedPowers.CapSpeedFor).
            r.TreeMode = TreeActive(commandLine);
            if (r.TreeMode)
            {
                r.Traits = RuleTraits.Classic;
                r.SelfCrossOn = true;
                r.LassoOn = false;
                r.Boost.Enabled = false;
                r.Shield.Enabled = false;
                // Rule v2.5: the Bomb is a shared skill too; each participant carries the human's values (SkillTree.CopyShared).
                r.Bomb.Enabled = false;
                r.BombRadius = TraitDefaults.BombRadius;
                // Rule v2.3: the border ride is a skill of the tree. The rule stays on (the mechanic) and each participant
                // rides at its own factor (PlayerSkills.BorderRideFactor), not at all without the skill.
                r.BorderRideOn = true;
                // Rule v2.4: the conquest of severed land and the wider bridge are skills of the tree. The round keeps the
                // base behaviour (severed land turns neutral, the default band) and each participant adds its own.
                r.Severed = SeveredDomainRule.Neutral;
                r.BridgeBandHalfWidth = TraitDefaults.KillInheritanceBandHalfWidth;
                // Rule v2.8: the spark is a skill of the tree (PlayerSkills.SparkSpeedFactor of each participant); the
                // round's factor is never read by the engine then, it keeps the default so the page's value does not leak.
                r.SparkSpeedFactor = Tuning.SparkSpeedFactor;
                return r;
            }

            // The head's largest reachable speed (conduction x border ride x boost) must stay below what HeadGrace allows.
            double others = (r.Traits.Has(TraitId.Conduction) ? r.Traits.Get(TraitId.Conduction).P1 : 1.0)
                            * (r.Boost.Enabled ? TraitDefaults.BoostSpeedFactor : 1.0);
            if (r.BorderRideOn && others * r.BorderRideFactor > MaxSpeedProduct) r.BorderRideFactor = Math.Max(1.0, MaxSpeedProduct / others);
            return r;
        }

        /// <summary>
        /// Rule v2.1 (docs/skills/SKILLS_CONTRACT.md): true when rounds are played with the skill tree: the option
        /// SkillProgress.TreeOn is on and, with commandLine (the default), no command line flag forces the round's skills
        /// (-classic, -traits, -trait, -lasso). With one of those flags the rounds keep the global behaviour of the page
        /// and of the flags, so probes and scripted runs are unchanged.
        /// </summary>
        public static bool TreeActive(bool commandLine = true)
        {
            if (!SkillProgress.TreeOn) return false;
            return !commandLine || !(LaunchArgs.HasTraitArgs || LaunchArgs.Lasso.HasValue);
        }

        /// <summary>
        /// True when the row is ignored while the skill tree is on (the page shows it disabled): the biome powers, the
        /// field bonuses (Boost, Shield, Bomb), safe self-crossing, the lasso, the border ride (a skill of the tree since rule v2.3), the severed
        /// domain and the bridge band (skills of the tree since rule v2.4), the bot difficulty (automatic, rule
        /// v2.2) and the spark speed (a skill of the tree since rule v2.8: each participant's PlayerSkills.SparkSpeedFactor,
        /// none = a cut kills at once). The conquest goal stays active in both modes.
        /// </summary>
        public static bool OverriddenByTree(PowerDef def)
        {
            return def != null && (def.Group == PowerGroup.BiomePower || def.Group == PowerGroup.FieldBonus || def.Group == PowerGroup.Lasso
                                   || def.Id == PowerIds.BotDifficulty || def.Id == PowerIds.BorderRide
                                   || def.Id == PowerIds.SeveredDomain || def.Id == PowerIds.BridgeBand
                                   || def.Id == PowerIds.SparkSpeed);   // rule v2.8: the spark is a skill of the tree
        }

        /// <summary>
        /// False for the rows that are not on the skills page: the round time and the country size are settings of the
        /// Options panel since 2026-12-02 (SettingsPanel). Their definitions stay in the table (texts, help, choices).
        /// </summary>
        public static bool OnPage(PowerDef def)
        {
            return def != null && def.Group != PowerGroup.Round;
        }

        /// <summary>
        /// Rule v2.2: true when the bot difficulty follows the campaign (SkillProgress.AutoDifficulty) instead of the saved
        /// percentage: the skill tree is on (TreeActive) and "-aidiff" is not on the command line.
        /// </summary>
        public static bool AutoDifficultyActive()
        {
            return TreeActive() && string.IsNullOrEmpty(LaunchArgs.Value("-aidiff"));
        }

        /// <summary>
        /// Bot difficulty of a round (0..1, AiTraits.ApplyDifficulty): the command line "-aidiff x" wins; else, with the skill
        /// tree on, the automatic value of the campaign (SkillProgress.AutoDifficulty: 0 on the first country, 1 on the
        /// last); else the saved value of the BotDifficulty row (a percentage, default 20 percent), the same in every round.
        /// </summary>
        public static double BotDifficulty()
        {
            string forced = LaunchArgs.Value("-aidiff");
            if (!string.IsNullOrEmpty(forced)
                && double.TryParse(forced, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                return Math.Max(0.0, Math.Min(1.0, d));
            // Rule v2.2: with the skill tree on the difficulty follows the campaign, 0 on the first country, 1 on the last.
            if (TreeActive()) return SkillProgress.AutoDifficulty;
            return GetValue(PowerIds.BotDifficulty, PowerIds.Percent) / 100.0;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Internals.

        private static SeveredDomainRule SeveredOf(int choice)
        {
            switch (choice)
            {
                case 1: return SeveredDomainRule.Capturer;
                case 2: return SeveredDomainRule.Off;
                default: return SeveredDomainRule.Neutral;
            }
        }

        private static PowerValue ValueOf(string id, string valueId)
        {
            PowerValue v = Get(id).Value(valueId);
            if (v == null) throw new ArgumentOutOfRangeException(nameof(valueId), valueId, "unknown value of " + id);
            return v;
        }

        private static PowerPreset FindPreset(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            for (int p = 0; p < presets.Length; p++)
            {
                if (string.Equals(presets[p].Id, name.Trim(), StringComparison.OrdinalIgnoreCase)) return presets[p];
            }
            return null;
        }

        private static bool IsPresetRow(PowerDef d)
        {
            return d.Id != PowerIds.SelfCross && (d.Group == PowerGroup.BiomePower || d.Group == PowerGroup.FieldBonus || d.Group == PowerGroup.Lasso);
        }

        private static void ResetRow(PowerDef d)
        {
            if (d.HasSwitch) SetOn(d.Id, d.DefaultOn);
            for (int v = 0; v < d.Values.Count; v++) SetValue(d.Id, d.Values[v].Id, d.Values[v].Default);
            if (d.Kind == PowerKind.Choice && !d.External) SetChoice(d.Id, d.DefaultChoice);
        }

        private static string[] ToArray(IReadOnlyList<string> list)
        {
            var array = new string[list.Count];
            for (int k = 0; k < array.Length; k++) array[k] = list[k];
            return array;
        }

        private static int NearestIndex(IReadOnlyList<double> numbers, double value)
        {
            int best = 0;
            for (int k = 1; k < numbers.Count; k++)
            {
                if (Math.Abs(numbers[k] - value) < Math.Abs(numbers[best] - value)) best = k;
            }
            return best;
        }

        // ------------------------------------------------------------------------------------------------------------
        // The table.

        private static void Text(string key, string fr, string en)
        {
            textFr[key] = fr;
            textEn[key] = en;
        }

        private static PowerValue V(string id, string fr, string en, double min, double max, double step, double def,
                                    PowerUnit unit, int decimals, int traitParam = 0)
        {
            var v = new PowerValue(id, min, max, step, def, unit, decimals, traitParam);
            pendingLabels.Add(new KeyValuePair<PowerValue, string[]>(v, new[] { fr, en }));
            return v;
        }

        private static PowerDef Row(string id, PowerKind kind, PowerGroup group, bool defaultOn, TraitId? trait,
                                    string frName, string enName, string frDesc, string enDesc, params PowerValue[] values)
        {
            Text("power." + id + ".name", frName, enName);
            Text("power." + id + ".desc", frDesc, enDesc);
            for (int k = 0; k < values.Length; k++)
            {
                for (int p = pendingLabels.Count - 1; p >= 0; p--)
                {
                    if (!ReferenceEquals(pendingLabels[p].Key, values[k])) continue;
                    values[k].LabelKey = "power." + id + ".v." + values[k].Id;
                    Text(values[k].LabelKey, pendingLabels[p].Value[0], pendingLabels[p].Value[1]);
                    pendingLabels.RemoveAt(p);
                    break;
                }
            }
            return new PowerDef(id, kind, group, defaultOn, trait, values, null, null, 0);
        }

        private static PowerDef ChoiceRow(string id, PowerGroup group, string frName, string enName, string frDesc, string enDesc,
                                          int defaultChoice, double[] numbers, string[] frLabels, string[] enLabels)
        {
            Text("power." + id + ".name", frName, enName);
            Text("power." + id + ".desc", frDesc, enDesc);
            var keys = new string[numbers.Length];
            for (int k = 0; k < keys.Length; k++)
            {
                keys[k] = "power." + id + ".c." + k;
                Text(keys[k], frLabels[k], enLabels[k]);
            }
            return new PowerDef(id, PowerKind.Choice, group, false, null, null, keys, numbers, defaultChoice);
        }

        private static PowerDef[] BuildTable()
        {
            // Rule v2.1 (docs/skills/SKILLS_CONTRACT.md): the player reads "skills" ("compétences"), never "powers".
            Text("power.group.biome", "Compétences", "Skills");
            // The two option rows at the top of the page (SkillProgress.TreeOn, SkillProgress.BiomeMixOn).
            Text("power.option.tree.name", "Arbre de compétences", "Skill tree");
            Text("power.option.tree.desc", "Chacun joue les compétences de son arbre : les tiennes, et celles de chaque adversaire",
                 "Everyone plays the skills of their own tree: yours, and each opponent's");
            Text("power.option.mix.name", "Mélange de biomes", "Biome mix");
            Text("power.option.mix.desc", "Chaque adversaire prend le personnage et le terrain d’un biome au hasard",
                 "Each opponent takes the character and the ground of a random biome");
            // Description shown on a row the skill tree overrides (greyed, does not react).
            Text("power.tree_overrides", "Géré par l’arbre de compétences", "Set by the skill tree");
            // Description of the bot difficulty row while the skill tree is on (rule v2.2: the value follows the campaign).
            Text("power.difficulty_auto", "Automatique : monte avec tes conquêtes, de 0 % à 100 %",
                 "Automatic: rises with your conquests, from 0 % to 100 %");
            // The two skills of the tree that have no row in the page (SkillIds.KillSpeedBoost, SkillIds.KillShield).
            Text("power.KillSpeedBoost.name", "Élan", "Momentum");
            Text("power.KillSpeedBoost.desc", "Plus rapide après chaque élimination", "Faster after each elimination");
            Text("power.KillShield.name", "Sang-froid", "Cold blood");
            Text("power.KillShield.desc", "Invincible un court instant après une élimination", "Briefly invincible after an elimination");
            Text("power.group.bonus", "Bonus du terrain", "Field bonuses");
            Text("power.group.lasso", "Lasso", "Lasso");
            Text("power.group.base", "Règles de base", "Base rules");
            Text("power.group.round", "Manche", "Round");
            Text("power.group.bots", "Adversaires", "Opponents");
            Text("power.unit.deg", "{0}°", "{0}°");
            Text("power.unit.area", "{0} u²", "{0} u²");
            Text("power.unit.dist", "{0} u", "{0} u");
            Text("power.on", "Activé", "On");
            Text("power.off", "Désactivé", "Off");
            Text("power.preset.Classic", "Classique", "Classic");
            Text("power.preset.Liquid", "Liquide", "Liquid");
            Text("power.preset.Fire", "Feu", "Fire");
            Text("power.preset.Electric", "Électricité", "Electric");
            Text("power.presets", "Préréglages", "Presets");
            Text("power.reset", "Valeurs par défaut", "Set to default");

            const PowerKind sw = PowerKind.SwitchWithValues;
            var rows = new List<PowerDef>
            {
                // Biome powers (Core traits), every one on by default.
                Row(PowerIds.Inertia, sw, PowerGroup.BiomePower, true, TraitId.Inertia,
                    "Inertie", "Inertia", "Virages plus amples", "Wider turns",
                    V(PowerIds.TurnRateDeg, "Rotation max", "Max turn rate", 200, 540, 20, TraitDefaults.InertiaTurnRateDeg, PowerUnit.Degrees, 0, 1)),
                Row(PowerIds.Coalescence, sw, PowerGroup.BiomePower, true, TraitId.Coalescence,
                    "Coalescence", "Coalescence", "Les petits trous de ton terrain se comblent", "Small holes in your land fill in",
                    V(PowerIds.MaxHoleArea, "Taille des trous", "Hole size", 0.5, 8, 0.5, TraitDefaults.CoalescenceMaxHoleArea, PowerUnit.Area, 1, 1)),
                Row(PowerIds.Propagation, sw, PowerGroup.BiomePower, true, TraitId.Propagation,
                    "Propagation", "Propagation", "Ton terrain s’étend régulièrement", "Your land keeps growing",
                    V(PowerIds.Interval, "Intervalle", "Interval", 2, 10, 1, TraitDefaults.PropagationInterval, PowerUnit.Seconds, 0, 1),
                    V(PowerIds.Rings, "Anneaux", "Rings", 1, 3, 1, TraitDefaults.PropagationRings, PowerUnit.None, 0, 2)),
                Row(PowerIds.Conduction, sw, PowerGroup.BiomePower, true, TraitId.Conduction,
                    "Conduction", "Conduction", "Plus rapide sur ton terrain", "Faster on your own land",
                    V(PowerIds.HomeSpeedFactor, "Vitesse", "Speed", 1.1, 1.5, 0.05, TraitDefaults.ConductionHomeSpeedFactor, PowerUnit.Factor, 2, 1)),
                Row(PowerIds.ArcReach, sw, PowerGroup.BiomePower, true, TraitId.ArcReach,
                    "Arc électrique", "Arc reach", "Tu coupes de plus loin", "You cut from farther away",
                    V(PowerIds.ContactScale, "Portée", "Reach", 1.1, 2.0, 0.1, TraitDefaults.ArcReachContactScale, PowerUnit.Factor, 1, 1)),
                Row(PowerIds.KillInheritance, sw, PowerGroup.BiomePower, true, TraitId.KillInheritance,
                    "Héritage", "Inheritance", "Élimine un rival : son terrain est à toi", "Eliminate a rival: its land is yours",
                    V(PowerIds.Share, "Part héritée", "Share inherited", 0.1, 1.0, 0.1, TraitDefaults.KillInheritanceShare, PowerUnit.Percent, 0, 1)),

                // Field bonuses.
                Row(PowerIds.BoostBonus, sw, PowerGroup.FieldBonus, true, null,
                    "Boost", "Boost", "Un bonus de vitesse apparaît sur le terrain, pour tout le monde", "A speed bonus appears on the field, for everyone",
                    V(PowerIds.SpawnInterval, "Apparition", "Appears every", 10, 60, 5, TraitDefaults.BonusSpawnInterval, PowerUnit.Seconds, 0),
                    V(PowerIds.Duration, "Durée", "Duration", 2, 15, 1, TraitDefaults.BoostDuration, PowerUnit.Seconds, 0)),
                Row(PowerIds.ShieldBonus, sw, PowerGroup.FieldBonus, true, null,
                    "Bouclier", "Shield", "Un bonus bouclier apparaît sur le terrain, pour tout le monde : invincible un moment",
                    "A shield bonus appears on the field, for everyone: invincible for a moment",
                    V(PowerIds.SpawnInterval, "Apparition", "Appears every", 10, 60, 5, TraitDefaults.BonusSpawnInterval, PowerUnit.Seconds, 0),
                    V(PowerIds.Duration, "Durée", "Duration", 2, 15, 1, TraitDefaults.ShieldBonusDuration, PowerUnit.Seconds, 0)),
                // Rule v2.5 (docs/skills/SKILLS_CONTRACT.md section 9): no duration, the radius of the explosion instead.
                Row(PowerIds.BombBonus, sw, PowerGroup.FieldBonus, true, null,
                    "Bombe", "Bomb",
                    "Une bombe apparaît sur le terrain, pour tout le monde : celui qui la ramasse élimine les rivaux dans le cercle et prend le terrain",
                    "A bomb appears on the field, for everyone: whoever picks it up eliminates the rivals in the circle and takes the land",
                    V(PowerIds.SpawnInterval, "Apparition", "Appears every", 10, 60, 5, TraitDefaults.BonusSpawnInterval, PowerUnit.Seconds, 0),
                    V(PowerIds.Radius, "Rayon", "Radius", 2, 8, 0.5, TraitDefaults.BombRadius, PowerUnit.Distance, 1)),

                // Lasso.
                Row(PowerIds.SelfCross, PowerKind.Switch, PowerGroup.Lasso, true, null,
                    "Croisement libre", "Safe self-crossing", "Recroise ton fil sans être éliminé", "Cross your own trail without being eliminated"),
                Row(PowerIds.Lasso, PowerKind.Switch, PowerGroup.Lasso, true, null,
                    "Lasso", "Lasso", "À chaque sortie de ton terrain, recroise ton fil pour enfermer une poche",
                    "Each time you leave your land, cross your own trail to lock a pocket"),

                // Base rules.
                Row(PowerIds.SparkSpeed, PowerKind.ValueOnly, PowerGroup.BaseRule, false, null,
                    "Vitesse de l’étincelle", "Spark speed", "La vitesse de l’étincelle qui poursuit un fil coupé", "How fast the spark chases a cut trail",
                    V(PowerIds.Factor, "Facteur", "Factor", 1.4, 3.0, 0.1, Tuning.SparkSpeedFactor, PowerUnit.Factor, 1)),
                Row(PowerIds.BorderRide, sw, PowerGroup.BaseRule, true, null,
                    "Glisse sur le bord", "Border ride", "Longer le bord de l’arène te fait accélérer", "Running along the arena edge speeds you up",
                    V(PowerIds.Factor, "Vitesse", "Speed", 1.5, 5.0, 0.5, 3.0, PowerUnit.Factor, 1),
                    V(PowerIds.Delay, "Délai", "Delay", 0.5, 3.0, 0.5, 1.0, PowerUnit.Seconds, 1)),
                ChoiceRow(PowerIds.SeveredDomain, PowerGroup.BaseRule, "Terrain coupé", "Severed territory",
                    "Ce que devient un morceau de terrain coupé du reste", "What becomes of a piece of land cut off from the rest",
                    0, new[] { 0.0, 1.0, 2.0 },
                    new[] { "Neutre", "Au preneur", "Aucun effet" }, new[] { "Neutral", "Capturer", "Off" }),
                Row(PowerIds.BridgeBand, PowerKind.ValueOnly, PowerGroup.BaseRule, false, null,
                    "Largeur du pont", "Bridge width", "La largeur de la bande qui relie un terrain hérité ou coupé", "Width of the band that joins inherited or cut land",
                    V(PowerIds.HalfWidth, "Demi-largeur", "Half width", 0.2, 1.0, 0.05, TraitDefaults.KillInheritanceBandHalfWidth, PowerUnit.Distance, 2)),
                Row(PowerIds.ConquestGoal, sw, PowerGroup.BaseRule, true, null,
                    "Objectif de conquête", "Conquest goal", "La manche s’arrête quand quelqu’un conquiert ce territoire", "The round ends when someone conquers this much land",
                    V(PowerIds.Share, "Part", "Share", 0.2, 1.0, 0.05, Conquest.DefaultShare, PowerUnit.Percent, 0)),

                // Round and bots.
                ChoiceRow(PowerIds.RoundDuration, PowerGroup.Round, "Durée de manche", "Round time",
                    "La limite de temps d’une manche", "The time limit of a round",
                    2, new[] { 300.0, 600.0, 900.0 },
                    new[] { "5 min", "10 min", "15 min" }, new[] { "5 min", "10 min", "15 min" }),
                ChoiceRow(PowerIds.CountryScale, PowerGroup.Round, "Taille des pays", "Country size",
                    "La surface des pays par rapport à l’écran", "The area of the countries compared with the screen",
                    1, new[] { 1.0, 2.0, 3.0, 5.0 },
                    new[] { "×1", "×2", "×3", "×5" }, new[] { "×1", "×2", "×3", "×5" }),
                Row(PowerIds.BotDifficulty, PowerKind.ValueOnly, PowerGroup.Bots, false, null,
                    "Difficulté des bots", "Bot difficulty", "Plus c’est haut, plus les bots sont forts", "The higher it is, the stronger the bots",
                    V(PowerIds.Percent, "Difficulté", "Difficulty", 0, 100, 5, 20, PowerUnit.PercentPoints, 0)),
            };
            return rows.ToArray();
        }

        private static PowerPreset[] BuildPresets()
        {
            return new[]
            {
                new PowerPreset("Classic", Tuning.SparkSpeedFactor),
                new PowerPreset("Liquid", Tuning.SparkSpeedFactor, PowerIds.Inertia, PowerIds.Coalescence, PowerIds.ShieldBonus),
                new PowerPreset("Fire", 2.1, PowerIds.Propagation, PowerIds.KillInheritance, PowerIds.BombBonus),
                new PowerPreset("Electric", 1.5, PowerIds.Conduction, PowerIds.ArcReach, PowerIds.BoostBonus),
            };
        }
    }
}
