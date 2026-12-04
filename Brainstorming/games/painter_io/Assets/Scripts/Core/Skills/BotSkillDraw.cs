// Which skills a bot has in a round (designer rule 2026-12-01, docs/skills/SKILLS_CONTRACT.md): every opponent buys in
// the same tree as the human, with a budget of 60 to 100 percent of the credits the human has EARNED so far, in a
// direction of its own (a favourite branch), so different opponents show different skills. Deterministic: the same
// round seed, player index and credits always give the same levels.
// Real rounds (bot difficulty rework, docs/BOT_AI_V2.md section 16): the share of the budget follows the bot difficulty
// (the overloads that take a difficulty: 25 to 45 percent at 0, 80 to 100 percent at 1); the overloads without a
// difficulty keep the 60 to 100 percent draw and are what the attract match plays.
// Rule v2.13 (evolving skills, docs/skills/EVOLVING_SKILLS.md section 6): a bot buys ONE PURCHASE at a time, a unique node
// it does not own or the next level of an evolving node under its safety stop, and its result is a level per node id.
// Since 2026-12-04 most evolving nodes have no stop (SkillTree.NoStop): every loop here is bounded by the budget, never by
// the stops (PurchaseOrder ends where its credits end).
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    public static class BotSkillDraw
    {
        /// <summary>A bot's budget is the human's earned credits times a factor drawn in [MinBudgetShare, MaxBudgetShare).</summary>
        public const double MinBudgetShare = 0.6;
        public const double MaxBudgetShare = 1.0;

        /// <summary>Weight of a purchase of the bot's favourite branch (the other branches weigh 1).</summary>
        public const double FavouriteWeight = 4.0;

        /// <summary>
        /// The favourite branch of that bot in that round (same draw as Draw): one of the four corner branches (the draw
        /// stream is unchanged since the Consolidation and Tactics branches were added; their nodes count as Expansion,
        /// see Weight).
        /// </summary>
        public static SkillBranch FavouriteBranch(ulong roundSeed, int playerIndex)
        {
            return (SkillBranch)new Rng(Mix(roundSeed, playerIndex)).NextInt(4);
        }

        /// <summary>
        /// The draw weight of a purchase of that node for a bot of that favourite branch: FavouriteWeight in its favourite
        /// branch, else 1 (the same for every level of an evolving node). The Consolidation branch (Coalescence alone, the
        /// first node of the Expansion branch until 2026-12-03) and the Tactics branch (self-crossing, lasso, bridge,
        /// severed capture: the two short Expansion lines until rule v2.8) count as Expansion, so a bot keeps liking the
        /// nodes it liked before they moved. The Spark (Expansion) and the Away speed (Mobility) follow their own branch.
        /// No node has a weight of its own: the human and the bots buy in the same tree by the same rules (a bot without
        /// the spark dies at the first cut of its trail, like the human).
        /// </summary>
        public static double Weight(SkillNode node, SkillBranch favourite)
        {
            SkillBranch family = node.Branch == SkillBranch.Consolidation || node.Branch == SkillBranch.Tactics ? SkillBranch.Expansion : node.Branch;
            return family == favourite ? FavouriteWeight : 1.0;
        }

        /// <summary>True when a bot may ever buy that node: SkillNode.BotUsable and never a shared node (a field bonus).</summary>
        public static bool BotMayBuy(SkillNode node)
        {
            return node != null && node.BotUsable && !SkillTree.IsShared(node.Skill);
        }

        /// <summary>
        /// The levels a bot owns: it spends its budget one purchase at a time among what it can buy (BotMayBuy, the
        /// prerequisites met, under the node's safety stop, the cost of one level within what is left), a purchase of its
        /// favourite branch FavouriteWeight times more likely, until nothing more is affordable. humanCreditsEarned &lt;= 0
        /// gives no level.
        /// </summary>
        public static Dictionary<string, int> Draw(ulong roundSeed, int playerIndex, int humanCreditsEarned)
        {
            var levels = new Dictionary<string, int>(StringComparer.Ordinal);
            if (humanCreditsEarned <= 0) return levels;
            var rng = new Rng(Mix(roundSeed, playerIndex));
            var favourite = (SkillBranch)rng.NextInt(4);
            int budget = (int)(humanCreditsEarned * rng.Range(MinBudgetShare, MaxBudgetShare));
            var candidates = new List<SkillNode>();
            while (true)
            {
                SkillNode chosen = Pick(rng, favourite, levels, budget, candidates);
                if (chosen == null) break;
                levels[chosen.Id] = SkillTree.LevelOf(chosen, levels) + 1;
                budget -= chosen.Cost;
            }
            return levels;
        }

        /// <summary>The skills of that bot in that round: SkillTree.Resolve(Draw(...)).</summary>
        public static PlayerSkills Skills(ulong roundSeed, int playerIndex, int humanCreditsEarned)
        {
            return SkillTree.Resolve(Draw(roundSeed, playerIndex, humanCreditsEarned));
        }

        /// <summary>
        /// The skills of that bot in a round of the game: its own draw (never a shared node) with the budget base
        /// 'botCredits' (the human's earned credits minus what the human spent on the shared skills,
        /// SkillTree.SharedCostOf), plus the human's field bonus values ('human' may be null: no bonus).
        /// </summary>
        public static PlayerSkills Skills(ulong roundSeed, int playerIndex, int botCredits, PlayerSkills human)
        {
            PlayerSkills s = SkillTree.Resolve(Draw(roundSeed, playerIndex, botCredits));
            SkillTree.CopyShared(human, s);
            return s;
        }

        // ------------------------------------------------------------------------------------------------------------
        // The draw of a real round: the budget follows the bot difficulty (docs/BOT_AI_V2.md section 16).

        /// <summary>
        /// The share of the budget base that bot gets at that difficulty: a point of [AiDifficulty.SkillShareMin(d),
        /// AiDifficulty.SkillShareMax(d)] picked by the bot's own draw u in [0, 1) (same round seed and index, same u, so
        /// the bots of a round still differ). Both bounds grow with the difficulty (0.25 to 0.45 at 0, 0.80 to 1.00 at 1),
        /// so the share of one bot never goes down when the difficulty goes up, and it never exceeds 1: a bot never owns
        /// more than the human could.
        /// </summary>
        public static double BudgetShare(ulong roundSeed, int playerIndex, double difficulty)
        {
            var rng = new Rng(Mix(roundSeed, playerIndex));
            rng.NextInt(4);   // the favourite branch comes first in the stream (FavouriteBranch)
            double u = rng.NextDouble();
            double lo = AiDifficulty.SkillShareMin(difficulty), hi = AiDifficulty.SkillShareMax(difficulty);
            return lo + (hi - lo) * u;
        }

        /// <summary>The credits that bot may spend at that difficulty: (int)(botCredits x BudgetShare), 0 for no credits.</summary>
        public static int Budget(ulong roundSeed, int playerIndex, int botCredits, double difficulty)
        {
            if (botCredits <= 0) return 0;
            return (int)(botCredits * BudgetShare(roundSeed, playerIndex, difficulty));
        }

        /// <summary>
        /// The credits the PurchaseOrder overload without credits covers: what a campaign can give at most (138 credits for
        /// the 46 first wins, 46 bonus credits), above every bot budget (SkillProgress.BotCredits counts the first wins
        /// only, so at most 138).
        /// </summary>
        public const int PurchaseOrderCredits = 184;

        /// <summary>The order of that bot for every budget a campaign can give: PurchaseOrder(roundSeed, playerIndex, PurchaseOrderCredits).</summary>
        public static List<string> PurchaseOrder(ulong roundSeed, int playerIndex) => PurchaseOrder(roundSeed, playerIndex, PurchaseOrderCredits);

        /// <summary>
        /// The order in which that bot buys, one entry per purchase (a unique node once, an evolving node once per level:
        /// its id repeats), each drawn among the purchases whose prerequisites are bought (BotMayBuy, under the node's
        /// stop), a purchase of its favourite branch FavouriteWeight times more likely. The draws depend on the round seed
        /// and the player index only, never on 'credits': 'credits' only says where the list ends, at the first purchase
        /// that would take the total cost above it (or when every node a bot may buy is at its stop). So the order for
        /// fewer credits is always a prefix of the order for more, and the list is bounded by what the credits can buy
        /// (credits / 2 entries at most, the cheapest node costs 2), whatever the stops (since 2026-12-04 most evolving
        /// nodes have SkillTree.NoStop, so the order of every purchase a bot could ever make would hold thousands).
        /// Up to the first purchase that passes a stop of before 2026-12-04, the order is the one of before.
        /// </summary>
        public static List<string> PurchaseOrder(ulong roundSeed, int playerIndex, int credits)
        {
            var rng = new Rng(Mix(roundSeed, playerIndex));
            var favourite = (SkillBranch)rng.NextInt(4);
            rng.NextDouble();   // the budget share draw (BudgetShare)
            var order = new List<string>();
            var levels = new Dictionary<string, int>(StringComparer.Ordinal);
            var candidates = new List<SkillNode>();
            int left = Math.Max(0, credits);
            while (true)
            {
                SkillNode chosen = Pick(rng, favourite, levels, int.MaxValue, candidates);
                if (chosen == null || chosen.Cost > left) break;
                levels[chosen.Id] = SkillTree.LevelOf(chosen, levels) + 1;
                order.Add(chosen.Id);
                left -= chosen.Cost;
            }
            return order;
        }

        /// <summary>
        /// The levels that bot owns in a real round at that difficulty: it follows its PurchaseOrder with the budget
        /// Budget(...) and stops at the first purchase it cannot afford (what is left is not spent). Because the order does
        /// not depend on the budget, a larger budget never gives a lower level of any node: with the same seed, index and
        /// credits, a higher difficulty never takes a skill away from a bot. The rules of the plain draw hold: never a
        /// shared node, a shared prerequisite counts as met, never a level above a safety stop, never more than the budget.
        /// </summary>
        public static Dictionary<string, int> Draw(ulong roundSeed, int playerIndex, int botCredits, double difficulty)
        {
            var levels = new Dictionary<string, int>(StringComparer.Ordinal);
            int budget = Budget(roundSeed, playerIndex, botCredits, difficulty);
            if (budget <= 0) return levels;
            List<string> order = PurchaseOrder(roundSeed, playerIndex, budget);
            for (int k = 0; k < order.Count; k++)
            {
                SkillNode node = SkillTree.Find(order[k]);
                if (node.Cost > budget) break;
                levels.TryGetValue(node.Id, out int level);
                levels[node.Id] = level + 1;
                budget -= node.Cost;
            }
            return levels;
        }

        /// <summary>
        /// The skills of that bot in a real round at that bot difficulty (0..1): Draw(roundSeed, playerIndex, botCredits,
        /// difficulty) plus the human's field bonus values ('human' may be null: no bonus). The attract match keeps the
        /// overload without a difficulty.
        /// </summary>
        public static PlayerSkills Skills(ulong roundSeed, int playerIndex, int botCredits, PlayerSkills human, double difficulty)
        {
            PlayerSkills s = SkillTree.Resolve(Draw(roundSeed, playerIndex, botCredits, difficulty));
            SkillTree.CopyShared(human, s);
            return s;
        }

        /// <summary>
        /// One weighted purchase among the nodes the bot can buy now (BotMayBuy, prerequisites met, under the safety stop,
        /// Cost &lt;= budget), in table order; null when there is none. Draws one number from rng when there is one.
        /// </summary>
        private static SkillNode Pick(Rng rng, SkillBranch favourite, Dictionary<string, int> levels, int budget, List<SkillNode> candidates)
        {
            IReadOnlyList<SkillNode> nodes = SkillTree.Nodes;
            candidates.Clear();
            double total = 0.0;
            for (int k = 0; k < nodes.Count; k++)
            {
                SkillNode n = nodes[k];
                if (!BotMayBuy(n) || n.Cost > budget || SkillTree.LevelOf(n, levels) >= n.MaxLevel || !PrerequisitesMet(n, levels)) continue;
                candidates.Add(n);
                total += Weight(n, favourite);
            }
            if (candidates.Count == 0) return null;
            double pick = rng.NextDouble() * total;
            for (int k = 0; k < candidates.Count; k++)
            {
                pick -= Weight(candidates[k], favourite);
                if (pick < 0.0) return candidates[k];
            }
            return candidates[candidates.Count - 1];
        }

        /// <summary>
        /// A bot's prerequisites: as SkillTree.PrerequisitesMet (level 1 or more), but a prerequisite that is a SHARED node
        /// (a field bonus, which a bot never buys) counts as met, so the nodes behind it stay reachable for a bot.
        /// </summary>
        private static bool PrerequisitesMet(SkillNode node, Dictionary<string, int> levels)
        {
            for (int k = 0; k < node.Requires.Count; k++)
            {
                SkillNode required = SkillTree.Find(node.Requires[k]);
                if (required != null && SkillTree.IsShared(required.Skill)) continue;
                if (SkillTree.LevelOf(required, levels) < 1) return false;
            }
            return true;
        }

        private static ulong Mix(ulong roundSeed, int playerIndex)
        {
            unchecked
            {
                return roundSeed * 6364136223846793005UL + (ulong)(playerIndex + 1) * 1442695040888963407UL + 0x51C17UL;
            }
        }
    }
}
