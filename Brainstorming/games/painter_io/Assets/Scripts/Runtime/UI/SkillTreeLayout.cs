// Skill tree screen (docs/skills/SKILLS_CONTRACT.md section 7): where each node sits. Pure geometry, no Unity object:
// the positions are COMPUTED from the tree structure (branch, prerequisites) and from the rectangle available, never from
// fixed pixel positions, so the same code lays the tree out on a 9:16 phone, a 9:21 phone, a tablet or a landscape window.
//
// The core emblem sits in the middle (lower than the middle on portrait screens when the two upper branches are deeper
// than the two lower ones; a size that does not fit is retried with the core a little higher or lower). Four branches
// grow toward one corner each: Mobility up left, Expansion up right, Clash down left, Protection down right. Two short
// side branches leave the core sideways and are placed first, their roots FirstRing from the core: Consolidation
// (2026-12-03) straight to the RIGHT, Tactics (rule v2.8, two lines of two nodes) to the LEFT, centred LeftDrop below the
// horizontal line. The core moves toward the side with fewer nodes (CoreShift: since rule v2.8 the left holds 26 nodes,
// the right 15) and the corner branches are laid out clear of the side branches.
//
// Inside a corner branch the nodes form tidy trees side by side: a node's parent is its first prerequisite of the same
// branch, its depth is its ring along the branch's direction and its lateral offset comes from the leaf order (a parent
// sits in the middle of its children; a root with several children may also stand over its first or last child; the
// deepest subtree takes the side where the quadrant is longest; a subtree linked to another branch faces it). Every
// direction of the quadrant, a sideways slide and every order of the roots are tried; each ROOT (a node without a
// prerequisite of its branch) takes the shortest stem the quadrant allows (the roots of a branch are not on one ring),
// the branch one ring spacing, and the choice with the shortest longest stem wins (designer request 2026-12-03: the
// upper branches start as close to the core as the lower ones); a choice where a root's connector runs through another
// node costs StemCrossCost (a tree as crowded as rule v2.8's may keep one: SkillTreeLayoutResult.StemCrossings). Every
// node stays inside its quadrant, away from the two middle lines, so two branches never overlap.
//
// A node of Beside (designer request 2026-12-03: the third Boost level) is not drawn one ring further out than its parent
// but next to it, toward the vertical middle line (to the RIGHT of its parent in the upper left branch): level with it
// when that spot is free, else turned up to BesideTurn degrees; the branch then needs one ring less.
//// Node sizes never shrink: when the rectangle is too small for the minimum spacing the CONTENT grows (same aspect); the
// screen then draws it smaller and lets the player pan and zoom (SkillTreeScreen.FitTree, SkillTreeGestures).
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    /// <summary>The result of SkillTreeLayout.Compute. Positions are measured from the content's bottom left corner, y up.</summary>
    public sealed class SkillTreeLayoutResult
    {
        /// <summary>Size of the laid out content: the rectangle asked for, or a larger one of the same aspect.</summary>
        public Vector2 ContentSize;

        /// <summary>Centre of the core emblem.</summary>
        public Vector2 Core;

        /// <summary>Centre of each node, by node id.</summary>
        public readonly Dictionary<string, Vector2> Positions = new Dictionary<string, Vector2>(StringComparer.Ordinal);

        /// <summary>
        /// Root connectors (from the core to a node without a prerequisite of its branch) whose straight line passes
        /// closer than SkillTreeLayout.StemClearance to another node (a tree that crowded may not avoid every one).
        /// </summary>
        public int StemCrossings;

        /// <summary>True when every node found its place (MinSpacing apart) in the rectangle asked for: nothing to grow.</summary>
        public bool Fits;
    }

    public static class SkillTreeLayout
    {
        /// <summary>Smallest distance between two node centres, and between two rings of a branch (reference units).</summary>
        public const float MinSpacing = 150f;
        /// <summary>Largest lateral distance between two neighbours of a ring, and the ring spacing wanted (roomy screens).</summary>
        public const float LateralMax = 190f;
        /// <summary>Smallest distance from the core centre to a node (the shortest stem).</summary>
        public const float FirstRing = 215f;
        /// <summary>Margin kept between a node centre and the content's edge (the node radius, its glow and its cost label).</summary>
        public const float EdgeMargin = 88f;
        /// <summary>
        /// Margin kept between a node centre and the two lines that separate its quadrant from its neighbours: half the
        /// minimum spacing, so two nodes of different branches can never be closer than MinSpacing.
        /// </summary>
        public const float AxisMargin = MinSpacing * 0.5f;
        /// <summary>Content growth per attempt when the tree does not fit.</summary>
        public const float Growth = 1.06f;
        public const int MaxPasses = 82;
        /// <summary>Limits of the core's vertical position (share of the height above it) and of its horizontal one (share of the width left of it).</summary>
        public const float CoreMinShare = 0.36f, CoreMaxShare = 0.66f;
        /// <summary>How far the core moves sideways per unit of node imbalance between the left and the right side (share of the width).</summary>
        public const float CoreShift = 0.55f;
        /// <summary>
        /// A root's connector (from the core's ring to the root) must keep this distance from every other node, else the
        /// layout costs StemCrossCost (a stem that runs through a node reads as a link to it).
        /// </summary>
        public const float StemClearance = 70f, StemCrossCost = 2000f;
        /// <summary>Directions a root may take inside its quadrant, in degrees from the horizontal line, and the step between two tries.</summary>
        public const float AngleMin = 10f, AngleMax = 80f, AngleStep = 5f;
        /// <summary>Cost of a root's direction per degree away from the corner diagonal, in units of stem length.</summary>
        public const float AngleCost = 2f;
        /// <summary>A corner branch may slide sideways by steps of ShiftStep lateral slots, up to MaxShift slots each way.</summary>
        public const float ShiftStep = 0.5f, MaxShift = 2f;
        /// <summary>Cost of a sideways slide per slot, and of each root order after the first, in units of stem length.</summary>
        public const float ShiftCost = 20f, OrderCost = 5f;
        /// <summary>
        /// A root with several children may stand over its first or its last child instead of their middle (its tree then
        /// fans out to one side, which shortens its stem): the cost of that choice, and how many roots of a branch may make it.
        /// </summary>
        public const float ForkCost = 15f;
        public const int MaxForks = 3;
        /// <summary>
        /// A size that does not fit with the core at its usual height is tried again with the core ShareStep higher or
        /// lower, up to ShareTries steps each way (within CoreMinShare and CoreMaxShare).
        /// </summary>
        public const float ShareStep = 0.02f;
        public const int ShareTries = 4;
        private const float Unfit = 1e6f;
        /// <summary>
        /// The left side branch (Tactics, rule v2.8) is centred this far BELOW the horizontal line through the core: the
        /// crowded upper left branch (Mobility, 14 nodes) then has room for its roots close to the core.
        /// </summary>
        public const float LeftDrop = MinSpacing * 0.75f;
        /// <summary>A Beside node turns at most this many degrees up from level with its anchor (else it keeps its ring place).</summary>
        public const float BesideTurn = 40f;
        /// <summary>Cost of a layout of a branch where a Beside node cannot stand beside its anchor, in units of stem length.</summary>
        public const float BesideCost = 400f;

        /// <summary>
        /// Nodes drawn next to their parent (level with it, toward the vertical middle line) instead of one ring further
        /// out: the third Boost level sits to the right of the second.
        /// </summary>
        public static readonly IReadOnlyList<string> Beside = new[] { "boost-duration-3" };

        private const int Quadrants = 4;
        /// <summary>The group indexes of the two side branches (straight to the right and to the left of the core).</summary>
        private const int SideRight = Quadrants, SideLeft = Quadrants + 1, Groups = Quadrants + 2;
        private const float Slack = 0.5f;
        private const float Rad = (float)(Math.PI / 180.0);

        /// <summary>
        /// The direction a branch grows toward: a corner (x -1 left or +1 right, y +1 up or -1 down), or (1, 0) and
        /// (-1, 0) for the side branches that leave the core to the right (Consolidation) and to the left (Tactics).
        /// </summary>
        public static Vector2 Direction(SkillBranch branch)
        {
            int q = Quadrant(branch);
            return q == SideRight ? new Vector2(1f, 0f) : q == SideLeft ? new Vector2(-1f, 0f) : QuadrantSign(q);
        }

        /// <summary>True for a branch that leaves the core sideways (to the right or to the left) instead of toward a corner.</summary>
        public static bool IsSideBranch(SkillBranch branch) => Quadrant(branch) >= Quadrants;

        private static int Quadrant(SkillBranch branch)
        {
            switch (branch)
            {
                case SkillBranch.Mobility: return 0;
                case SkillBranch.Expansion: return 1;
                case SkillBranch.Clash: return 2;
                case SkillBranch.Protection: return 3;
                case SkillBranch.Consolidation: return SideRight;
                case SkillBranch.Tactics: return SideLeft;
                default: return ((int)branch % Quadrants + Quadrants) % Quadrants;   // a future branch shares a corner
            }
        }

        /// <summary>
        /// +1 when quadrant b is the horizontal neighbour of a (same row, across the vertical line), -1 when it is the
        /// vertical neighbour (same column), 0 for the same or the opposite corner and for the side branch.
        /// </summary>
        private static int Pull(int a, int b)
        {
            if (a >= Quadrants || b >= Quadrants) return 0;
            Vector2 sa = QuadrantSign(a), sb = QuadrantSign(b);
            bool sameRow = sa.y == sb.y, sameColumn = sa.x == sb.x;
            if (sameRow && !sameColumn) return 1;
            if (sameColumn && !sameRow) return -1;
            return 0;
        }


        private static Vector2 QuadrantSign(int quadrant)
        {
            switch (quadrant)
            {
                case 0: return new Vector2(-1f, 1f);
                case 1: return new Vector2(1f, 1f);
                case 2: return new Vector2(-1f, -1f);
                default: return new Vector2(1f, -1f);
            }
        }

        /// <summary>
        /// Lays the nodes out for a rectangle of viewWidth x viewHeight reference units, growing the content until the
        /// tree fits in it. Never throws on odd data: an unknown prerequisite is ignored and a prerequisite cycle is cut.
        /// </summary>
        public static SkillTreeLayoutResult Compute(IReadOnlyList<SkillNode> nodes, float viewWidth, float viewHeight)
        {
            return Compute(nodes, viewWidth, viewHeight, MaxPasses);
        }

        /// <summary>
        /// As Compute, with at most maxPasses attempts: 2 tries the rectangle asked for only (normal, then tight spacing),
        /// so Fits tells whether the tree fits that rectangle without paying for the growth (SkillTreeScreen.FitTree).
        /// </summary>
        public static SkillTreeLayoutResult Compute(IReadOnlyList<SkillNode> nodes, float viewWidth, float viewHeight, int maxPasses)
        {
            var result = new SkillTreeLayoutResult();
            float vw = Mathf.Max(1f, viewWidth), vh = Mathf.Max(1f, viewHeight);
            int n = nodes != null ? nodes.Count : 0;
            int passes = Mathf.Clamp(maxPasses, 1, MaxPasses);
            const int groups = Groups;

            // Structure: parent (first prerequisite of the same branch), depth, root.
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < n; i++) index[nodes[i].Id] = i;
            var group = new int[n];
            var parent = new int[n];
            var anchor = new int[n];
            for (int i = 0; i < n; i++)
            {
                group[i] = Quadrant(nodes[i].Branch);
                parent[i] = -1;
                anchor[i] = -1;
            }
            for (int i = 0; i < n; i++)
            {
                IReadOnlyList<string> requires = nodes[i].Requires;
                for (int r = 0; requires != null && r < requires.Count && parent[i] < 0; r++)
                {
                    if (requires[r] != null && index.TryGetValue(requires[r], out int p) && p != i && group[p] == group[i]) parent[i] = p;
                }
            }
            // Links to another branch: +1 toward the horizontal neighbour (the subtree should face it), -1 toward the
            // vertical neighbour.
            var pull = new int[n];
            for (int i = 0; i < n; i++)
            {
                IReadOnlyList<string> requires = nodes[i].Requires;
                for (int r = 0; requires != null && r < requires.Count; r++)
                {
                    if (requires[r] == null || !index.TryGetValue(requires[r], out int p) || p == i || group[p] == group[i]) continue;
                    int v = Pull(group[i], group[p]);
                    pull[i] += v;
                    pull[p] += v;
                }
            }
            for (int i = 0; i < n; i++)
            {
                // A parent chain longer than the node count is a cycle: the node becomes a root.
                int steps = 0, p = parent[i];
                while (p >= 0 && steps <= n)
                {
                    steps++;
                    p = parent[p];
                }
                if (steps > n) parent[i] = -1;
            }
            // A Beside node hangs from its parent's parent for the layout: a sibling of its parent, on the same ring.
            for (int i = 0; i < n; i++)
            {
                if (parent[i] < 0 || group[i] >= Quadrants || !IsBeside(nodes[i].Id)) continue;
                anchor[i] = parent[i];
                parent[i] = parent[parent[i]];
            }
            var depth = new int[n];
            var root = new int[n];
            int deepest = 1;
            for (int i = 0; i < n; i++)
            {
                int d = 1, r = i;
                while (parent[r] >= 0 && d <= n)
                {
                    d++;
                    r = parent[r];
                }
                depth[i] = d;
                root[i] = r;
                if (d > deepest) deepest = d;
            }
            var children = new List<int>[n];
            var subtree = new List<int>[n];
            var roots = new List<int>[groups];
            var groupDepth = new int[groups];
            for (int q = 0; q < groups; q++) roots[q] = new List<int>();
            for (int i = 0; i < n; i++)
            {
                children[i] = new List<int>();
                subtree[i] = new List<int>();
            }
            for (int i = 0; i < n; i++)
            {
                if (parent[i] >= 0) children[parent[i]].Add(i);
                else roots[group[i]].Add(i);
                subtree[root[i]].Add(i);
                if (depth[i] > groupDepth[group[i]]) groupDepth[group[i]] = depth[i];
            }
            var subDepth = new int[n];
            var subPull = new int[n];
            for (int i = 0; i < n; i++)
            {
                int d = depth[i];
                for (int p = i, guard = 0; p >= 0 && guard <= n; p = parent[p], guard++)
                {
                    int below = d - depth[p] + 1;
                    if (below > subDepth[p]) subDepth[p] = below;
                    subPull[p] += pull[i];
                }
            }

            // The core: centred, lower on portrait screens when the upper branches are deeper than the lower ones.
            int upper = Mathf.Max(groupDepth[0], groupDepth[1]);
            int lower = Mathf.Max(groupDepth[2], groupDepth[3]);
            float topShare = Mathf.Clamp((upper + 1f) / (upper + lower + 2f), CoreMinShare, CoreMaxShare);
            topShare = 0.5f + (topShare - 0.5f) * Mathf.Clamp01((vh / vw - 0.75f) / 0.5f);
            // The core is also left or right of the middle when one side holds more nodes than the other (rule v2.8: the
            // left side holds Mobility, Clash and Tactics): the fuller side gets the wider half.
            int leftCount = 0, rightCount = 0;
            for (int i = 0; i < n; i++)
            {
                float x = group[i] == SideLeft ? -1f : group[i] == SideRight ? 1f : QuadrantSign(group[i]).x;
                if (x < 0f) leftCount++;
                else rightCount++;
            }
            float leftShare = leftCount + rightCount > 0
                ? Mathf.Clamp(0.5f + CoreShift * (leftCount - rightCount) / (float)(leftCount + rightCount), CoreMinShare, CoreMaxShare)
                : 0.5f;
            // A size that does not fit with that height of the core is tried again with the core a little higher or lower.
            var shares = new List<float> { topShare };
            for (int k = 1; k <= ShareTries; k++)
            {
                foreach (float s in new[] { topShare + k * ShareStep, topShare - k * ShareStep })
                    if (s >= CoreMinShare - 1e-4f && s <= CoreMaxShare + 1e-4f) shares.Add(s);
            }

            var work = new Work(n, deepest);
            var fixedNodes = new List<int>();
            float cw = vw, ch = vh;
            float baseShare = topShare;
            bool laidOut = false;
            for (int pass = 0; pass < passes; pass++)
            for (int attempt = 0; attempt < shares.Count; attempt++)
            {
                topShare = shares[attempt];
                // Every other pass retries the same size with the tightest lateral spacing before the content grows.
                bool tight = (pass & 1) == 1;
                bool ok = true;
                // The side branches first: a short tidy tree along the horizontal line, its first node FirstRing from the
                // core; the corner branches are then laid out clear of them (LayQuadrant).
                fixedNodes.Clear();
                for (int side = SideRight; side <= SideLeft; side++)
                {
                    if (roots[side].Count == 0) continue;
                    float half = side == SideLeft ? cw * leftShare : cw * (1f - leftShare);
                    if (!LaySide(side, roots[side], children, depth, group, work, n, half, ch * topShare, ch * (1f - topShare))) ok = false;
                    for (int i = 0; i < n; i++)
                        if (group[i] == side) fixedNodes.Add(i);
                }
                // Once a quadrant does not fit, the others are not worth laying out, except on the very last try (the best
                // effort that is kept when nothing fits).
                bool lastTry = pass == passes - 1 && attempt == shares.Count - 1;
                for (int q = 0; q < Quadrants && (ok || lastTry); q++)
                {
                    if (roots[q].Count == 0) continue;
                    float qw = QuadrantSign(q).x < 0f ? cw * leftShare : cw * (1f - leftShare);
                    float qh = QuadrantSign(q).y > 0f ? ch * topShare : ch * (1f - topShare);
                    if (!LayQuadrant(q, qw, qh, AxisMargin, tight, roots[q], children, subtree, depth, subDepth, subPull, anchor, work, fixedNodes))
                        ok = false;
                }

                // A Beside node: as level with its anchor as possible, toward the vertical middle line. The spot level
                // with it is tried first, then spots turned up to BesideTurn degrees away from the core; the first one
                // inside the quadrant and free wins (else it keeps its place on its anchor's ring, which is always free).
                for (int i = 0; i < n; i++)
                {
                    if (anchor[i] < 0) continue;
                    Vector2 sign = QuadrantSign(group[i]);
                    float qw = sign.x < 0f ? cw * leftShare : cw * (1f - leftShare), qh = sign.y > 0f ? ch * topShare : ch * (1f - topShare);
                    Vector2 from = work.Local[anchor[i]];
                    float gap = Mathf.Max(MinSpacing, Vector2.Distance(work.Local[i], from));
                    for (float turn = 0f; turn <= BesideTurn + 0.01f; turn += AngleStep)
                    {
                        var at = new Vector2(from.x - sign.x * gap * Mathf.Cos(turn * Rad), from.y + sign.y * gap * Mathf.Sin(turn * Rad));
                        float across = at.x * sign.x, along = at.y * sign.y;
                        if (across < AxisMargin - 0.01f || across > qw - EdgeMargin + 0.01f || along < AxisMargin - 0.01f
                            || along > qh - EdgeMargin + 0.01f) continue;
                        if (!ClearOf(work.Local, n, i, at, group, -1, true)) continue;
                        work.Local[i] = at;
                        break;
                    }
                }

                if (ok) ok = Separated(work.Local, n);
                if (ok)
                {
                    laidOut = true;
                    goto Done;
                }
                if (attempt < shares.Count - 1) continue;
                if (pass == passes - 1)
                {
                    // Nothing fits: the layout of the usual core height is kept (best effort).
                    topShare = baseShare;
                    goto Done;
                }
                if (tight)
                {
                    cw *= Growth;
                    ch *= Growth;
                }
            }
            Done:

            result.ContentSize = new Vector2(cw, ch);
            result.Core = new Vector2(cw * leftShare, ch * (1f - topShare));
            result.Fits = laidOut && cw <= vw + 0.5f && ch <= vh + 0.5f;
            for (int i = 0; i < n; i++) result.Positions[nodes[i].Id] = result.Core + work.Local[i];
            var everyone = new List<int>(n);
            for (int i = 0; i < n; i++) everyone.Add(i);
            for (int i = 0; i < n; i++)
                if (parent[i] < 0 && anchor[i] < 0 && StemCrosses(work.Local[i], i, everyone, work.Local)) result.StemCrossings++;
            return result;
        }

        /// <summary>Scratch arrays of one Compute.</summary>
        private sealed class Work
        {
            public readonly Vector2[] Local, Best, Trial;
            public readonly float[] Slot, Stem;
            public readonly int[] Mode;
            public readonly float[] Lowest, Highest;
            public readonly List<int> Placed = new List<int>();

            public Work(int n, int deepest)
            {
                Local = new Vector2[n];
                Best = new Vector2[n];
                Trial = new Vector2[n];
                Slot = new float[n];
                Stem = new float[n];
                Mode = new int[n];
                Lowest = new float[deepest + 2];
                Highest = new float[deepest + 2];
            }
        }

        /// <summary>
        /// Lays out one corner quadrant (qw x qh, its corner given by QuadrantSign). The roots stand side by side across
        /// one direction (every order of the roots is tried, at most 4 roots permuted) and their trees share one frame:
        /// the depth of a node is its ring along the direction, its lateral offset comes from the leaf order. Every
        /// direction of the quadrant and a sideways slide of the whole branch are tried; each root takes the shortest stem
        /// the quadrant allows and the branch one ring spacing. The choice with the shortest LONGEST stem wins (then the
        /// shortest stems in total, the direction closest to the corner diagonal and the smallest slide). False when
        /// nothing fits (the nodes then hold the least bad choice).
        /// </summary>
        private static bool LayQuadrant(int q, float qw, float qh, float floor, bool tight, List<int> top, List<int>[] children, List<int>[] subtree,
                                        int[] depth, int[] subDepth, int[] subPull, int[] anchor, Work work, List<int> fixedNodes)
        {
            bool tall = qh >= qw;
            // Leaf order inside a root's tree: the deepest subtree on the side where the quadrant is longest, then table
            // order; a Beside node right after its anchor.
            Comparison<int> order = (a, b) =>
            {
                int byPull = subPull[a].CompareTo(subPull[b]);
                if (byPull != 0) return byPull;
                int byDepth = tall ? subDepth[a].CompareTo(subDepth[b]) : subDepth[b].CompareTo(subDepth[a]);
                return byDepth != 0 ? byDepth : a.CompareTo(b);
            };
            float next = 0f;
            void Place(int i)
            {
                List<int> kids = children[i];
                if (kids.Count == 0)
                {
                    work.Slot[i] = next;
                    next += 1f;
                    return;
                }
                Arrange(kids, order, anchor);
                for (int k = 0; k < kids.Count; k++) Place(kids[k]);
                // A root may also stand over its first or its last child (its tree then fans out to one side).
                int mode = work.Mode[i];
                work.Slot[i] = mode == 1 ? work.Slot[kids[0]] : mode == 2 ? work.Slot[kids[kids.Count - 1]]
                             : 0.5f * (work.Slot[kids[0]] + work.Slot[kids[kids.Count - 1]]);
            }

            Vector2 sign = QuadrantSign(q);
            var forks = new List<int>();
            for (int k = 0; k < top.Count; k++)
                if (children[top[k]].Count >= 2) forks.Add(top[k]);
            int combos = 1;
            for (int k = 0; k < forks.Count && k < MaxForks; k++) combos *= 3;
            var members = new List<int>();
            for (int k = 0; k < top.Count; k++) members.AddRange(subtree[top[k]]);
            float lateral = tight ? MinSpacing : Mathf.Clamp(Mathf.Min(qw, qh) * 0.3f, MinSpacing, LateralMax);
            float diagonal = (float)Math.Atan2(qh, qw) / Rad;
            List<int[]> orders = RootOrders(top, subPull);
            int shifts = Mathf.RoundToInt(MaxShift / ShiftStep);
            float best = float.MaxValue;
            for (int o = 0; o < orders.Count; o++)
            for (int combo = 0; combo < combos; combo++)
            {
                int[] sequence = orders[o];
                int modeCost = 0;
                for (int k = 0, c = combo; k < forks.Count; k++, c /= 3)
                {
                    work.Mode[forks[k]] = k < MaxForks ? c % 3 : 0;
                    if (work.Mode[forks[k]] != 0) modeCost++;
                }
                next = 0f;
                float centre = 0f;
                for (int k = 0; k < sequence.Length; k++)
                {
                    Place(sequence[k]);
                    centre += work.Slot[sequence[k]];
                }
                centre /= sequence.Length;
                for (float angle = AngleMin; angle <= AngleMax + 0.01f; angle += AngleStep)
                {
                    float ux = Mathf.Cos(angle * Rad), uy = Mathf.Sin(angle * Rad);
                    for (int s = -shifts; s <= shifts; s++)
                    {
                        float shift = s * ShiftStep;
                        float penalty = AngleCost * Mathf.Abs(angle - diagonal) + ShiftCost * Mathf.Abs(shift) + OrderCost * o + ForkCost * modeCost;
                        if (penalty + FirstRing >= best) continue;
                        float cost = Solve(sequence, subtree, depth, subDepth, centre + shift, lateral, ux, uy, qw, qh, floor, work, out float step);
                        cost += penalty;
                        if (cost >= best) continue;
                        for (int k = 0; k < sequence.Length; k++)
                        {
                            int r = sequence[k];
                            List<int> ids = subtree[r];
                            for (int m = 0; m < ids.Count; m++)
                            {
                                int i = ids[m];
                                float l = (work.Slot[i] - centre - shift) * lateral;
                                float distance = work.Stem[r] + (depth[i] - 1) * step;
                                work.Trial[i] = new Vector2(sign.x * (distance * ux - l * uy), sign.y * (distance * uy + l * ux));
                            }
                        }
                        // A choice that comes closer than MinSpacing to a node of a side branch does not fit.
                        float minSquared = (MinSpacing - Slack) * (MinSpacing - Slack);
                        for (int k = 0; k < members.Count && cost < Unfit; k++)
                        {
                            Vector2 a = work.Trial[members[k]];
                            for (int f = 0; f < fixedNodes.Count; f++)
                            {
                                if ((work.Local[fixedNodes[f]] - a).sqrMagnitude >= minSquared) continue;
                                cost += Unfit;
                                break;
                            }
                        }
                        if (cost >= best) continue;
                        // A root whose connector runs through another node (of this branch or of a side branch).
                        for (int k = 0; k < sequence.Length && cost < best; k++)
                        {
                            Vector2 rootAt = work.Trial[sequence[k]];
                            if (StemCrosses(rootAt, sequence[k], members, work.Trial) || StemCrosses(rootAt, -1, fixedNodes, work.Local)) cost += StemCrossCost;
                        }
                        if (cost >= best) continue;
                        // A choice where a Beside node cannot stand next to its anchor (level with it, or turned a little)
                        // costs BesideCost: the designer asked for it beside, not on the ring.
                        for (int k = 0; k < members.Count && cost < best; k++)
                        {
                            int i = members[k];
                            if (anchor[i] >= 0 && !BesideSpot(i, anchor[i], sign, qw, qh, floor, work.Trial, members, out _)) cost += BesideCost;
                        }
                        if (cost >= best) continue;
                        best = cost;
                        for (int k = 0; k < members.Count; k++) work.Local[members[k]] = work.Trial[members[k]];
                    }
                }
            }
            return best < Unfit;
        }

        /// <summary>
        /// True when the straight connector from the core's ring (FirstRing / 2 from the core) to a root at 'rootAt'
        /// passes closer than StemClearance to the centre of one of 'others' (positions in 'at'; 'self' skipped).
        /// </summary>
        private static bool StemCrosses(Vector2 rootAt, int self, List<int> others, Vector2[] at)
        {
            float length = rootAt.magnitude;
            if (length < 1e-3f) return false;
            Vector2 dir = rootAt / length;
            float from = FirstRing * 0.5f;
            for (int k = 0; k < others.Count; k++)
            {
                int b = others[k];
                if (b == self) continue;
                Vector2 p = at[b];
                float along = Vector2.Dot(p, dir);
                if (along < from || along > length) continue;
                float off = Mathf.Abs(p.x * dir.y - p.y * dir.x);
                if (off < StemClearance) return true;
            }
            return false;
        }

        /// <summary>
        /// The spot of a Beside node next to its anchor, toward the vertical middle line: level with it first, then turned
        /// away from the core by AngleStep up to BesideTurn degrees; the first one inside the quadrant (qw x qh, corner
        /// 'sign') that keeps MinSpacing from every node of 'others' (positions in 'at') and stays off the core emblem.
        /// </summary>
        private static bool BesideSpot(int i, int anchorIndex, Vector2 sign, float qw, float qh, float floor, Vector2[] at, List<int> others, out Vector2 spot)
        {
            Vector2 from = at[anchorIndex];
            float gap = Mathf.Max(MinSpacing, Vector2.Distance(at[i], from));
            float minSquared = (MinSpacing - Slack) * (MinSpacing - Slack);
            for (float turn = 0f; turn <= BesideTurn + 0.01f; turn += AngleStep)
            {
                spot = new Vector2(from.x - sign.x * gap * Mathf.Cos(turn * Rad), from.y + sign.y * gap * Mathf.Sin(turn * Rad));
                float across = spot.x * sign.x, along = spot.y * sign.y;
                if (across < AxisMargin - 0.01f || across > qw - EdgeMargin + 0.01f || along < floor - 0.01f || along > qh - EdgeMargin + 0.01f)
                    continue;
                if (spot.sqrMagnitude < (FirstRing - 10f) * (FirstRing - 10f)) continue;
                bool clear = true;
                for (int k = 0; k < others.Count && clear; k++)
                {
                    int b = others[k];
                    if (b != i && (at[b] - spot).sqrMagnitude < minSquared) clear = false;
                }
                if (clear) return true;
            }
            spot = at[i];
            return false;
        }

        /// <summary>
        /// For one order, direction and lateral centre: the shortest stem of each root (work.Stem) and the ring spacing
        /// of the branch that keep every node inside the quadrant. Returns the longest stem plus a quarter of their sum,
        /// plus Unfit when it does not fit (the stems and the spacing are then the least bad ones).
        /// </summary>
        private static float Solve(int[] sequence, List<int>[] subtree, int[] depth, int[] subDepth, float centre, float lateral,
                                   float ux, float uy, float qw, float qh, float floor, Work work, out float step)
        {
            float stepLow = MinSpacing, stepHigh = float.MaxValue, longest = 0f, sum = 0f;
            bool fits = true;
            for (int k = 0; k < sequence.Length; k++)
            {
                int r = sequence[k];
                int rings = subDepth[r];
                for (int d = 1; d <= rings; d++)
                {
                    work.Lowest[d] = 0f;
                    work.Highest[d] = float.MaxValue;
                }
                // Along the direction a node of lateral offset l may sit between a lowest and a highest distance (inside
                // the quadrant, away from its two middle lines and from its two outer edges).
                List<int> ids = subtree[r];
                for (int m = 0; m < ids.Count; m++)
                {
                    int i = ids[m];
                    float l = (work.Slot[i] - centre) * lateral;
                    float lo = Mathf.Max((AxisMargin + l * uy) / ux, (floor - l * ux) / uy);
                    float hi = Mathf.Min((qw - EdgeMargin + l * uy) / ux, (qh - EdgeMargin - l * ux) / uy);
                    int d = depth[i];
                    if (lo > work.Lowest[d]) work.Lowest[d] = lo;
                    if (hi < work.Highest[d]) work.Highest[d] = hi;
                }
                float stem = Mathf.Max(FirstRing, work.Lowest[1]);
                if (stem > work.Highest[1] + 0.01f) fits = false;
                work.Stem[r] = stem;
                longest = Mathf.Max(longest, stem);
                sum += stem;
                for (int d = 2; d <= rings; d++)
                {
                    stepLow = Mathf.Max(stepLow, (work.Lowest[d] - stem) / (d - 1));
                    stepHigh = Mathf.Min(stepHigh, (work.Highest[d] - stem) / (d - 1));
                }
            }
            if (stepLow > stepHigh + 0.01f) fits = false;
            step = Mathf.Max(stepLow, Mathf.Min(LateralMax, stepHigh));
            return longest + 0.25f * sum + (fits ? 0f : Unfit);
        }
        /// <summary>
        /// Every order in which the roots of a corner branch may be placed: the table order first, then the other
        /// permutations when there are at most 4 roots (24 orders).
        /// </summary>
        private static List<int[]> RootOrders(List<int> top, int[] subPull)
        {
            var orders = new List<int[]>();
            var sorted = new List<int>(top);
            sorted.Sort((a, b) => subPull[a] != subPull[b] ? subPull[a].CompareTo(subPull[b]) : a.CompareTo(b));
            orders.Add(sorted.ToArray());
            if (sorted.Count < 2 || sorted.Count > 4) return orders;
            var current = new int[sorted.Count];
            var used = new bool[sorted.Count];
            void Permute(int at)
            {
                if (at == sorted.Count)
                {
                    // The roots linked to the horizontal neighbour stay last (on the side that faces it).
                    for (int k = 1; k < current.Length; k++)
                        if (subPull[current[k]] < subPull[current[k - 1]]) return;
                    bool same = true;
                    for (int k = 0; k < current.Length && same; k++) same = current[k] == sorted[k];
                    if (!same) orders.Add((int[])current.Clone());
                    return;
                }
                for (int k = 0; k < sorted.Count; k++)
                {
                    if (used[k]) continue;
                    used[k] = true;
                    current[at] = sorted[k];
                    Permute(at + 1);
                    used[k] = false;
                }
            }
            Permute(0);
            return orders;
        }

        /// <summary>Sorts siblings by 'order', then moves each Beside node right after its anchor (toward the middle line).</summary>
        private static void Arrange(List<int> list, Comparison<int> order, int[] anchor)
        {
            list.Sort(order);
            for (int k = 0; k < list.Count; k++)
            {
                int i = list[k];
                if (anchor[i] < 0) continue;
                int at = list.IndexOf(anchor[i]);
                if (at < 0 || at == k - 1) continue;
                list.RemoveAt(k);
                if (at > k) at--;
                list.Insert(at + 1, i);
            }
        }

        /// <summary>
        /// Places a side branch (SideRight or SideLeft): its nodes along the horizontal line through the core, depth
        /// outward (its roots FirstRing from the core, then MinSpacing apart), siblings stacked vertically MinSpacing apart
        /// around that line, in table order from the top. False when a node would come closer than EdgeMargin to the
        /// content's edges (the content must grow).
        /// </summary>
        private static bool LaySide(int side, List<int> top, List<int>[] children, int[] depth, int[] group, Work work, int n, float halfWidth,
                                    float above, float below)
        {
            float outward = side == SideLeft ? -1f : 1f;
            float next = 0f;
            void Place(int i)
            {
                List<int> kids = children[i];
                if (kids.Count == 0)
                {
                    work.Slot[i] = next;
                    next += 1f;
                    return;
                }
                kids.Sort();
                for (int k = 0; k < kids.Count; k++) Place(kids[k]);
                work.Slot[i] = 0.5f * (work.Slot[kids[0]] + work.Slot[kids[kids.Count - 1]]);
            }
            var ids = new List<int>();
            for (int i = 0; i < n; i++)
                if (group[i] == side) ids.Add(i);
            top.Sort();
            float centre = 0f;
            for (int k = 0; k < top.Count; k++)
            {
                Place(top[k]);
                centre += work.Slot[top[k]];
            }
            centre /= top.Count;
            bool inside = true;
            for (int k = 0; k < ids.Count; k++)
            {
                int i = ids[k];
                float along = FirstRing + (depth[i] - 1) * MinSpacing;
                var at = new Vector2(outward * along, (centre - work.Slot[i]) * MinSpacing - (side == SideLeft ? LeftDrop : 0f));
                if (along > halfWidth - EdgeMargin + 0.01f || at.y > above - EdgeMargin + 0.01f || -at.y > below - EdgeMargin + 0.01f) inside = false;
                work.Local[i] = at;
            }
            return inside;
        }

        /// <summary>
        /// True when a node at 'at' keeps MinSpacing from every other node (those of group 'skip' excepted) and stays off
        /// the core emblem. 'sameGroupToo' false skips the nodes of the node's own group as well.
        /// </summary>
        private static bool ClearOf(Vector2[] local, int count, int self, Vector2 at, int[] group, int skip, bool sameGroupToo)
        {
            float minSquared = (MinSpacing - Slack) * (MinSpacing - Slack);
            if (at.sqrMagnitude < (FirstRing - 10f) * (FirstRing - 10f)) return false;
            for (int b = 0; b < count; b++)
            {
                if (b == self || group[b] == skip || (!sameGroupToo && group[b] == group[self])) continue;
                if ((local[b] - at).sqrMagnitude < minSquared) return false;
            }
            return true;
        }

        private static bool IsBeside(string id)
        {
            for (int k = 0; k < Beside.Count; k++)
            {
                if (string.Equals(Beside[k], id, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        /// <summary>True when no two nodes are closer than MinSpacing and none sits on the core emblem.</summary>
        private static bool Separated(Vector2[] local, int count)
        {
            float minSquared = (MinSpacing - Slack) * (MinSpacing - Slack);
            float coreSquared = (FirstRing - 10f) * (FirstRing - 10f);
            for (int a = 0; a < count; a++)
            {
                if (local[a].sqrMagnitude < coreSquared) return false;
                for (int b = a + 1; b < count; b++)
                {
                    if ((local[a] - local[b]).sqrMagnitude < minSquared) return false;
                }
            }
            return true;
        }
    }
}
