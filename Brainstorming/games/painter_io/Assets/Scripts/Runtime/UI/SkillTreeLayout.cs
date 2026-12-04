// Skill tree screen (docs/skills/SKILLS_CONTRACT.md section 7): where each node sits. Pure geometry, no Unity object:
// the positions are COMPUTED from the tree structure (branch, prerequisites), never from fixed pixel positions.
//
// Designer request 2026-12-03 ("much more spread out, rounded, inspired by nature, like a tree"): the tree is a real
// tree seen from the front. The core emblem is its heart; the branches (seven since the Bonus branch of rule v2.10)
// grow out of it all around, in a round crown, and bend upward as they go out, as limbs do toward the light. There is
// no trunk (designer request 2026-12-03, after seeing one: "only branches, no trunk").
//
// How it is laid out:
// - the branches follow each other around the core, counter-clockwise from the foot of the tree (Around): the lime one
//   (the bonuses) down right, the violet one and the red one on the right, the green one and the orchid one at the top,
//   the blue one on the left, the yellow one down left. Designer request of 2026-12-04: the tree is shaped like a
//   portrait rectangle (the small branches on the sides, the large ones up and down: RightSide, LeftSide, Tall). Rule
//   v2.13 (19 nodes): Tactics (4 nodes now) grows up and Mobility (2 nodes) took its place on the left side; within a
//   branch above or under the core the larger trees sit nearer the vertical (Toward), so the tree stays narrow;
// - a node's parent is its first prerequisite of the same branch; its ring is its depth in that tree. A ring is
//   RingStep further out than the previous one, the first one FirstRing from the core. Every other node that hangs
//   from the core is pushed Stagger x RingStep further out with its whole subtree, so the first crown is not a circle
//   of nodes but two interleaved ones (that is what lets the tree stay compact near the core);
// - the angles are packed like a tidy tree, in polar coordinates: the subtrees of a node (and, at the top, the trees
//   that hang from the core) are set side by side, each as close to the previous ones as Spacing allows between any two
//   of their nodes (the exact chord, so two nodes on different rings may share an angle), and a parent sits in the
//   middle of its children. A node linked to another branch is put on the side that faces it;
// - when the whole turn is not enough the tree GROWS (every ring further out) until it fits; when there is room left
//   the angles are spread to use the whole turn;
// - then the nature of it: a ring further out is squeezed toward the vertical (Lift: the limbs bend upward in the upper
//   half of the tree, downward in the lower one), a node is further from the core the nearer it is to the vertical
//   (Tall; since rule v2.13 it only stretches, so a side node never comes nearer the core than its ring), every node
//   sways a little to one side of its limb and then the other (Sway) and sits a little nearer or further than its ring
//   (Wobble), from a hash of its id, so the same tree always gives the same picture;
// - last, the tree grows again if two nodes ended closer than MinSpacing (they never are, the tests check it).
//
// Measured outside Unity on the 19 nodes of rule v2.13: content 1264 x 1992 units (width over height 0.63), growth
// 1.094, closest pair of nodes 231, nearest node 371 from the core, no stem crossing, no crossing limb. The whole tree
// fits the tree area of a 1080 x 1920 screen at 0.835 (SkillTreeScreen.OpeningScale): the screen opens on all of it.
//
// A node of Beside is not drawn one ring further out than its parent but next to it, on the same ring (no node since
// rule v2.10: the lines of the Bonus branch all grow the same way).
//
// The content is the box around the tree (EdgeMargin around the nodes), whatever the screen. It is larger than a phone
// screen at full size; the screen opens zoomed out on the whole tree when it can and lets the player pan and zoom
// (SkillTreeScreen.FitTree, SkillTreeGestures).
//
// SkillTreeLimbs (below) holds the shapes of the connectors, pure too: a limb leaves its parent and reaches its node
// leaning outward and upward, thinner at each ring; a link between two branches hangs around the core like a vine.
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    /// <summary>The result of SkillTreeLayout.Compute. Positions are measured from the content's bottom left corner, y up.</summary>
    public sealed class SkillTreeLayoutResult
    {
        /// <summary>Size of the laid out content: the box around the tree, whatever the rectangle asked for.</summary>
        public Vector2 ContentSize;

        /// <summary>Centre of the core emblem.</summary>
        public Vector2 Core;

        /// <summary>Centre of each node, by node id.</summary>
        public readonly Dictionary<string, Vector2> Positions = new Dictionary<string, Vector2>(StringComparer.Ordinal);

        /// <summary>Ring of each node, by node id: 1 for a node that hangs from the core, 2 for its children, ...</summary>
        public readonly Dictionary<string, int> Rings = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>How much the tree had to grow to hold its nodes Spacing apart (1: the rings at their designed radius).</summary>
        public float Growth = 1f;

        /// <summary>Distance from the core to the furthest node that hangs from it (the first crown), and to the furthest node.</summary>
        public float CrownRadius, Radius;

        /// <summary>
        /// Root connectors (from the core to a node without a prerequisite of its branch) whose straight line passes
        /// closer than SkillTreeLayout.StemClearance to another node.
        /// </summary>
        public int StemCrossings;

        /// <summary>True when the whole content fits the rectangle asked for (a phone screen never does: the player pans).</summary>
        public bool Fits;
    }

    public static class SkillTreeLayout
    {
        /// <summary>Distance the layout keeps between two node centres when it packs the angles (reference units).</summary>
        public const float Spacing = 235f;
        /// <summary>Smallest distance between two node centres once the tree swayed (guaranteed: the tree grows otherwise).</summary>
        public const float MinSpacing = 205f;
        /// <summary>Radius of the first ring before the tree grows; a node is never closer to the core than this minus Wobble.</summary>
        public const float FirstRing = 340f;
        /// <summary>Distance between two rings before the tree grows.</summary>
        public const float RingStep = 270f;
        /// <summary>Every other node of the first crown starts this share of RingStep further out, with its subtree.</summary>
        public const float Stagger = 0.5f;
        /// <summary>Margin kept between a node centre and the content's edge (the node radius, its glow and its cost label).</summary>
        public const float EdgeMargin = 110f;
        /// <summary>A node centre stays this far from the vertical line under the core (the vine between two branches hangs there).</summary>
        public const float FootClear = 160f;
        /// <summary>Extra angle between two nodes of different branches (degrees).</summary>
        public const float BranchGap = 6f;
        /// <summary>The limbs bend upward: a ring is squeezed toward the top by this share of its angle per ring.</summary>
        public const float Lift = 0.06f;
        /// <summary>A node sways to one side of its limb, then the other, by up to this angle (degrees).</summary>
        public const float Sway = 3f;
        /// <summary>A node sits up to this much nearer or further than its ring (reference units).</summary>
        public const float Wobble = 14f;
        /// <summary>Limits of the growth of the tree and steps of its search.</summary>
        public const float MaxGrowth = 3f;
        public const int GrowthSteps = 24;
        /// <summary>
        /// A root's connector (from the core's ring to the root) that passes closer than this to another node is counted
        /// in SkillTreeLayoutResult.StemCrossings (a stem that runs through a node reads as a link to it).
        /// </summary>
        public const float StemClearance = 70f;

        /// <summary>
        /// Nodes drawn next to their parent, on the same ring, instead of one ring further out. Empty since rule v2.10
        /// (it held the third level of the speed bonus while that line shared the Mobility branch).
        /// </summary>
        public static readonly IReadOnlyList<string> Beside = new string[0];

        /// <summary>
        /// The branches in the order they follow each other around the core, counter-clockwise from the foot of the
        /// tree (designer request of 2026-12-04; rule v2.13 for the 19 node tree): the Bonus branch at the bottom right,
        /// the two small branches of the right side (Protection, Consolidation), Expansion and Tactics at the top,
        /// Mobility on the left and Clash at the bottom left. No link joins two branches (the kill shield needs nothing).
        /// </summary>
        public static readonly IReadOnlyList<SkillBranch> Around = new[]
        {
            SkillBranch.Bonus, SkillBranch.Protection, SkillBranch.Consolidation, SkillBranch.Expansion, SkillBranch.Tactics,
            SkillBranch.Mobility, SkillBranch.Clash,
        };

        /// <summary>
        /// Designer request of 2026-12-04 (a tree shaped like a portrait rectangle, for a phone held upright): the small
        /// branches sit on the sides and the large ones grow up and down. The tree is turned so that the branches of
        /// RightSide and those of LeftSide face each other across the vertical line through the core; the Bonus branch
        /// then hangs at the bottom right, Clash at the bottom left, Expansion and Tactics at the top. Rule v2.13: on 19
        /// nodes Mobility (its two speeds, both roots) is the small branch of the left side and Tactics (4 nodes, two
        /// lines of two) one of the large ones.
        /// </summary>
        public static readonly IReadOnlyList<SkillBranch> RightSide = new[] { SkillBranch.Protection, SkillBranch.Consolidation };
        public static readonly IReadOnlyList<SkillBranch> LeftSide = new[] { SkillBranch.Mobility };

        /// <summary>
        /// The tree is taller than wide: a node straight above or under the core sits 1 + Tall times its ring's radius
        /// from it, a node level with the core at its ring's radius (rule v2.13: the stretch never brings a side node
        /// nearer the core; it was 1 + Tall / 2 and 1 - Tall / 2 with Tall 0.1 before).
        /// </summary>
        public const float Tall = 0.05f;

        /// <summary>
        /// Width over height of the tree area of a portrait phone (1080 x 1664 units): of the two ways of staggering the
        /// first crown, Compute keeps the one whose nodes fit the smaller box of this shape.
        /// </summary>
        public const float PortraitAspect = 0.65f;

        private const float Rad = (float)(Math.PI / 180.0);

        /// <summary>
        /// The side a branch grows toward, as a sign per axis: a corner (x -1 left or +1 right, y +1 up or -1 down), or
        /// (1, 0) and (-1, 0) for the branches that leave the core sideways (Protection and Consolidation to the right,
        /// Mobility to the left since rule v2.13). The Bonus branch grows down right, Tactics up left (rule v2.13). The
        /// drawn fallback of the core emblem and the colours of the core's ring use it; the real places of the branches
        /// are the layout's (Around).
        /// </summary>
        public static Vector2 Direction(SkillBranch branch)
        {
            switch (branch)
            {
                case SkillBranch.Mobility: return new Vector2(-1f, 0f);
                case SkillBranch.Expansion: return new Vector2(1f, 1f);
                case SkillBranch.Clash: return new Vector2(-1f, -1f);
                case SkillBranch.Protection: return new Vector2(1f, 0f);
                case SkillBranch.Consolidation: return new Vector2(1f, 0f);
                case SkillBranch.Tactics: return new Vector2(-1f, 1f);
                case SkillBranch.Bonus: return new Vector2(1f, -1f);
                default: return new Vector2(1f, -1f);
            }
        }

        /// <summary>True for a branch that leaves the core sideways (to the right or to the left) instead of toward a corner.</summary>
        public static bool IsSideBranch(SkillBranch branch) => branch == SkillBranch.Protection || branch == SkillBranch.Consolidation || branch == SkillBranch.Mobility;

        /// <summary>
        /// Rule v2.13 (19 nodes): which way the vertical lies from a branch in the order of Around (counter-clockwise
        /// from the foot). +1 when it comes later: the branches under the core that end at the foot, and the first half of
        /// the branches above the core. -1 when it came before: the branches under the core that start at the foot, and
        /// the second half of those above it. 0 for a side branch, the middle branch above the core, or a tree without
        /// side branches on both sides. Within a branch, the larger trees are packed toward the vertical.
        /// </summary>
        public static int Toward(SkillBranch branch)
        {
            int at = -1, rightFirst = -1, rightLast = -1, leftFirst = -1, leftLast = -1;
            for (int k = 0; k < Around.Count; k++)
            {
                if (Around[k] == branch) at = k;
                if (Contains(RightSide, Around[k]))
                {
                    if (rightFirst < 0) rightFirst = k;
                    rightLast = k;
                }
                if (Contains(LeftSide, Around[k]))
                {
                    if (leftFirst < 0) leftFirst = k;
                    leftLast = k;
                }
            }
            if (at < 0 || rightFirst < 0 || leftFirst <= rightLast || Contains(RightSide, branch) || Contains(LeftSide, branch)) return 0;
            if (at < rightFirst) return -1;
            if (at > leftLast) return 1;
            // Above the core: between the right side and the left side.
            int place = at - rightLast - 1, count = leftFirst - rightLast - 1;
            return 2 * place + 1 < count ? 1 : 2 * place + 1 > count ? -1 : 0;
        }

        private static bool Contains(IReadOnlyList<SkillBranch> branches, SkillBranch branch)
        {
            for (int k = 0; k < branches.Count; k++)
                if (branches[k] == branch) return true;
            return false;
        }

        /// <summary>The place of a branch around the core (its index in Around; a future branch comes after them).</summary>
        private static int Slot(SkillBranch branch)
        {
            for (int k = 0; k < Around.Count; k++)
                if (Around[k] == branch) return k;
            return Around.Count + Mathf.Abs((int)branch);
        }

        /// <summary>
        /// Lays the nodes out. The layout does not depend on the rectangle: viewWidth and viewHeight only tell whether the
        /// content fits it (Fits). Never throws on odd data: an unknown prerequisite is ignored and a prerequisite cycle
        /// is cut.
        /// </summary>
        public static SkillTreeLayoutResult Compute(IReadOnlyList<SkillNode> nodes, float viewWidth, float viewHeight)
        {
            var result = new SkillTreeLayoutResult();
            int n = nodes != null ? nodes.Count : 0;

            // Structure: parent (first prerequisite of the same branch), ring, the trees that hang from the core.
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < n; i++)
                if (nodes[i] != null && nodes[i].Id != null) index[nodes[i].Id] = i;
            var slot = new int[n];
            var parent = new int[n];
            var anchor = new int[n];
            int slots = Around.Count;
            for (int i = 0; i < n; i++)
            {
                slot[i] = nodes[i] != null ? Slot(nodes[i].Branch) : 0;
                if (slot[i] + 1 > slots) slots = slot[i] + 1;
                parent[i] = -1;
                anchor[i] = -1;
            }
            for (int i = 0; i < n; i++)
            {
                IReadOnlyList<string> requires = nodes[i] != null ? nodes[i].Requires : null;
                for (int r = 0; requires != null && r < requires.Count && parent[i] < 0; r++)
                {
                    if (requires[r] != null && index.TryGetValue(requires[r], out int p) && p != i && slot[p] == slot[i]) parent[i] = p;
                }
            }
            for (int i = 0; i < n; i++)
            {
                // A parent chain longer than the node count is a cycle: the node hangs from the core.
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
                if (parent[i] < 0 || parent[parent[i]] < 0 || nodes[i] == null || !IsBeside(nodes[i].Id)) continue;
                anchor[i] = parent[i];
                parent[i] = parent[parent[i]];
            }
            // Links to another branch: the node goes on the side of its branch that faces the other one (+1: the other
            // branch comes next counter-clockwise, -1: it comes before), and so does the node at the other end.
            var pull = new int[n];
            for (int i = 0; i < n; i++)
            {
                IReadOnlyList<string> requires = nodes[i] != null ? nodes[i].Requires : null;
                for (int r = 0; requires != null && r < requires.Count; r++)
                {
                    if (requires[r] == null || !index.TryGetValue(requires[r], out int p) || p == i || slot[p] == slot[i]) continue;
                    int ahead = ((slot[p] - slot[i]) % slots + slots) % slots;
                    int side = ahead * 2 <= slots ? 1 : -1;
                    pull[i] += side;
                    pull[p] -= side;
                }
            }
            var depth = new int[n];
            var children = new List<int>[n];
            var subtree = new List<int>[n];
            var subPull = new int[n];
            for (int i = 0; i < n; i++)
            {
                children[i] = new List<int>();
                subtree[i] = new List<int>();
            }
            for (int i = 0; i < n; i++)
            {
                if (parent[i] >= 0) children[parent[i]].Add(i);
                int d = 0;
                for (int p = i, guard = 0; p >= 0 && guard <= n; p = parent[p], guard++)
                {
                    d++;
                    subtree[p].Add(i);
                    subPull[p] += pull[i];
                }
                depth[i] = d;
            }
            Comparison<int> order = (a, b) => subPull[a] != subPull[b] ? subPull[a].CompareTo(subPull[b]) : a.CompareTo(b);
            for (int i = 0; i < n; i++)
            {
                List<int> kids = children[i];
                kids.Sort(order);
                // A Beside node right after its anchor.
                for (int k = 0; k < kids.Count; k++)
                {
                    int c = kids[k];
                    if (anchor[c] < 0) continue;
                    int at = kids.IndexOf(anchor[c]);
                    if (at < 0 || at == k - 1) continue;
                    kids.RemoveAt(k);
                    if (at > k) at--;
                    kids.Insert(at + 1, c);
                }
            }
            // The trees that hang from the core, in the order they follow each other around it.
            var sequence = new List<int>();
            for (int i = 0; i < n; i++)
                if (parent[i] < 0) sequence.Add(i);
            // Rule v2.13 (19 nodes): within a branch above or under the core, the larger trees go nearer the vertical, so
            // the deep lines grow up or down instead of out to the sides (Toward).
            sequence.Sort((a, b) =>
            {
                if (slot[a] != slot[b]) return slot[a].CompareTo(slot[b]);
                if (subPull[a] != subPull[b]) return subPull[a].CompareTo(subPull[b]);
                int toward = nodes[a] != null ? Toward(nodes[a].Branch) : 0;
                if (toward != 0 && subtree[a].Count != subtree[b].Count) return toward * subtree[a].Count.CompareTo(subtree[b].Count);
                return a.CompareTo(b);
            });

            // Both ways of staggering the first crown are tried; the tree that needs the smaller portrait box wins (the
            // box of PortraitAspect that holds every node; it was the smaller radius before rule v2.13).
            var solver = new Solver(n, slot, depth, children, subtree, sequence);
            Vector2[] local = null;
            float growth = 1f, best = float.MaxValue;
            for (int parity = 0; parity < 2 && n > 0; parity++)
            {
                Vector2[] tried = solver.Place(parity, nodes, out float grown);
                Vector2 low = Vector2.zero, high = Vector2.zero;
                for (int i = 0; i < n; i++)
                {
                    low = Vector2.Min(low, tried[i]);
                    high = Vector2.Max(high, tried[i]);
                }
                float box = Mathf.Max((high.x - low.x) / PortraitAspect, high.y - low.y);
                if (local != null && box >= best - 1f) continue;
                local = tried;
                growth = grown;
                best = box;
            }
            if (local == null) local = new Vector2[0];

            // The box around the tree: the nodes and the core emblem.
            var min = new Vector2(-FirstRing * 0.5f, -FirstRing * 0.5f);
            var max = new Vector2(FirstRing * 0.5f, FirstRing * 0.5f);
            for (int i = 0; i < n; i++)
            {
                min = Vector2.Min(min, local[i]);
                max = Vector2.Max(max, local[i]);
            }
            var margin = new Vector2(EdgeMargin, EdgeMargin);
            result.ContentSize = max - min + 2f * margin;
            result.Core = margin - min;
            result.Growth = growth;
            result.Fits = result.ContentSize.x <= Mathf.Max(1f, viewWidth) + 0.5f && result.ContentSize.y <= Mathf.Max(1f, viewHeight) + 0.5f;
            for (int i = 0; i < n; i++)
            {
                if (nodes[i] == null || nodes[i].Id == null) continue;
                result.Positions[nodes[i].Id] = result.Core + local[i];
                result.Rings[nodes[i].Id] = depth[i];
                float away = local[i].magnitude;
                if (away > result.Radius) result.Radius = away;
                if (depth[i] == 1 && away > result.CrownRadius) result.CrownRadius = away;
            }
            for (int i = 0; i < n; i++)
                if (parent[i] < 0 && StemCrosses(local[i], i, local)) result.StemCrossings++;
            return result;
        }

        /// <summary>The polar packing of one Compute.</summary>
        private sealed class Solver
        {
            private readonly int n;
            private readonly int[] slot, depth;
            private readonly List<int>[] children, subtree;
            private readonly List<int> sequence;
            private readonly float[] angle, radius, offset;
            private float growth = 1f, low, high;

            public Solver(int n, int[] slot, int[] depth, List<int>[] children, List<int>[] subtree, List<int> sequence)
            {
                this.n = n;
                this.slot = slot;
                this.depth = depth;
                this.children = children;
                this.subtree = subtree;
                this.sequence = sequence;
                angle = new float[n];
                radius = new float[n];
                offset = new float[n];
            }

            /// <summary>
            /// The position of every node from the core, for one way of staggering the first crown (parity 0 or 1), and
            /// how much the tree grew.
            /// </summary>
            public Vector2[] Place(int parity, IReadOnlyList<SkillNode> nodes, out float grown)
            {
                for (int k = 0; k < sequence.Count; k++)
                {
                    float push = ((k + parity) & 1) == 1 ? Stagger * RingStep : 0f;
                    List<int> ids = subtree[sequence[k]];
                    for (int m = 0; m < ids.Count; m++) offset[ids[m]] = push;
                }
                // The smallest growth that lets the whole tree fit in one turn.
                float fits = 1f;
                Pack(fits);
                if (high - low > 360f)
                {
                    float tooSmall = 1f;
                    fits = MaxGrowth;
                    for (int step = 0; step < GrowthSteps; step++)
                    {
                        float middle = 0.5f * (tooSmall + fits);
                        Pack(middle);
                        if (high - low > 360f) tooSmall = middle;
                        else fits = middle;
                    }
                    Pack(fits);
                }
                // Room left: the angles are spread over the whole turn (never squeezed).
                float spread = Mathf.Max(1f, 360f / Mathf.Max(1f, high - low));
                float top = TopAngle(nodes, spread);
                var at = new Vector2[n];
                for (int i = 0; i < n; i++)
                {
                    // The angle from straight up, negative on the right side: the packing goes counter-clockwise, and
                    // the tree is turned so that the side branches face each other (TopAngle).
                    float up = Mathf.DeltaAngle(top, (angle[i] - low) * spread);
                    float ring = (radius[i] / growth - FirstRing) / RingStep;
                    // The limbs bend toward the vertical: upward in the upper half, downward in the lower one.
                    float bend = 1f - Lift * ring;
                    if (Mathf.Abs(up) <= 90f) up *= bend;
                    else up = (up > 0f ? 1f : -1f) * (180f - (180f - Mathf.Abs(up)) * bend);
                    Hash(nodes[i] != null ? nodes[i].Id : null, out float h0, out float h1);
                    up += Sway * ((depth[i] & 1) == 1 ? 1f : -1f) * (up > 0f ? 1f : -1f) * (0.5f + 0.5f * h0);
                    float r = radius[i] + Wobble * (h1 * 2f - 1f);
                    float upright = Mathf.Cos(up * Rad);
                    r *= 1f + Tall * upright * upright;
                    float turn = (90f + up) * Rad;
                    at[i] = new Vector2(r * Mathf.Cos(turn), r * Mathf.Sin(turn));
                }
                // The sway and the wobble may bring two nodes a little closer: the tree grows until MinSpacing holds.
                float closest = float.MaxValue;
                for (int a = 0; a < n; a++)
                    for (int b = a + 1; b < n; b++) closest = Mathf.Min(closest, (at[a] - at[b]).magnitude);
                float more = closest < MinSpacing && closest > 1e-3f ? MinSpacing / closest : 1f;
                if (more > 1f)
                    for (int i = 0; i < n; i++) at[i] *= more;
                grown = fits * more;
                return at;
            }

            /// <summary>
            /// The packed angle (after the spread) that points straight up: halfway, counter-clockwise, from the trees of
            /// the RightSide branches to those of the LeftSide branches, so both sit level with the core, facing each
            /// other. Without one of the two groups: the packing starts at the foot of the tree, as before 2026-12-04.
            /// </summary>
            private float TopAngle(IReadOnlyList<SkillNode> nodes, float spread)
            {
                float right = 0f, left = 0f;
                int rights = 0, lefts = 0;
                for (int k = 0; k < sequence.Count; k++)
                {
                    int i = sequence[k];
                    if (nodes[i] == null) continue;
                    float a = (angle[i] - low) * spread;
                    if (Holds(RightSide, nodes[i].Branch))
                    {
                        right += a;
                        rights++;
                    }
                    else if (Holds(LeftSide, nodes[i].Branch))
                    {
                        left += a;
                        lefts++;
                    }
                }
                if (rights == 0 || lefts == 0) return 180f;
                right /= rights;
                left /= lefts;
                return right + 0.5f * Mathf.Repeat(left - right, 360f);
            }

            private static bool Holds(IReadOnlyList<SkillBranch> branches, SkillBranch branch)
            {
                for (int k = 0; k < branches.Count; k++)
                    if (branches[k] == branch) return true;
                return false;
            }

            /// <summary>The angle of every node (degrees, any origin) for that growth, and the span they take with the margins of the foot.</summary>
            private void Pack(float grow)
            {
                growth = grow;
                for (int i = 0; i < n; i++) radius[i] = grow * (FirstRing + offset[i] + (depth[i] - 1) * RingStep);
                for (int k = 0; k < sequence.Count; k++) Build(sequence[k]);
                SideBySide(sequence);
                low = float.MaxValue;
                high = float.MinValue;
                for (int i = 0; i < n; i++)
                {
                    float margin = Mathf.Asin(Mathf.Min(1f, FootClear / Mathf.Max(1f, radius[i]))) / Rad;
                    low = Mathf.Min(low, angle[i] - margin);
                    high = Mathf.Max(high, angle[i] + margin);
                }
            }

            /// <summary>The angles of a node's subtree, from the first of its descendants: the children side by side, the node in their middle.</summary>
            private void Build(int i)
            {
                List<int> kids = children[i];
                for (int k = 0; k < kids.Count; k++) Build(kids[k]);
                SideBySide(kids);
                angle[i] = kids.Count > 0 ? 0.5f * (angle[kids[0]] + angle[kids[kids.Count - 1]]) : 0f;
            }

            /// <summary>Sets the subtrees of 'heads' one after the other, each as close to the previous ones as Separation allows.</summary>
            private void SideBySide(List<int> heads)
            {
                if (heads.Count < 2) return;
                var placed = new List<int>(subtree[heads[0]]);
                for (int h = 1; h < heads.Count; h++)
                {
                    List<int> block = subtree[heads[h]];
                    float shift = float.MinValue;
                    for (int a = 0; a < placed.Count; a++)
                        for (int b = 0; b < block.Count; b++)
                            shift = Mathf.Max(shift, angle[placed[a]] - angle[block[b]] + Separation(placed[a], block[b]));
                    for (int b = 0; b < block.Count; b++) angle[block[b]] += shift;
                    placed.AddRange(block);
                }
            }

            /// <summary>
            /// The angle (degrees) two nodes must keep between them to stay Spacing apart: the chord between their two
            /// rings (0 when the rings themselves are that far apart), counted before the lift squeezes the outer rings,
            /// plus BranchGap between two branches.
            /// </summary>
            private float Separation(int a, int b)
            {
                float ra = radius[a], rb = radius[b];
                if (Mathf.Abs(ra - rb) >= Spacing) return 0f;
                float cos = (ra * ra + rb * rb - Spacing * Spacing) / (2f * ra * rb);
                float ring = (Mathf.Max(ra, rb) / growth - FirstRing) / RingStep;
                float apart = Mathf.Acos(Mathf.Clamp(cos, -1f, 1f)) / Rad / Mathf.Max(0.3f, 1f - Lift * ring);
                return apart + (slot[a] != slot[b] ? BranchGap : 0f);
            }
        }

        /// <summary>Two steady numbers in [0, 1] from a node id (FNV-1a): the same tree always sways the same way.</summary>
        private static void Hash(string id, out float first, out float second)
        {
            uint h = 2166136261u;
            for (int k = 0; id != null && k < id.Length; k++)
            {
                unchecked
                {
                    h = (h ^ (byte)id[k]) * 16777619u;
                }
            }
            first = (h & 0xFFFFu) / 65535f;
            second = ((h >> 16) & 0xFFFFu) / 65535f;
        }

        /// <summary>
        /// True when the straight connector from the core's ring (FirstRing / 2 from the core) to a root at 'rootAt'
        /// passes closer than StemClearance to the centre of another node ('self' skipped; positions from the core).
        /// </summary>
        private static bool StemCrosses(Vector2 rootAt, int self, Vector2[] at)
        {
            float length = rootAt.magnitude;
            if (length < 1e-3f) return false;
            Vector2 dir = rootAt / length;
            float from = FirstRing * 0.5f;
            for (int b = 0; b < at.Length; b++)
            {
                if (b == self) continue;
                Vector2 p = at[b];
                float along = Vector2.Dot(p, dir);
                if (along < from || along > length) continue;
                float off = Mathf.Abs(p.x * dir.y - p.y * dir.x);
                if (off < StemClearance) return true;
            }
            return false;
        }

        private static bool IsBeside(string id)
        {
            for (int k = 0; k < Beside.Count; k++)
            {
                if (string.Equals(Beside[k], id, StringComparison.Ordinal)) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// The shapes of the connectors of the tree (pure geometry): the limbs and the vines between two branches. Every
    /// point is in content units, like SkillTreeLayoutResult.Positions.
    /// </summary>
    public static class SkillTreeLimbs
    {
        /// <summary>
        /// Shape of a limb: how much it leans outward when it leaves and when it arrives (0: a straight line), and the
        /// length of its Bezier handles as a share of the distance between its two ends.
        /// </summary>
        public const float Bend = 1.1f, Handle = 0.42f;
        /// <summary>Every limb is also a slight S: its two ends are turned by this angle (degrees), mirrored left and right.</summary>
        public const float Wave = 13f;
        /// <summary>"Outward" is also a little upward: the limbs rise as they grow.</summary>
        public const float Rise = 0.3f;
        /// <summary>A limb is this much thinner where it ends than where it starts (share of its width).</summary>
        public const float Taper = 0.2f;
        /// <summary>A link between two branches whose ends are at least this far apart around the core (degrees) hangs around it as a vine.</summary>
        public const float VineFrom = 30f;
        /// <summary>Width of a vine, as a share of the width of a limb of the third ring.</summary>
        public const float VineWidth = 0.8f;

        /// <summary>
        /// Designer request of 2026-12-04: the limb that leaves the core is the thicker the more skills hang from it.
        /// A limb with a single skill is TrunkThin times the usual width, each further skill adds TrunkPerSkill, up to
        /// TrunkMax. Rule v2.13: a limb carries 1 to 4 nodes now (the Bonus limb 4, the arc limb 3), so each adds 0.22
        /// (0.13 when the Bonus limb carried 9): 0.8, 1.02, 1.24, 1.46.
        /// </summary>
        public const float TrunkThin = 0.8f, TrunkPerSkill = 0.22f, TrunkMax = 1.9f;

        /// <summary>The width factor of the limb from the core to a node that carries that many skills (itself included).</summary>
        public static float TrunkScale(int skills)
        {
            return Mathf.Min(TrunkMax, TrunkThin + TrunkPerSkill * Mathf.Max(0, skills - 1));
        }

        /// <summary>The style of the limbs of a branch (designer request of 2026-12-04: more than a colour per branch).</summary>
        public static SkillTreeLimbStyle StyleOf(SkillBranch branch)
        {
            switch (branch)
            {
                case SkillBranch.Mobility: return SkillTreeLimbStyle.Sleek;
                case SkillBranch.Expansion: return SkillTreeLimbStyle.Vine;
                case SkillBranch.Clash: return SkillTreeLimbStyle.Thorn;
                case SkillBranch.Tactics: return SkillTreeLimbStyle.Braid;
                case SkillBranch.Protection: return SkillTreeLimbStyle.Plates;
                case SkillBranch.Bonus: return SkillTreeLimbStyle.Rails;
                case SkillBranch.Consolidation: return SkillTreeLimbStyle.Drop;
                default: return SkillTreeLimbStyle.Plain;
            }
        }

        /// <summary>How many times wider than a limb of the third ring the limb that reaches a node of that ring is.</summary>
        public static float Width(int ring)
        {
            return ring <= 1 ? 1.45f : ring == 2 ? 1.2f : ring == 3 ? 1f : 0.88f;
        }

        /// <summary>The direction a limb grows at 'at': away from the core and a little upward.</summary>
        public static Vector2 Outward(Vector2 core, Vector2 at)
        {
            Vector2 away = at - core;
            if (away.sqrMagnitude < 1e-6f) return Vector2.up;
            return (away.normalized + new Vector2(0f, Rise)).normalized;
        }

        /// <summary>
        /// The direction of a limb's end: its chord leaning toward 'outward'. The lean fades when the chord runs against
        /// it, so it never makes a loop.
        /// </summary>
        public static Vector2 Lean(Vector2 chord, Vector2 outward)
        {
            float along = Mathf.Clamp01(Vector2.Dot(chord, outward));
            return (chord + outward * (Bend * Mathf.Lerp(0.35f, 1f, along))).normalized;
        }

        private static Vector2 Turn(Vector2 v, float degrees)
        {
            float a = degrees * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        /// <summary>The S of a limb turns one way on the left half of the tree and the other way on the right half.</summary>
        private static float WaveOf(Vector2 core, Vector2 end) => end.x >= core.x ? -Wave : Wave;

        /// <summary>
        /// The limb from the ring of the core emblem to a node that hangs from it: it leaves the ring at 'start' along
        /// 'leave' (the limbs of one branch leave from the same point, as one bough that forks) and reaches the node
        /// leaning outward. False when the two ends are on top of each other.
        /// </summary>
        public static bool FromCore(Vector2 core, Vector2 start, Vector2 leave, Vector2 end, out Vector2 p1, out Vector2 p2)
        {
            p1 = start;
            p2 = end;
            Vector2 delta = end - start;
            float distance = delta.magnitude;
            if (!(distance > 1f)) return false;
            Vector2 arrive = Turn(Lean(delta / distance, Outward(core, end)), WaveOf(core, end));
            p1 = start + leave * (distance * Handle);
            p2 = end - arrive * (distance * Handle);
            return true;
        }

        /// <summary>The limb from a node to one of its children. False when the two ends are on top of each other.</summary>
        public static bool Between(Vector2 core, Vector2 start, Vector2 end, out Vector2 p1, out Vector2 p2)
        {
            p1 = start;
            p2 = end;
            Vector2 delta = end - start;
            float distance = delta.magnitude;
            if (!(distance > 1f)) return false;
            Vector2 chord = delta / distance;
            float wave = WaveOf(core, end);
            Vector2 leave = Turn(Lean(chord, Outward(core, start)), wave);
            Vector2 arrive = Turn(Lean(chord, Outward(core, end)), wave);
            p1 = start + leave * (distance * Handle);
            p2 = end - arrive * (distance * Handle);
            return true;
        }

        /// <summary>
        /// A link between two branches: an arc around the core, the short way round, like a vine hung between two limbs.
        /// False when its two ends are less than VineFrom degrees apart around the core (an ordinary limb then).
        /// </summary>
        public static bool Vine(Vector2 core, Vector2 start, Vector2 end, out Vector2 p1, out Vector2 p2)
        {
            p1 = start;
            p2 = end;
            Vector2 a = start - core, b = end - core;
            if (a.sqrMagnitude < 1f || b.sqrMagnitude < 1f) return false;
            float from = Mathf.Atan2(a.y, a.x), to = Mathf.Atan2(b.y, b.x);
            float sweep = Mathf.Repeat(to - from + Mathf.PI, 2f * Mathf.PI) - Mathf.PI;
            if (Mathf.Abs(sweep) < VineFrom * Mathf.Deg2Rad) return false;
            float side = sweep > 0f ? 1f : -1f;
            // The handles of the Bezier curve that best follows an arc of that angle and of the mean radius.
            float handle = 4f / 3f * Mathf.Tan(Mathf.Abs(sweep) * 0.25f) * 0.5f * (a.magnitude + b.magnitude);
            p1 = start + new Vector2(-Mathf.Sin(from), Mathf.Cos(from)) * (side * handle);
            p2 = end - new Vector2(-Mathf.Sin(to), Mathf.Cos(to)) * (side * handle);
            return true;
        }
    }
}
