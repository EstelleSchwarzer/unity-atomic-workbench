using AtomicWorkbench.Core;
using AtomicWorkbench.Settings;
using UnityEngine;
using UnityEngine.UIElements;

namespace AtomicWorkbench.UI
{
    internal enum HandleVisualState
    {
        Idle,
        Hover,
        Dragging,
        Focused
    }

    /// <summary>
    /// One pane's interactive corner/edge slice of the Atomic Workbench handle,
    /// injected into a DockArea's visualTree. All sibling slices align to the exact
    /// same screen-space intersection coordinate so they fuse seamlessly into one orb.
    /// When ShowOrb is disabled, the visual orb is completely hidden (even while dragging)
    /// while the hit area & 4-way cursor stay fully active.
    /// </summary>
    internal sealed class AtomicHandleElement : VisualElement
    {
        public const string ElementName = "atomic-workbench-handle";

        private static Texture2D s_MoveCursorTex;

        private readonly VisualElement m_Orb;
        private readonly VisualElement m_CrossH;
        private readonly VisualElement m_CrossV;
        private readonly VisualElement m_CenterDot;

        public LayoutIntersection Intersection { get; }
        public DockAttachment Attachment { get; private set; }
        public float HitRadius { get; private set; }

        public AtomicHandleElement(LayoutIntersection intersection, DockAttachment attachment, float radius)
        {
            name = ElementName;
            Intersection = intersection;
            Attachment = attachment;
            HitRadius = radius;

            pickingMode = PickingMode.Position;
            style.position = Position.Absolute;
            style.overflow = Overflow.Hidden;
            style.backgroundColor = Color.clear;

            Texture2D cursorTex = GetOrCreateMoveCursor();
            if (cursorTex != null)
            {
                style.cursor = new UnityEngine.UIElements.Cursor
                {
                    texture = cursorTex,
                    hotspot = new Vector2(cursorTex.width * 0.5f, cursorTex.height * 0.5f)
                };
            }

            m_Orb = new VisualElement { pickingMode = PickingMode.Ignore };
            m_Orb.style.position = Position.Absolute;
            m_Orb.style.alignItems = Align.Center;
            m_Orb.style.justifyContent = Justify.Center;

            m_CrossH = new VisualElement { pickingMode = PickingMode.Ignore };
            m_CrossH.style.position = Position.Absolute;
            m_CrossH.style.borderTopLeftRadius = 1f;
            m_CrossH.style.borderTopRightRadius = 1f;
            m_CrossH.style.borderBottomLeftRadius = 1f;
            m_CrossH.style.borderBottomRightRadius = 1f;

            m_CrossV = new VisualElement { pickingMode = PickingMode.Ignore };
            m_CrossV.style.position = Position.Absolute;
            m_CrossV.style.borderTopLeftRadius = 1f;
            m_CrossV.style.borderTopRightRadius = 1f;
            m_CrossV.style.borderBottomLeftRadius = 1f;
            m_CrossV.style.borderBottomRightRadius = 1f;

            m_CenterDot = new VisualElement { pickingMode = PickingMode.Ignore };
            m_CenterDot.style.position = Position.Absolute;

            m_Orb.Add(m_CrossH);
            m_Orb.Add(m_CrossV);
            m_Orb.Add(m_CenterDot);
            Add(m_Orb);

            ApplyGeometry(attachment, radius);
            ApplyVisualState(HandleVisualState.Idle, false);
        }

