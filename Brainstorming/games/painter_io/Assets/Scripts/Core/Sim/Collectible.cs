// Bonus level (rule v2.6, docs/BONUS_LEVEL_PLAN.md sections 3b and 8; rule v2.7, section 9): items laid on the field at the
// start of a round and picked up by the heads (CollectibleField). A round without collectibles never creates any of these.
namespace PainterIO.Core
{
    /// <summary>
    /// The kinds of collectible items. Values are stable (saved, hashed, sent as SimEvent.Other). Rule v2.7: the bonus level
    /// lays only Credit items (coins, CollectibleLayout.CoinField); Boost and Shield stay valid kinds of the Core.
    /// </summary>
    public enum CollectibleKind
    {
        /// <summary>A coin ("piece") of the bonus level wallet (rule v2.7; a skill credit coin in v2.6).</summary>
        Credit = 0,
        /// <summary>A Boost pickup (laid by no v2.7 level).</summary>
        Boost = 1,
        /// <summary>A Shield pickup (laid by no v2.7 level).</summary>
        Shield = 2,
    }

    /// <summary>One item to lay on the field at the start of a round (SimSetup.Collectibles).</summary>
    public struct CollectibleSpec
    {
        public CollectibleKind Kind;

        /// <summary>Centre of the item (u).</summary>
        public Vec2d Pos;

        public CollectibleSpec(CollectibleKind kind, Vec2d pos)
        {
            Kind = kind;
            Pos = pos;
        }

        public override string ToString() => Kind + "@" + Pos;
    }

    /// <summary>
    /// A collectible item of the round (Simulation.Collectibles, SimView.Collectibles): built from SimSetup.Collectibles[Index],
    /// it lies on the field until a living head touches it (CollectiblePicked), then stays in the list with Taken set. Items
    /// never respawn and never expire. Read only outside the Core.
    /// </summary>
    public sealed class Collectible
    {
        internal Collectible(int index, CollectibleSpec spec)
        {
            Index = index;
            Kind = spec.Kind;
            Pos = spec.Pos;
            TakenAt = double.NaN;
            TakenBy = -1;
        }

        /// <summary>Position of the item in SimSetup.Collectibles (and in Simulation.Collectibles); SimEvent.Value of its pickup.</summary>
        public int Index { get; }

        public CollectibleKind Kind { get; }

        /// <summary>Centre of the item (u).</summary>
        public Vec2d Pos { get; }

        /// <summary>True once a head picked the item up.</summary>
        public bool Taken { get; private set; }

        /// <summary>Sim time of the pickup (the analytic contact instant); NaN while the item lies on the field.</summary>
        public double TakenAt { get; private set; }

        /// <summary>Index of the player that picked the item up; -1 while the item lies on the field.</summary>
        public int TakenBy { get; private set; }

        internal void Take(double time, int player)
        {
            Taken = true;
            TakenAt = time;
            TakenBy = player;
        }

        public override string ToString() => "Collectible " + Index + " " + Kind + "@" + Pos + (Taken ? " taken by " + TakenBy : "");
    }
}
