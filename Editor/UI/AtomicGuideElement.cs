using AtomicWorkbench.Core;
using AtomicWorkbench.Settings;
using UnityEngine;
using UnityEngine.UIElements;

namespace AtomicWorkbench.UI
{
    /// <summary>
    /// Ultra-thin (1px) short Unity-native blue (#2C5D87) crosshair guide shown while dragging,
    /// matching the Inspector active-tab accent bar without any floating snap/ratio popups.
    /// </summary>
    internal sealed class AtomicGuideElement : VisualElement
    {
        public const string ElementName = "atomic-workbench-guide";

        // Exact sampled color of Unity's active Inspector tab accent bar (#2C5D87)
        private static readonly Color HairlineBlue = new Color(44f / 255f, 93f / 255f, 135f / 255f, 1f);
        private const float LineThickness = 1f;

        private readonly object m_DockArea;
        private readonly VisualElement m_VLine;
        private readonly VisualElement m_HLine;

        public AtomicGuideElement(object dockArea)
        {
            name = ElementName;
            m_DockArea = dockArea;

            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0f;
            style.right = 0f;
            style.top = 0f;
            style.bottom = 0f;
            style.overflow = Overflow.Hidden;

            m_VLine = new VisualElement { pickingMode = PickingMode.Ignore };
            m_VLine.style.position = Position.Absolute;
            m_VLine.style.width = LineThickness;
            m_VLine.style.backgroundColor = HairlineBlue;
            Add(m_VLine);

            m_HLine = new VisualElement { pickingMode = PickingMode.Ignore };
            m_HLine.style.position = Position.Absolute;
            m_HLine.style.height = LineThickness;
            m_HLine.style.backgroundColor = HairlineBlue;
            Add(m_HLine);
        }

        public void UpdateGuide(SnapResult snap)
        {
            if (!UnityLayoutBridge.IsAlive(m_DockArea)) return;
            Rect dockRect = UnityLayoutBridge.GetViewScreenPosition(m_DockArea);

            float localX = snap.Point.x - dockRect.xMin;
            float localY = snap.Point.y - dockRect.yMin;
            float halfLen = AtomicWorkbenchSettings.GuideLineLength * 0.5f;

            // Short vertical hairline centered at localY
            float vStart = Mathf.Max(0f, localY - halfLen);
            float vEnd = Mathf.Min(dockRect.height, localY + halfLen);
            bool showV = localX >= -2f && localX <= dockRect.width + 2f && (vEnd - vStart) > 0.5f;
            m_VLine.style.display = showV ? DisplayStyle.Flex : DisplayStyle.None;
            if (showV)
            {
                m_VLine.style.left = Mathf.Clamp(Mathf.Round(localX) - LineThickness * 0.5f, 0f, Mathf.Max(0f, dockRect.width - LineThickness));
                m_VLine.style.top = vStart;
                m_VLine.style.height = vEnd - vStart;
            }

            // Short horizontal hairline centered at localX
            float hStart = Mathf.Max(0f, localX - halfLen);
            float hEnd = Mathf.Min(dockRect.width, localX + halfLen);
            bool showH = localY >= -2f && localY <= dockRect.height + 2f && (hEnd - hStart) > 0.5f;
            m_HLine.style.display = showH ? DisplayStyle.Flex : DisplayStyle.None;
            if (showH)
            {
                m_HLine.style.top = Mathf.Clamp(Mathf.Round(localY) - LineThickness * 0.5f, 0f, Mathf.Max(0f, dockRect.height - LineThickness));
                m_HLine.style.left = hStart;
                m_HLine.style.width = hEnd - hStart;
            }
        }
    }
}