        public void ApplyGeometry(DockAttachment attachment, float radius)
        {
            Attachment = attachment;
            HitRadius = Mathf.Clamp(radius, 8f, 24f);

            float diameter = HitRadius * 2f;

            m_Orb.style.width = diameter;
            m_Orb.style.height = diameter;
            m_Orb.style.borderTopLeftRadius = HitRadius;
            m_Orb.style.borderTopRightRadius = HitRadius;
            m_Orb.style.borderBottomLeftRadius = HitRadius;
            m_Orb.style.borderBottomRightRadius = HitRadius;

            float barLen = Mathf.Round(diameter * 0.46f);
            float barThick = 2f;
            m_CrossH.style.width = barLen;
            m_CrossH.style.height = barThick;
            m_CrossH.style.left = (diameter - barLen) * 0.5f;
            m_CrossH.style.top = (diameter - barThick) * 0.5f;

            m_CrossV.style.width = barThick;
            m_CrossV.style.height = barLen;
            m_CrossV.style.left = (diameter - barThick) * 0.5f;
            m_CrossV.style.top = (diameter - barLen) * 0.5f;

            float dotSize = 4f;
            m_CenterDot.style.width = dotSize;
            m_CenterDot.style.height = dotSize;
            m_CenterDot.style.borderTopLeftRadius = dotSize * 0.5f;
            m_CenterDot.style.borderTopRightRadius = dotSize * 0.5f;
            m_CenterDot.style.borderBottomLeftRadius = dotSize * 0.5f;
            m_CenterDot.style.borderBottomRightRadius = dotSize * 0.5f;
            m_CenterDot.style.left = (diameter - dotSize) * 0.5f;
            m_CenterDot.style.top = (diameter - dotSize) * 0.5f;

            PositionForScreenPoint(Intersection.ScreenPoint);
        }

        /// <summary>
        /// Aligns both the hit box and the orb center to the exact screen-space intersection point
        /// relative to this DockArea, guaranteeing sub-pixel alignment across all adjacent panes.
        /// </summary>
        public void PositionForScreenPoint(Vector2 screenPoint)
        {
            if (!UnityLayoutBridge.IsAlive(Attachment.DockArea)) return;
            Rect dockRect = UnityLayoutBridge.GetViewScreenPosition(Attachment.DockArea);

            float localX = screenPoint.x - dockRect.xMin;
            float localY = screenPoint.y - dockRect.yMin;
            float hitPad = HitRadius + 3f;

            float x0 = Mathf.Clamp(localX - hitPad, 0f, dockRect.width);
            float x1 = Mathf.Clamp(localX + hitPad, 0f, dockRect.width);
            float y0 = Mathf.Clamp(localY - hitPad, 0f, dockRect.height);
            float y1 = Mathf.Clamp(localY + hitPad, 0f, dockRect.height);

            style.right = StyleKeyword.Auto;
            style.bottom = StyleKeyword.Auto;
            style.left = x0;
            style.top = y0;
            style.width = Mathf.Max(0f, x1 - x0);
            style.height = Mathf.Max(0f, y1 - y0);

            // Center the full orb exactly at (localX, localY) regardless of clipping bounds
            m_Orb.style.left = (localX - x0) - HitRadius;
            m_Orb.style.top = (localY - y0) - HitRadius;
        }

        public bool ContainsDockLocalPoint(Vector2 dockLocalPoint)
        {
            if (!UnityLayoutBridge.IsAlive(Attachment.DockArea)) return false;
            Rect r = UnityLayoutBridge.GetViewScreenPosition(Attachment.DockArea);
            Vector2 center = Intersection.ScreenPoint - r.position;
            float hitPad = HitRadius + 4f;
            return Vector2.SqrMagnitude(dockLocalPoint - center) <= hitPad * hitPad;
        }

