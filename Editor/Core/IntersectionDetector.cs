using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace AtomicWorkbench.Core
{
    internal enum HandleAnchorType
    {
        BottomRight, // Top-Left pane's bottom-right corner
        BottomLeft,  // Top-Right pane's bottom-left corner
        TopRight,    // Bottom-Left pane's top-right corner
        TopLeft,     // Bottom-Right pane's top-left corner
        BottomEdge,  // Spanning top pane in a T-junction
        TopEdge,     // Spanning bottom pane in a T-junction
        RightEdge,   // Spanning left pane in a T-junction
        LeftEdge     // Spanning right pane in a T-junction
    }

    internal struct DividerRef : IEquatable<DividerRef>
    {
        public object SplitView;
        public int ChildIndex;
        public bool IsVerticalLine; // true => vertical divider line (SplitView.vertical == false), moves along X
        public float AxisCoord;     // X for vertical line, Y for horizontal line (screen space)
        public float SpanMin;       // YMin for vertical line, XMin for horizontal line
        public float SpanMax;       // YMax for vertical line, XMax for horizontal line
        public int TreeDepth;

        public bool Equals(DividerRef other)
        {
            return ReferenceEquals(SplitView, other.SplitView) && ChildIndex == other.ChildIndex;
        }

        public override bool Equals(object obj) => obj is DividerRef other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int h = SplitView != null ? SplitView.GetHashCode() : 0;
                return (h * 397) ^ ChildIndex;
            }
        }
    }

    internal struct DockAttachment
    {
        public object DockArea;
        public HandleAnchorType AnchorType;
        public Vector2 LocalPoint;
        public Rect DockScreenRect;
    }

    internal sealed class LayoutIntersection
    {
        public string StableId;
        public object ContainerWindow;
        public Vector2 ScreenPoint;
        public bool IsFourWay;
        public Rect BoundingRect;

        public readonly List<DividerRef> VerticalLines = new List<DividerRef>();   // control X
        public readonly List<DividerRef> HorizontalLines = new List<DividerRef>(); // control Y
        public readonly List<DockAttachment> Attachments = new List<DockAttachment>();

        public object TopLeftDock;
        public object TopRightDock;
        public object BottomLeftDock;
        public object BottomRightDock;

        /// <summary>
        /// All unique DockAreas meeting at this intersection, sorted in clockwise order
        /// around ScreenPoint (works for both 4-way crosses and 3-way T-junctions).
        /// </summary>
        public readonly List<object> ClockwiseDocks = new List<object>();

        public bool CanRotateAny => ClockwiseDocks.Count >= 3;

        public bool CanRotateFourWay =>
            IsFourWay &&
            UnityLayoutBridge.IsAlive(TopLeftDock) &&
            UnityLayoutBridge.IsAlive(TopRightDock) &&
            UnityLayoutBridge.IsAlive(BottomLeftDock) &&
            UnityLayoutBridge.IsAlive(BottomRightDock);
    }

    /// <summary>
    /// Scans all Unity Editor ContainerWindows and discovers every 4-way cross
    /// and 3-way T-junction where vertical and horizontal SplitView dividers meet.
    /// </summary>
    internal static class IntersectionDetector
    {
        private const float LineHitTolerance = 8f;
        private const float ClusterRadius = 14f;
        private const float DockMatchTolerance = 14f;

        private struct RawCross
        {
            public Vector2 Point;
            public DividerRef Vertical;
            public DividerRef Horizontal;
        }

        public static List<LayoutIntersection> DetectAll(bool includeTJunctions)
        {
            var results = new List<LayoutIntersection>();
            if (!UnityLayoutBridge.IsValid) return results;

            Array windows = UnityLayoutBridge.GetContainerWindows();
            foreach (object cw in windows)
            {
                if (!UnityLayoutBridge.IsResizableContainerWindow(cw)) continue;
                object root = UnityLayoutBridge.GetRootView(cw);
                if (!UnityLayoutBridge.IsAlive(root)) continue;

                DetectInContainer(cw, root, includeTJunctions, results);
            }

            return results;
        }

        private static void DetectInContainer(
            object containerWindow,
            object rootView,
            bool includeTJunctions,
            List<LayoutIntersection> output)
        {
            var verticalLines = new List<DividerRef>();
            var horizontalLines = new List<DividerRef>();
            var dockAreas = new List<(object dock, Rect screenRect)>();

            CollectViews(rootView, 0, verticalLines, horizontalLines, dockAreas);

            if (verticalLines.Count == 0 || horizontalLines.Count == 0 || dockAreas.Count < 3)
            {
                return;
            }

            // 1. Find all geometric intersections between vertical and horizontal split lines
            var rawCrosses = new List<RawCross>();
            for (int v = 0; v < verticalLines.Count; v++)
            {
                DividerRef vLine = verticalLines[v];
                for (int h = 0; h < horizontalLines.Count; h++)
                {
                    DividerRef hLine = horizontalLines[h];

                    bool xOverlaps = vLine.AxisCoord >= hLine.SpanMin - LineHitTolerance &&
                                     vLine.AxisCoord <= hLine.SpanMax + LineHitTolerance;
                    bool yOverlaps = hLine.AxisCoord >= vLine.SpanMin - LineHitTolerance &&
                                     hLine.AxisCoord <= vLine.SpanMax + LineHitTolerance;

                    if (xOverlaps && yOverlaps)
                    {
                        rawCrosses.Add(new RawCross
                        {
                            Point = new Vector2(vLine.AxisCoord, hLine.AxisCoord),
                            Vertical = vLine,
                            Horizontal = hLine
                        });
                    }
                }
            }

            if (rawCrosses.Count == 0) return;

            // 2. Cluster nearby intersections (e.g., left & right aligned horizontal bars meeting one vertical bar)
            var visited = new bool[rawCrosses.Count];
            for (int i = 0; i < rawCrosses.Count; i++)
            {
                if (visited[i]) continue;
                visited[i] = true;

                var cluster = new List<RawCross> { rawCrosses[i] };
                // Expand cluster transitively within ClusterRadius
                for (int c = 0; c < cluster.Count; c++)
                {
                    Vector2 p = cluster[c].Point;
                    for (int j = 0; j < rawCrosses.Count; j++)
                    {
                        if (visited[j]) continue;
                        if (Vector2.Distance(p, rawCrosses[j].Point) <= ClusterRadius)
                        {
                            visited[j] = true;
                            cluster.Add(rawCrosses[j]);
                        }
                    }
                }

                LayoutIntersection intersection = BuildIntersection(containerWindow, cluster, dockAreas);
                if (intersection == null) continue;
                if (!includeTJunctions && !intersection.IsFourWay) continue;
                if (intersection.Attachments.Count < 2) continue;

                output.Add(intersection);
            }
        }

        private static void CollectViews(
            object view,
            int depth,
            List<DividerRef> verticalLines,
            List<DividerRef> horizontalLines,
            List<(object dock, Rect screenRect)> dockAreas)
        {
            if (!UnityLayoutBridge.IsAlive(view)) return;

            if (UnityLayoutBridge.IsDockArea(view))
            {
                Rect rect = UnityLayoutBridge.GetViewScreenPosition(view);
                if (rect.width > 10f && rect.height > 10f)
                {
                    dockAreas.Add((view, rect));
                }
                return;
            }

            Array children = UnityLayoutBridge.GetViewChildren(view);
            if (UnityLayoutBridge.IsSplitView(view) && children.Length >= 2)
            {
                bool isVerticalStack = UnityLayoutBridge.GetSplitVertical(view);
                Rect svRect = UnityLayoutBridge.GetViewScreenPosition(view);

                for (int i = 0; i < children.Length - 1; i++)
                {
                    object childA = children.GetValue(i);
                    object childB = children.GetValue(i + 1);
                    if (!UnityLayoutBridge.IsAlive(childA) || !UnityLayoutBridge.IsAlive(childB)) continue;

                    Rect rectA = UnityLayoutBridge.GetViewScreenPosition(childA);
                    Rect rectB = UnityLayoutBridge.GetViewScreenPosition(childB);

                    if (!isVerticalStack)
                    {
                        // Horizontal SplitView => vertical dividing line between childA (left) and childB (right)
                        float lineX = (rectA.xMax + rectB.xMin) * 0.5f;
                        verticalLines.Add(new DividerRef
                        {
                            SplitView = view,
                            ChildIndex = i,
                            IsVerticalLine = true,
                            AxisCoord = lineX,
                            SpanMin = svRect.yMin,
                            SpanMax = svRect.yMax,
                            TreeDepth = depth
                        });
                    }
                    else
                    {
                        // Vertical SplitView => horizontal dividing line between childA (top) and childB (bottom)
                        float lineY = (rectA.yMax + rectB.yMin) * 0.5f;
                        horizontalLines.Add(new DividerRef
                        {
                            SplitView = view,
                            ChildIndex = i,
                            IsVerticalLine = false,
                            AxisCoord = lineY,
                            SpanMin = svRect.xMin,
                            SpanMax = svRect.xMax,
                            TreeDepth = depth
                        });
                    }
                }
            }

            foreach (object child in children)
            {
                CollectViews(child, depth + 1, verticalLines, horizontalLines, dockAreas);
            }
        }

        private static LayoutIntersection BuildIntersection(
            object containerWindow,
            List<RawCross> cluster,
            List<(object dock, Rect screenRect)> dockAreas)
        {
            var intersection = new LayoutIntersection
            {
                ContainerWindow = containerWindow
            };

            var vSet = new HashSet<DividerRef>();
            var hSet = new HashSet<DividerRef>();

            float sumX = 0f;
            float sumY = 0f;

            for (int i = 0; i < cluster.Count; i++)
            {
                RawCross rc = cluster[i];
                if (vSet.Add(rc.Vertical)) intersection.VerticalLines.Add(rc.Vertical);
                if (hSet.Add(rc.Horizontal)) intersection.HorizontalLines.Add(rc.Horizontal);
                sumX += rc.Point.x;
                sumY += rc.Point.y;
            }

            if (intersection.VerticalLines.Count == 0 || intersection.HorizontalLines.Count == 0)
            {
                return null;
            }

            // Sort shallowest tree depth first so outer SplitViews resize before inner ones
            intersection.VerticalLines.Sort((a, b) => a.TreeDepth.CompareTo(b.TreeDepth));
            intersection.HorizontalLines.Sort((a, b) => a.TreeDepth.CompareTo(b.TreeDepth));

            // Use exact axis coordinates from the primary (shallowest) dividers when possible
            float cx = intersection.VerticalLines.Count == 1
                ? intersection.VerticalLines[0].AxisCoord
                : sumX / cluster.Count;
            float cy = intersection.HorizontalLines.Count == 1
                ? intersection.HorizontalLines[0].AxisCoord
                : sumY / cluster.Count;

            intersection.ScreenPoint = new Vector2(cx, cy);

            // Attach all DockAreas whose corner or edge meets (cx, cy)
            bool hasBounds = false;
            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;

            for (int i = 0; i < dockAreas.Count; i++)
            {
                object dock = dockAreas[i].dock;
                Rect r = dockAreas[i].screenRect;

                bool nearLeft = Mathf.Abs(r.xMin - cx) <= DockMatchTolerance;
                bool nearRight = Mathf.Abs(r.xMax - cx) <= DockMatchTolerance;
                bool nearTop = Mathf.Abs(r.yMin - cy) <= DockMatchTolerance;
                bool nearBottom = Mathf.Abs(r.yMax - cy) <= DockMatchTolerance;

                bool spansX = r.xMin < cx - DockMatchTolerance && r.xMax > cx + DockMatchTolerance;
                bool spansY = r.yMin < cy - DockMatchTolerance && r.yMax > cy + DockMatchTolerance;

                HandleAnchorType? anchor = null;

                if (nearRight && nearBottom)
                {
                    anchor = HandleAnchorType.BottomRight;
                    intersection.TopLeftDock = dock;
                }
                else if (nearLeft && nearBottom)
                {
                    anchor = HandleAnchorType.BottomLeft;
                    intersection.TopRightDock = dock;
                }
                else if (nearRight && nearTop)
                {
                    anchor = HandleAnchorType.TopRight;
                    intersection.BottomLeftDock = dock;
                }
                else if (nearLeft && nearTop)
                {
                    anchor = HandleAnchorType.TopLeft;
                    intersection.BottomRightDock = dock;
                }
                else if (spansX && nearBottom)
                {
                    anchor = HandleAnchorType.BottomEdge;
                }
                else if (spansX && nearTop)
                {
                    anchor = HandleAnchorType.TopEdge;
                }
                else if (spansY && nearRight)
                {
                    anchor = HandleAnchorType.RightEdge;
                }
                else if (spansY && nearLeft)
                {
                    anchor = HandleAnchorType.LeftEdge;
                }

                if (anchor.HasValue)
                {
                    intersection.Attachments.Add(new DockAttachment
                    {
                        DockArea = dock,
                        AnchorType = anchor.Value,
                        LocalPoint = new Vector2(cx - r.xMin, cy - r.yMin),
                        DockScreenRect = r
                    });

                    minX = Mathf.Min(minX, r.xMin);
                    minY = Mathf.Min(minY, r.yMin);
                    maxX = Mathf.Max(maxX, r.xMax);
                    maxY = Mathf.Max(maxY, r.yMax);
                    hasBounds = true;
                }
            }

            intersection.IsFourWay =
                intersection.TopLeftDock != null &&
                intersection.TopRightDock != null &&
                intersection.BottomLeftDock != null &&
                intersection.BottomRightDock != null;

            // Build clockwise-ordered unique DockArea list for both 3-way T-junctions and 4-way crosses
            var dockWithAngle = new List<(object dock, float angle)>();
            var seenDocks = new HashSet<object>();
            for (int i = 0; i < intersection.Attachments.Count; i++)
            {
                DockAttachment att = intersection.Attachments[i];
                if (!UnityLayoutBridge.IsAlive(att.DockArea) || !seenDocks.Add(att.DockArea)) continue;
                Vector2 rel = att.DockScreenRect.center - intersection.ScreenPoint;
                float angle = Mathf.Atan2(rel.y, rel.x); // screen +Y down => ascending angle is clockwise
                dockWithAngle.Add((att.DockArea, angle));
            }

            dockWithAngle.Sort((a, b) => a.angle.CompareTo(b.angle));
            for (int i = 0; i < dockWithAngle.Count; i++)
            {
                intersection.ClockwiseDocks.Add(dockWithAngle[i].dock);
            }

            intersection.BoundingRect = hasBounds
                ? Rect.MinMaxRect(minX, minY, maxX, maxY)
                : new Rect(cx - 200f, cy - 200f, 400f, 400f);

            intersection.StableId = ComputeStableId(intersection);
            return intersection;
        }

        private static string ComputeStableId(LayoutIntersection intersection)
        {
            var sb = new StringBuilder(64);
            if (intersection.ContainerWindow is UnityEngine.Object cwObj)
            {
                sb.Append(cwObj.GetInstanceID());
            }

            sb.Append("|V:");
            for (int i = 0; i < intersection.VerticalLines.Count; i++)
            {
                DividerRef d = intersection.VerticalLines[i];
                int id = d.SplitView is UnityEngine.Object o ? o.GetInstanceID() : d.SplitView.GetHashCode();
                sb.Append(id).Append(':').Append(d.ChildIndex).Append(',');
            }

            sb.Append("|H:");
            for (int i = 0; i < intersection.HorizontalLines.Count; i++)
            {
                DividerRef d = intersection.HorizontalLines[i];
                int id = d.SplitView is UnityEngine.Object o ? o.GetInstanceID() : d.SplitView.GetHashCode();
                sb.Append(id).Append(':').Append(d.ChildIndex).Append(',');
            }

            return sb.ToString();
        }
    }
}
