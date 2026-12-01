using System;

namespace PainterIO.Runtime
{
    public readonly struct ConquestPowerReward
    {
        public readonly string PowerId;
        public readonly int Parameter;
        public readonly double Value;
        internal readonly double SecondValue;

        public bool IsUnlock => Parameter < 0;

        internal ConquestPowerReward(string id, int parameter, double value, double secondValue = double.NaN)
        {
            PowerId = id;
            Parameter = parameter;
            Value = value;
            SecondValue = secondValue;
        }

        public string DisplayName()
        {
            PowerDef power = PowerSettings.Get(PowerId);
            string name = Strings.Get(power.NameKey);
            if (IsUnlock) return name;
            PowerValue value = power.Values[Parameter];
            return $"{name} · {Strings.Get(value.LabelKey)} {PowerSettings.FormatValue(value, Value)}";
        }
    }

    /// <summary>Rewards are indexed by first conquests, so a player's route through Europe cannot skip a tier.</summary>
    public static class CampaignPowers
    {
        private static readonly ConquestPowerReward[] Rewards =
        {
            // 1–5: learn movement and tidy territory, then open a new way to capture.
            Unlock(PowerIds.Conduction, 1.15), Unlock(PowerIds.Coalescence, 1), Unlock(PowerIds.BoostBonus, 40, 3),
            Upgrade(PowerIds.Conduction, 1.20), Unlock(PowerIds.Lasso),
            // 6–10: short, situational effects before a defensive pickup.
            Upgrade(PowerIds.Coalescence, 1.5), Unlock(PowerIds.ScorchedEarth, 5), Unlock(PowerIds.ArcReach, 1.1),
            Upgrade(PowerIds.BoostBonus, 35), Unlock(PowerIds.ShieldBonus, 40, 3),
            // 11–15: modest tuning around the first passive growth power.
            Upgrade(PowerIds.Conduction, 1.25), Upgrade(PowerIds.Coalescence, 2), Unlock(PowerIds.Propagation, 8, 1),
            Upgrade(PowerIds.ScorchedEarth, 10), Upgrade(PowerIds.ArcReach, 1.2),
            // 16–20: improve pickups and growth, then introduce inheritance at a limited share.
            Upgrade(PowerIds.ShieldBonus, 4, parameter: 1), Upgrade(PowerIds.Propagation, 6),
            Upgrade(PowerIds.BoostBonus, 4, parameter: 1), Unlock(PowerIds.KillInheritance, 0.20),
            Upgrade(PowerIds.ScorchedEarth, 15),
            // 21–25: alternating mobility, territory and defense, with two rings at 24.
            Upgrade(PowerIds.Conduction, 1.30), Upgrade(PowerIds.Coalescence, 3), Upgrade(PowerIds.ShieldBonus, 30),
            Upgrade(PowerIds.Propagation, 2, parameter: 1), Upgrade(PowerIds.ArcReach, 1.3),
            // 26–30: meaningful boosts to inheritance and growth with smaller upgrades in between.
            Upgrade(PowerIds.BoostBonus, 30), Upgrade(PowerIds.KillInheritance, 0.40), Upgrade(PowerIds.ScorchedEarth, 20),
            Upgrade(PowerIds.Conduction, 1.35), Upgrade(PowerIds.Propagation, 5),
            // 31–46: finish the map with steady upgrades to the existing toolkit.
            Upgrade(PowerIds.BoostBonus, 5, parameter: 1), Upgrade(PowerIds.ArcReach, 1.4), Upgrade(PowerIds.Coalescence, 4),
            Upgrade(PowerIds.Conduction, 1.40), Upgrade(PowerIds.KillInheritance, 0.50), Upgrade(PowerIds.ScorchedEarth, 25),
            Upgrade(PowerIds.ShieldBonus, 5, parameter: 1), Upgrade(PowerIds.Propagation, 4), Upgrade(PowerIds.BoostBonus, 25),
            Upgrade(PowerIds.Conduction, 1.45), Upgrade(PowerIds.ArcReach, 1.5), Upgrade(PowerIds.Coalescence, 5),
            Upgrade(PowerIds.ScorchedEarth, 30), Upgrade(PowerIds.ShieldBonus, 25), Upgrade(PowerIds.Conduction, 1.50),
            Upgrade(PowerIds.KillInheritance, 0.60),
        };

        private static ConquestPowerReward Unlock(string power, double first = double.NaN, double second = double.NaN) =>
            new ConquestPowerReward(power, -1, first, second);

        private static ConquestPowerReward Upgrade(string power, double value, int parameter = 0) =>
            new ConquestPowerReward(power, parameter, value);

        public static ConquestPowerReward? AtConquest(int number) =>
            number > 0 && number <= Rewards.Length ? Rewards[number-1] : (ConquestPowerReward?)null;

        public static int UnlockAt(string id)
        {
            for (int i = 0; i < Rewards.Length; i++)
                if (Rewards[i].PowerId == id && Rewards[i].IsUnlock) return i + 1;
            return 0;
        }

        public static bool IsUnlocked(string id, int wins) => UnlockAt(id) <= wins;

        public static bool IsOn(string id, int wins) => IsUnlocked(id, wins) && PowerSettings.IsOn(id);

        /// <summary>The range starts at the unlock value. The earned end follows every conquest.</summary>
        public static (double min, double max, double earned) Range(string id, PowerValue value, int wins)
        {
            int unlock = UnlockAt(id);
            if (unlock == 0) return (value.Min, value.Max, value.Default);

            PowerDef power = PowerSettings.Get(id);
            int parameter = power.Values[0] == value ? 0 : 1;
            ConquestPowerReward first = Rewards[unlock-1];
            double start = value.Snap(parameter == 0 ? first.Value : first.SecondValue);
            double earned = start;
            for (int i = unlock; i < Math.Min(wins, Rewards.Length); i++)
                if (Rewards[i].PowerId == id && Rewards[i].Parameter == parameter) earned = Rewards[i].Value;
            return (Math.Min(start, earned), Math.Max(start, earned), earned);
        }

        public static double GetValue(string id, PowerValue value, int wins)
        {
            if (UnlockAt(id) == 0) return PowerSettings.GetValue(id, value.Id);
            var (min, max, earned) = Range(id, value, wins);
            int steps = SaveData.GetPowerInt(OffsetKey(id, value), 0, 0, value.StepCount);
            double direction = earned == min ? 1 : -1;
            return value.Snap(Math.Max(min, Math.Min(max, earned + direction * steps * value.Step)));
        }

        public static void SetValue(string id, PowerValue value, int wins, double setting)
        {
            if (UnlockAt(id) == 0)
            {
                PowerSettings.SetValue(id, value.Id, setting);
                return;
            }
            if (!IsUnlocked(id, wins)) return;
            var (min, max, earned) = Range(id, value, wins);
            double chosen = Math.Max(min, Math.Min(max, value.Snap(setting)));
            int steps = (int)Math.Round(Math.Abs(earned - chosen) / value.Step);
            SaveData.SetPowerInt(OffsetKey(id, value), 0, 0, value.StepCount, steps);
        }

        internal static void ResetValues()
        {
            foreach (PowerDef power in PowerSettings.All)
            {
                if (UnlockAt(power.Id) == 0) continue;
                foreach (PowerValue value in power.Values)
                    SaveData.SetPowerInt(OffsetKey(power.Id, value), 0, 0, value.StepCount, 0);
            }
        }

        private static string OffsetKey(string id, PowerValue value) => "Campaign." + id + "." + value.Id;
    }
}
