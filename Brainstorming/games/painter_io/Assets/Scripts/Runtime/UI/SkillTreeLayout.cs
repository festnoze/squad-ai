// Skill tree screen (docs/skills/SKILLS_CONTRACT.md section 7): where each node sits. Pure geometry, no Unity object:
// the positions are COMPUTED from the tree structure (branch, prerequisites) and from the rectangle available, never from
// fixed pixel positions, so the same code lays the tree out on a 9:16 phone, a 9:21 phone, a tablet or a landscape window.
//
// The core emblem sits in the middle (lower than the middle on portrait screens when the two upper branches are deeper
// than the two lower ones) and each branch grows toward one corner: Mobility up left, Expansion up right, Clash down
// left, Protection down right. Inside a branch the nodes form a tidy tree: a node's parent is its first prerequisite of
// the same branch, its depth is the distance to the core along the corner diagonal and its lateral offset comes from the
// leaf order (a parent sits in the middle of its children). Siblings are ordered so that a subtree linked to another
// branch faces that branch, and the deepest subtree takes the side where the quadrant is longest. Each branch then
// solves its own first ring and ring spacing so every node stays inside its quadrant.
//
// Node sizes never shrink: when the rectangle is too small for the minimum spacing the CONTENT grows (same aspect) and
// the screen scrolls it (SkillTreeScreen).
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

        /// <summary>True when the content is the rectangle asked for (nothing to scroll).</summary>
        public bool Fits;
    }

    public static class SkillTreeLayout
    {
        /// <summary>Smallest distance between two node centres, and between two rings of a branch (reference units).</summary>
        public const float MinSpacing = 150f;
        /// <summary>Largest lateral distance between two neighbours of a ring (roomy screens).</summary>
        public const float LateralMax = 190f;
        /// <summary>Largest ring spacing wanted (a branch only exceeds it when a lateral node needs the room).</summary>
        public const float StepMax = 290f;
        /// <summary>Smallest distance from the core centre to the first ring of a branch.</summary>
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
        /// <summary>Limits of the core's vertical position (share of the height above it).</summary>
        public const float CoreMinShare = 0.4f, CoreMaxShare = 0.6f;

        private const int Quadrants = 4;

        /// <summary>The corner a branch grows toward: x -1 left or +1 right, y +1 up or -1 down.</summary>
        public static Vector2 Direction(SkillBranch branch)
        {
            return QuadrantSign(Quadrant(branch));
        }

        private static int Quadrant(SkillBranch branch)
        {
            switch (branch)
            {
                case SkillBranch.Mobility: return 0;
                case SkillBranch.Expansion: return 1;
                case SkillBranch.Clash: return 2;
                case SkillBranch.Protection: return 3;
                default: return ((int)branch % Quadrants + Quadrants) % Quadrants;   // a future branch shares a corner
            }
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
        /// +1 when quadrant b is the horizontal neighbour of a (same row, across the vertical line), -1 when it is the
        /// vertical neighbour (same column), 0 for the same or the opposite corner.
        /// </summary>
        private static int Pull(int a, int b)
        {
            Vector2 sa = QuadrantSign(a), sb = QuadrantSign(b);
            bool sameRow = sa.y == sb.y, sameColumn = sa.x == sb.x;
            if (sameRow && !sameColumn) return 1;
            if (sameColumn && !sameRow) return -1;
            return 0;
        }

        /// <summary>
        /// Lays the nodes out for a rectangle of viewWidth x viewHeight reference units. Never throws on odd data: an
        /// unknown prerequisite is ignored and a prerequisite cycle is cut.
        /// </summary>
        public static SkillTreeLayoutResult Compute(IReadOnlyList<SkillNode> nodes, float viewWidth, float viewHeight)
        {
            var result = new SkillTreeLayoutResult();
            float vw = Mathf.Max(1f, viewWidth), vh = Mathf.Max(1f, viewHeight);
            int n = nodes != null ? nodes.Count : 0;

            // Structure: parent (first prerequisite of the same branch), cross branch links, depth.
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < n; i++) index[nodes[i].Id] = i;
            var quadrant = new int[n];
            var parent = new int[n];
            var pull = new int[n];
            for (int i = 0; i < n; i++)
            {
                quadrant[i] = Quadrant(nodes[i].Branch);
                parent[i] = -1;
            }
            for (int i = 0; i < n; i++)
            {
                IReadOnlyList<string> requires = nodes[i].Requires;
                for (int r = 0; requires != null && r < requires.Count; r++)
                {
                    if (requires[r] == null || !index.TryGetValue(requires[r], out int p) || p == i) continue;
                    if (quadrant[p] == quadrant[i])
                    {
                        if (parent[i] < 0) parent[i] = p;
                    }
                    else
                    {
                        int v = Pull(quadrant[i], quadrant[p]);
                        pull[i] += v;
                        pull[p] += v;
                    }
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
            var depth = new int[n];
            int deepest = 0;
            for (int i = 0; i < n; i++)
            {
                int d = 1, p = parent[i];
                while (p >= 0 && d <= n)
                {
                    d++;
                    p = parent[p];
                }
                depth[i] = d;
                if (d > deepest) deepest = d;
            }
            var children = new List<int>[n];
            var roots = new List<int>[Quadrants];
            var members = new List<int>[Quadrants];
            var quadrantDepth = new int[Quadrants];
            for (int q = 0; q < Quadrants; q++)
            {
                roots[q] = new List<int>();
                members[q] = new List<int>();
            }
            for (int i = 0; i < n; i++) children[i] = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (parent[i] >= 0) children[parent[i]].Add(i);
                else roots[quadrant[i]].Add(i);
                members[quadrant[i]].Add(i);
                if (depth[i] > quadrantDepth[quadrant[i]]) quadrantDepth[quadrant[i]] = depth[i];
            }

            // Depth and cross branch pull of each subtree (deepest nodes first, so a child is done before its parent).
            var subDepth = new int[n];
            var subPull = new int[n];
            for (int d = deepest; d >= 1; d--)
            {
                for (int i = 0; i < n; i++)
                {
                    if (depth[i] != d) continue;
                    if (subDepth[i] < 1) subDepth[i] = 1;
                    subPull[i] += pull[i];
                    int p = parent[i];
                    if (p < 0) continue;
                    if (subDepth[p] < subDepth[i] + 1) subDepth[p] = subDepth[i] + 1;
                    subPull[p] += subPull[i];
                }
            }

            // The core: centred, lower on portrait screens when the upper branches are deeper than the lower ones.
            int upper = Mathf.Max(quadrantDepth[0], quadrantDepth[1]);
            int lower = Mathf.Max(quadrantDepth[2], quadrantDepth[3]);
            float topShare = Mathf.Clamp((upper + 1f) / (upper + lower + 2f), CoreMinShare, CoreMaxShare);
            topShare = 0.5f + (topShare - 0.5f) * Mathf.Clamp01((vh / vw - 0.75f) / 0.5f);

            var slot = new float[n];
            var local = new Vector2[n];
            var lowest = new float[deepest + 2];
            var highest = new float[deepest + 2];
            float cw = vw, ch = vh;
            for (int pass = 0; pass < MaxPasses; pass++)
            {
                // Every other pass retries the same size with the tightest lateral spacing before the content grows.
                bool tight = (pass & 1) == 1;
                bool ok = true;
                for (int q = 0; q < Quadrants; q++)
                {
                    if (roots[q].Count == 0) continue;
                    Vector2 sign = QuadrantSign(q);
                    float qw = cw * 0.5f;
                    float qh = sign.y > 0f ? ch * topShare : ch * (1f - topShare);
                    float diagonal = Mathf.Sqrt(qw * qw + qh * qh);
                    float dx = qw / diagonal, dy = qh / diagonal;
                    bool tall = qh >= qw;

                    // Leaf order: subtrees linked to the horizontal neighbour last (they face it), then the deepest
                    // subtree on the side where the quadrant is longest.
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
                            slot[i] = next;
                            next += 1f;
                            return;
                        }
                        kids.Sort(order);
                        for (int k = 0; k < kids.Count; k++) Place(kids[k]);
                        slot[i] = 0.5f * (slot[kids[0]] + slot[kids[kids.Count - 1]]);
                    }
                    List<int> top = roots[q];
                    top.Sort(order);
                    float centre = 0f;
                    for (int k = 0; k < top.Count; k++)
                    {
                        Place(top[k]);
                        centre += slot[top[k]];
                    }
                    centre /= top.Count;

                    // Along the diagonal a node of lateral offset l may sit between a lowest and a highest distance
                    // (inside the quadrant, away from its two inner lines and from its two outer edges).
                    float lateral = tight ? MinSpacing : Mathf.Clamp(Mathf.Min(qw, qh) * 0.3f, MinSpacing, LateralMax);
                    int rings = quadrantDepth[q];
                    for (int d = 1; d <= rings; d++)
                    {
                        lowest[d] = 0f;
                        highest[d] = float.MaxValue;
                    }
                    List<int> ids = members[q];
                    for (int k = 0; k < ids.Count; k++)
                    {
                        int i = ids[k];
                        float l = (slot[i] - centre) * lateral;
                        float lo = Mathf.Max((AxisMargin + l * dy) / dx, (AxisMargin - l * dx) / dy);
                        float hi = Mathf.Min((qw - EdgeMargin + l * dy) / dx, (qh - EdgeMargin - l * dx) / dy);
                        if (lo > lowest[depth[i]]) lowest[depth[i]] = lo;
                        if (hi < highest[depth[i]]) highest[depth[i]] = hi;
                    }
                    float first = Mathf.Max(FirstRing, lowest[1]);
                    if (first > highest[1] + 0.01f) ok = false;
                    float stepLow = MinSpacing, stepHigh = float.MaxValue;
                    for (int d = 2; d <= rings; d++)
                    {
                        stepLow = Mathf.Max(stepLow, (lowest[d] - first) / (d - 1));
                        stepHigh = Mathf.Min(stepHigh, (highest[d] - first) / (d - 1));
                    }
                    if (stepLow > stepHigh + 0.01f) ok = false;
                    float step = Mathf.Max(stepLow, Mathf.Min(StepMax, stepHigh));
                    for (int k = 0; k < ids.Count; k++)
                    {
                        int i = ids[k];
                        float l = (slot[i] - centre) * lateral;
                        float r = first + (depth[i] - 1) * step;
                        local[i] = new Vector2(sign.x * (r * dx - l * dy), sign.y * (r * dy + l * dx));
                    }
                }
                if (ok) ok = Separated(local, n);
                if (ok || pass == MaxPasses - 1) break;
                if (tight)
                {
                    cw *= Growth;
                    ch *= Growth;
                }
            }

            result.ContentSize = new Vector2(cw, ch);
            result.Core = new Vector2(cw * 0.5f, ch * (1f - topShare));
            result.Fits = cw <= vw + 0.5f && ch <= vh + 0.5f;
            for (int i = 0; i < n; i++) result.Positions[nodes[i].Id] = result.Core + local[i];
            return result;
        }

        /// <summary>True when no two nodes are closer than MinSpacing and none sits on the core emblem.</summary>
        private static bool Separated(Vector2[] local, int count)
        {
            const float slack = 0.5f;
            float minSquared = (MinSpacing - slack) * (MinSpacing - slack);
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
