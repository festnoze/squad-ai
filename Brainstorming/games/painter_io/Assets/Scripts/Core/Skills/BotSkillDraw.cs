// Which skills a bot has in a round (designer rule 2026-12-01, docs/skills/SKILLS_CONTRACT.md): every opponent buys in
// the same tree as the human, with a budget of 60 to 100 percent of the credits the human has EARNED so far, in a
// direction of its own (a favourite branch), so different opponents show different skills. Deterministic: the same
// round seed, player index and credits always give the same nodes.
// Real rounds (bot difficulty rework, docs/BOT_AI_V2.md section 16): the share of the budget follows the bot difficulty
// (the overloads that take a difficulty: 25 to 45 percent at 0, 80 to 100 percent at 1); the overloads without a
// difficulty keep the 60 to 100 percent draw and are what the attract match plays.
using System.Collections.Generic;

namespace PainterIO.Core
{
    public static class BotSkillDraw
    {
        /// <summary>A bot's budget is the human's earned credits times a factor drawn in [MinBudgetShare, MaxBudgetShare).</summary>
        public const double MinBudgetShare = 0.6;
        public const double MaxBudgetShare = 1.0;

        /// <summary>Weight of a purchasable node of the bot's favourite branch (the other branches weigh 1).</summary>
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
        /// The draw weight of a node for a bot of that favourite branch: FavouriteWeight in its favourite branch, else 1.
        /// The Consolidation branch (Coalescence alone, the first node of the Expansion branch until 2026-12-03) and the
        /// Tactics branch (self-crossing, lasso, bridge, severed capture: the two short Expansion lines until rule v2.8)
        /// count as Expansion, so a bot keeps liking the nodes it liked before they moved. The Spark (Expansion) and the
        /// Away speed (Mobility) follow their own branch. No node has a weight of its own: the human and the bots buy in
        /// the same tree by the same rules (a bot without the spark dies at the first cut of its trail, like the human).
        /// </summary>
        public static double Weight(SkillNode node, SkillBranch favourite)
        {
            SkillBranch family = node.Branch == SkillBranch.Consolidation || node.Branch == SkillBranch.Tactics ? SkillBranch.Expansion : node.Branch;
            return family == favourite ? FavouriteWeight : 1.0;
        }

        /// <summary>
        /// The node ids a bot owns: it spends its budget one node at a time among the nodes it can buy (prerequisites
        /// owned, cost within what is left, SkillNode.BotUsable), a node of its favourite branch FavouriteWeight times
        /// more likely, until nothing more is affordable. humanCreditsEarned &lt;= 0 gives no node.
        /// </summary>
        public static List<string> Draw(ulong roundSeed, int playerIndex, int humanCreditsEarned)
        {
            var owned = new List<string>();
            if (humanCreditsEarned <= 0) return owned;
            var rng = new Rng(Mix(roundSeed, playerIndex));
            var favourite = (SkillBranch)rng.NextInt(4);
            int budget = (int)(humanCreditsEarned * rng.Range(MinBudgetShare, MaxBudgetShare));
            IReadOnlyList<SkillNode> nodes = SkillTree.Nodes;
            var candidates = new List<SkillNode>();
            while (true)
            {
                candidates.Clear();
                double total = 0.0;
                for (int k = 0; k < nodes.Count; k++)
                {
                    SkillNode n = nodes[k];
                    if (!n.BotUsable || SkillTree.IsShared(n.Skill) || n.Cost > budget || owned.Contains(n.Id)
                        || !PrerequisitesMet(n, owned)) continue;
                    candidates.Add(n);
                    total += Weight(n, favourite);
                }
                if (candidates.Count == 0) break;
                double pick = rng.NextDouble() * total;
                SkillNode chosen = candidates[candidates.Count - 1];
                for (int k = 0; k < candidates.Count; k++)
                {
                    pick -= Weight(candidates[k], favourite);
                    if (pick < 0.0)
                    {
                        chosen = candidates[k];
                        break;
                    }
                }
                owned.Add(chosen.Id);
                budget -= chosen.Cost;
            }
            return owned;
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
        /// The order in which that bot buys: every node a bot can ever own (SkillNode.BotUsable, never a shared node), one
        /// at a time among those whose prerequisites are bought, a node of its favourite branch FavouriteWeight times more
        /// likely. It depends on the round seed and the player index only, not on the budget.
        /// </summary>
        public static List<string> PurchaseOrder(ulong roundSeed, int playerIndex)
        {
            var rng = new Rng(Mix(roundSeed, playerIndex));
            var favourite = (SkillBranch)rng.NextInt(4);
            rng.NextDouble();   // the budget share draw (BudgetShare)
            var order = new List<string>();
            IReadOnlyList<SkillNode> nodes = SkillTree.Nodes;
            var candidates = new List<SkillNode>();
            while (true)
            {
                candidates.Clear();
                double total = 0.0;
                for (int k = 0; k < nodes.Count; k++)
                {
                    SkillNode n = nodes[k];
                    if (!n.BotUsable || SkillTree.IsShared(n.Skill) || order.Contains(n.Id) || !PrerequisitesMet(n, order)) continue;
                    candidates.Add(n);
                    total += Weight(n, favourite);
                }
                if (candidates.Count == 0) break;
                double pick = rng.NextDouble() * total;
                SkillNode chosen = candidates[candidates.Count - 1];
                for (int k = 0; k < candidates.Count; k++)
                {
                    pick -= Weight(candidates[k], favourite);
                    if (pick < 0.0)
                    {
                        chosen = candidates[k];
                        break;
                    }
                }
                order.Add(chosen.Id);
            }
            return order;
        }

        /// <summary>
        /// The node ids that bot owns in a real round at that difficulty: it follows its PurchaseOrder with the budget
        /// Budget(...) and stops at the first node it cannot afford (what is left is not spent). Because the order does
        /// not depend on the budget, a larger budget always gives a SUPERSET: with the same seed, index and credits, a
        /// higher difficulty never takes a skill away from a bot. The rules of the plain draw hold: never a shared node
        /// (Boost, Shield), a shared prerequisite counts as met, never more than the budget base.
        /// </summary>
        public static List<string> Draw(ulong roundSeed, int playerIndex, int botCredits, double difficulty)
        {
            var owned = new List<string>();
            int budget = Budget(roundSeed, playerIndex, botCredits, difficulty);
            if (budget <= 0) return owned;
            List<string> order = PurchaseOrder(roundSeed, playerIndex);
            for (int k = 0; k < order.Count; k++)
            {
                int cost = SkillTree.Find(order[k]).Cost;
                if (cost > budget) break;
                owned.Add(order[k]);
                budget -= cost;
            }
            return owned;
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
        /// A bot's prerequisites: as SkillTree.PrerequisitesMet, but a prerequisite that is a SHARED node (a field bonus,
        /// which a bot never buys) counts as met, so the nodes behind it (KillShield behind the Shield bonus) stay
        /// reachable for a bot.
        /// </summary>
        private static bool PrerequisitesMet(SkillNode node, List<string> owned)
        {
            for (int k = 0; k < node.Requires.Count; k++)
            {
                SkillNode required = SkillTree.Find(node.Requires[k]);
                if (required != null && SkillTree.IsShared(required.Skill)) continue;
                if (!owned.Contains(node.Requires[k])) return false;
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
