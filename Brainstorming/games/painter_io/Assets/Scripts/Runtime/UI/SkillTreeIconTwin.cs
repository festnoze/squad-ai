// Skill tree screen: a node that shows its picture twice (SkillTreeArt.NodeIconCopies, the bomb spawn rate node: "more
// bombs"). The node view tints only its front copy (SkillTreeNodeView.Refresh dims a locked node's icon); this keeps the
// back copy in the same tint.
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public sealed class SkillTreeIconTwin : MonoBehaviour
    {
        /// <summary>The copy behind, tinted like the Graphic on this object.</summary>
        public Graphic Back;

        private Graphic front;

        private void LateUpdate()
        {
            if (front == null) front = GetComponent<Graphic>();
            if (front != null && Back != null && Back.color != front.color) Back.color = front.color;
        }
    }
}