        public void ApplyVisualState(HandleVisualState state, bool altHeld)
        {
            HandleVisibilityMode mode = AtomicWorkbenchSettings.VisibilityMode;
            bool active = state == HandleVisualState.Hover || state == HandleVisualState.Dragging;

            // AltKeyOnly disables picking unless Alt is held or actively dragging
            if (mode == HandleVisibilityMode.AltKeyOnly && !altHeld && !active)
            {
                pickingMode = PickingMode.Ignore;
                m_Orb.style.display = DisplayStyle.None;
                return;
            }

            pickingMode = PickingMode.Position;

            // User toggle: completely hide the circular orb in ALL states (idle, hover, dragging, focused)
            if (!AtomicWorkbenchSettings.ShowOrb)
            {
                m_Orb.style.display = DisplayStyle.None;
                return;
            }

            m_Orb.style.display = DisplayStyle.Flex;

            Color bg;
            Color border;
            Color icon;
            float opacity;
            float borderWidth;

            switch (state)
            {
                case HandleVisualState.Dragging:
                    bg = new Color(0.17f, 0.36f, 0.53f, 0.94f);
                    border = new Color(0.55f, 0.78f, 0.96f, 1f);
                    icon = Color.white;
                    opacity = 1f;
                    borderWidth = 1.5f;
                    break;

                case HandleVisualState.Hover:
                    bg = new Color(0.17f, 0.36f, 0.53f, 0.88f);
                    border = new Color(0.55f, 0.78f, 0.96f, 0.96f);
                    icon = Color.white;
                    opacity = 1f;
                    borderWidth = 1.5f;
                    break;

                case HandleVisualState.Focused:
                    bg = new Color(0.13f, 0.72f, 0.56f, 0.75f);
                    border = new Color(0.72f, 0.98f, 0.88f, 0.9f);
                    icon = Color.white;
                    opacity = mode == HandleVisibilityMode.HoverOnly && !altHeld ? 0.25f : 0.85f;
                    borderWidth = 1.5f;
                    break;

                default: // Idle
                    bg = new Color(0.14f, 0.16f, 0.21f, 0.82f);
                    border = new Color(0.32f, 0.56f, 0.78f, 0.8f);
                    icon = new Color(0.82f, 0.92f, 1f, 0.9f);
                    opacity = mode == HandleVisibilityMode.HoverOnly && !altHeld
                        ? 0.01f
                        : AtomicWorkbenchSettings.IdleOpacity;
                    borderWidth = 1.5f;
                    break;
            }

            m_Orb.style.opacity = opacity;
            m_Orb.style.backgroundColor = bg;
            m_Orb.style.borderTopColor = border;
            m_Orb.style.borderBottomColor = border;
            m_Orb.style.borderLeftColor = border;
            m_Orb.style.borderRightColor = border;
            m_Orb.style.borderTopWidth = borderWidth;
            m_Orb.style.borderBottomWidth = borderWidth;
            m_Orb.style.borderLeftWidth = borderWidth;
            m_Orb.style.borderRightWidth = borderWidth;

            m_CrossH.style.backgroundColor = icon;
            m_CrossV.style.backgroundColor = icon;
            m_CenterDot.style.backgroundColor = icon;
        }

        private static Texture2D GetOrCreateMoveCursor()
        {
            if (s_MoveCursorTex != null) return s_MoveCursorTex;

            const int size = 24;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color[size * size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.clear;

            int c = size / 2;
            Color fill = Color.white;
            Color outline = new Color(0.06f, 0.08f, 0.12f, 0.95f);

            void Plot(int x, int y, Color col)
            {
                if (x >= 0 && x < size && y >= 0 && y < size)
                {
                    pixels[y * size + x] = col;
                }
            }

            for (int pass = 0; pass < 2; pass++)
            {
                Color col = pass == 0 ? outline : fill;
                int pad = pass == 0 ? 1 : 0;

                for (int d = -7; d <= 7; d++)
                {
                    for (int t = -pad; t <= pad; t++)
                    {
                        Plot(c + d, c + t, col);
                        Plot(c + t, c + d, col);
                    }
                }

                for (int step = 0; step <= 3; step++)
                {
                    int w = step + pad;
                    for (int k = -w; k <= w; k++)
                    {
                        Plot(c + (9 - step), c + k, col);
                        Plot(c - (9 - step), c + k, col);
                        Plot(c + k, c + (9 - step), col);
                        Plot(c + k, c - (9 - step), col);
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, false);
            s_MoveCursorTex = tex;
            return s_MoveCursorTex;
        }
    }
}
