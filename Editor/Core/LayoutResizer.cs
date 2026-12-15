using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace AtomicWorkbench.Core
{
    internal struct SnapResult
    {
        public Vector2 Point;
        public bool SnappedX;
        public bool SnappedY;
        public float RatioX; // 0..1 within bounding box
        public float RatioY; // 0..1 within bounding box
    }

    /// <summary>
    /// Captures a consistent snapshot of all SplitViews participating in an intersection,
    /// enforces shared minSize bounds, applies synchronized multi-SplitView resizing,
    /// and implements Focus Mode animation & 4-way pane rotation.
    /// </summary>
    internal sealed class LayoutResizer
    {
        private static readonly float[] SnapRatios = { 0.25f, 1f / 3f, 0.5f, 2f / 3f, 0.75f };
        private const float HardMinPaneSize = 60f;

        // Saved intersection positions for Focus Mode toggle (keyed by intersection.StableId)
        private static readonly Dictionary<string, Vector2> s_FocusRestorePoints = new Dictionary<string, Vector2>();

        // Active smooth animation state
        private static ActiveAnimation s_ActiveAnimation;

        private sealed class ActiveAnimation
        {
            public DragSession Session;
            public Vector2 StartPoint;
            public Vector2 TargetPoint;
            public double StartTime;
            public double Duration;
            public Action OnComplete;
        }

        internal sealed class DividerSnapshot
        {
            public DividerRef Divider;
            public float[] StartSizes;
            public float PrefixBefore;
            public float PairTotal;
            public float MinFirst;
            public float MaxFirst;
            public float AllowedMinCoord;
            public float AllowedMaxCoord;
            public float SvOrigin;
        }

        internal sealed class DragSession
        {
            public readonly LayoutIntersection Intersection;
            public readonly Vector2 StartPoint;
            public readonly Rect BoundingRect;
            public readonly List<DividerSnapshot> VerticalSnapshots = new List<DividerSnapshot>();
            public readonly List<DividerSnapshot> HorizontalSnapshots = new List<DividerSnapshot>();
            public float AllowedMinX;
            public float AllowedMaxX;
            public float AllowedMinY;
            public float AllowedMaxY;

            public DragSession(LayoutIntersection intersection)
            {
                Intersection = intersection;
                StartPoint = intersection.ScreenPoint;
                BoundingRect = intersection.BoundingRect;

                AllowedMinX = float.MinValue;
                AllowedMaxX = float.MaxValue;
                AllowedMinY = float.MinValue;
                AllowedMaxY = float.MaxValue;

                for (int i = 0; i < intersection.VerticalLines.Count; i++)
                {
                    DividerSnapshot snap = CaptureDivider(intersection.VerticalLines[i]);
                    if (snap == null) continue;
                    VerticalSnapshots.Add(snap);
                    AllowedMinX = Mathf.Max(AllowedMinX, snap.AllowedMinCoord);
                    AllowedMaxX = Mathf.Min(AllowedMaxX, snap.AllowedMaxCoord);
                }

                for (int i = 0; i < intersection.HorizontalLines.Count; i++)
                {
                    DividerSnapshot snap = CaptureDivider(intersection.HorizontalLines[i]);
                    if (snap == null) continue;
                    HorizontalSnapshots.Add(snap);
                    AllowedMinY = Mathf.Max(AllowedMinY, snap.AllowedMinCoord);
                    AllowedMaxY = Mathf.Min(AllowedMaxY, snap.AllowedMaxCoord);
                }

                if (AllowedMinX > AllowedMaxX)
                {
                    AllowedMinX = AllowedMaxX = StartPoint.x;
                }

                if (AllowedMinY > AllowedMaxY)
                {
                    AllowedMinY = AllowedMaxY = StartPoint.y;
                }
            }

            public SnapResult ResolveTarget(Vector2 desiredScreenPoint, bool enableMagneticSnap, float snapThresholdPx)
            {
                float x = Mathf.Clamp(desiredScreenPoint.x, AllowedMinX, AllowedMaxX);
                float y = Mathf.Clamp(desiredScreenPoint.y, AllowedMinY, AllowedMaxY);

                bool snappedX = false;
                bool snappedY = false;

                float width = Mathf.Max(1f, BoundingRect.width);
                float height = Mathf.Max(1f, BoundingRect.height);

                if (enableMagneticSnap && snapThresholdPx > 0.5f)
                {
                    for (int i = 0; i < SnapRatios.Length; i++)
                    {
                        float snapX = BoundingRect.xMin + width * SnapRatios[i];
                        if (snapX >= AllowedMinX && snapX <= AllowedMaxX && Mathf.Abs(x - snapX) <= snapThresholdPx)
                        {
                            x = snapX;
                            snappedX = true;
                            break;
                        }
                    }

                    for (int i = 0; i < SnapRatios.Length; i++)
                    {
                        float snapY = BoundingRect.yMin + height * SnapRatios[i];
                        if (snapY >= AllowedMinY && snapY <= AllowedMaxY && Mathf.Abs(y - snapY) <= snapThresholdPx)
                        {
                            y = snapY;
                            snappedY = true;
                            break;
                        }
                    }
                }

                x = Mathf.Round(x);
                y = Mathf.Round(y);

                return new SnapResult
                {
                    Point = new Vector2(x, y),
                    SnappedX = snappedX,
                    SnappedY = snappedY,
                    RatioX = Mathf.Clamp01((x - BoundingRect.xMin) / width),
                    RatioY = Mathf.Clamp01((y - BoundingRect.yMin) / height)
                };
            }

            public void ApplyPoint(Vector2 targetScreenPoint)
            {
                float clampedX = Mathf.Clamp(targetScreenPoint.x, AllowedMinX, AllowedMaxX);
                float clampedY = Mathf.Clamp(targetScreenPoint.y, AllowedMinY, AllowedMaxY);

                // Apply vertical dividers (X axis), shallowest depth first
                for (int i = 0; i < VerticalSnapshots.Count; i++)
                {
                    ApplyDivider(VerticalSnapshots[i], clampedX);
                }

                // Apply horizontal dividers (Y axis), shallowest depth first
                for (int i = 0; i < HorizontalSnapshots.Count; i++)
                {
                    ApplyDivider(HorizontalSnapshots[i], clampedY);
                }

                Intersection.ScreenPoint = new Vector2(clampedX, clampedY);

                if (UnityLayoutBridge.IsAlive(Intersection.ContainerWindow))
                {
                    UnityLayoutBridge.DisplayAllViews(Intersection.ContainerWindow);
                }
            }

            private static DividerSnapshot CaptureDivider(DividerRef divider)
            {
                if (!UnityLayoutBridge.IsAlive(divider.SplitView)) return null;

                Array children = UnityLayoutBridge.GetViewChildren(divider.SplitView);
                int count = children.Length;
                if (count < 2 || divider.ChildIndex < 0 || divider.ChildIndex >= count - 1) return null;

                Rect svScreen = UnityLayoutBridge.GetViewScreenPosition(divider.SplitView);
                float svOrigin = divider.IsVerticalLine ? svScreen.xMin : svScreen.yMin;

                var startSizes = new float[count];
                var minSizes = new float[count];

                for (int i = 0; i < count; i++)
                {
                    object child = children.GetValue(i);
                    Rect childPos = UnityLayoutBridge.GetViewPosition(child);
                    Vector2 childMin = UnityLayoutBridge.GetViewMinSize(child);

                    startSizes[i] = divider.IsVerticalLine ? childPos.width : childPos.height;
                    float minVal = divider.IsVerticalLine ? childMin.x : childMin.y;
                    minSizes[i] = Mathf.Max(HardMinPaneSize, minVal);
                }

                float prefixBefore = 0f;
                for (int i = 0; i < divider.ChildIndex; i++)
                {
                    prefixBefore += startSizes[i];
                }

                float pairTotal = startSizes[divider.ChildIndex] + startSizes[divider.ChildIndex + 1];
                float minFirst = Mathf.Min(minSizes[divider.ChildIndex], pairTotal * 0.5f);
                float minSecond = Mathf.Min(minSizes[divider.ChildIndex + 1], pairTotal * 0.5f);
                float maxFirst = Mathf.Max(minFirst, pairTotal - minSecond);

                return new DividerSnapshot
                {
                    Divider = divider,
                    StartSizes = startSizes,
                    PrefixBefore = prefixBefore,
                    PairTotal = pairTotal,
                    MinFirst = minFirst,
                    MaxFirst = maxFirst,
                    SvOrigin = svOrigin,
                    AllowedMinCoord = svOrigin + prefixBefore + minFirst,
                    AllowedMaxCoord = svOrigin + prefixBefore + maxFirst
                };
            }

            private static void ApplyDivider(DividerSnapshot snap, float targetScreenCoord)
            {
                if (!UnityLayoutBridge.IsAlive(snap.Divider.SplitView)) return;

                // Re-read current SplitView origin in case an outer SplitView shifted it
                Rect svScreen = UnityLayoutBridge.GetViewScreenPosition(snap.Divider.SplitView);
                float currentOrigin = snap.Divider.IsVerticalLine ? svScreen.xMin : svScreen.yMin;

                float desiredFirst = targetScreenCoord - (currentOrigin + snap.PrefixBefore);
                float firstSize = Mathf.Clamp(desiredFirst, snap.MinFirst, snap.MaxFirst);
                float secondSize = snap.PairTotal - firstSize;

                int idx = snap.Divider.ChildIndex;
                var newSizes = new float[snap.StartSizes.Length];
                Array.Copy(snap.StartSizes, newSizes, snap.StartSizes.Length);
                newSizes[idx] = firstSize;
                newSizes[idx + 1] = secondSize;

                UnityLayoutBridge.ApplySplitRealSizes(snap.Divider.SplitView, newSizes);
            }
        }

        public static bool IsAnimating => s_ActiveAnimation != null;

        public static bool IsFocused(LayoutIntersection intersection)
        {
            return intersection != null && s_FocusRestorePoints.ContainsKey(intersection.StableId);
        }

        public static void CancelAnimation()
        {
            if (s_ActiveAnimation != null)
            {
                s_ActiveAnimation = null;
                EditorApplication.update -= TickAnimation;
            }
        }

        public static void AnimateToPoint(LayoutIntersection intersection, Vector2 targetPoint, float duration, Action onComplete = null)
        {
            if (intersection == null) return;
            CancelAnimation();

            var session = new DragSession(intersection);
            Vector2 clamped = new Vector2(
                Mathf.Clamp(targetPoint.x, session.AllowedMinX, session.AllowedMaxX),
                Mathf.Clamp(targetPoint.y, session.AllowedMinY, session.AllowedMaxY));

            if (duration <= 0.01f)
            {
                session.ApplyPoint(clamped);
                onComplete?.Invoke();
                return;
            }

            s_ActiveAnimation = new ActiveAnimation
            {
                Session = session,
                StartPoint = session.StartPoint,
                TargetPoint = clamped,
                StartTime = EditorApplication.timeSinceStartup,
                Duration = duration,
                OnComplete = onComplete
            };
            EditorApplication.update += TickAnimation;
        }

        /// <summary>
        /// Toggles vivo-style Focus Mode: expands the clicked pane to ~78% of the shared area
        /// while keeping sibling panes visible as compact side strips; toggling again restores
        /// the exact previous split point.
        /// </summary>
        public static void ToggleFocus(LayoutIntersection intersection, HandleAnchorType anchorType, float focusRatio, float animDuration, Action onComplete = null)
        {
            if (intersection == null) return;

            if (s_FocusRestorePoints.TryGetValue(intersection.StableId, out Vector2 savedPoint))
            {
                s_FocusRestorePoints.Remove(intersection.StableId);
                AnimateToPoint(intersection, savedPoint, animDuration, onComplete);
                return;
            }

            s_FocusRestorePoints[intersection.StableId] = intersection.ScreenPoint;

            Rect b = intersection.BoundingRect;
            float high = Mathf.Clamp(focusRatio, 0.6f, 0.9f);
            float low = 1f - high;

            Vector2 target = intersection.ScreenPoint;
            switch (anchorType)
            {
                case HandleAnchorType.BottomRight: // Focus Top-Left pane => push intersection Bottom-Right
                    target = new Vector2(b.xMin + b.width * high, b.yMin + b.height * high);
                    break;
                case HandleAnchorType.BottomLeft: // Focus Top-Right pane => push intersection Bottom-Left
                    target = new Vector2(b.xMin + b.width * low, b.yMin + b.height * high);
                    break;
                case HandleAnchorType.TopRight: // Focus Bottom-Left pane => push intersection Top-Right
                    target = new Vector2(b.xMin + b.width * high, b.yMin + b.height * low);
                    break;
                case HandleAnchorType.TopLeft: // Focus Bottom-Right pane => push intersection Top-Left
                    target = new Vector2(b.xMin + b.width * low, b.yMin + b.height * low);
                    break;
                case HandleAnchorType.BottomEdge: // Focus spanning Top pane => push Y down
                    target = new Vector2(intersection.ScreenPoint.x, b.yMin + b.height * high);
                    break;
                case HandleAnchorType.TopEdge: // Focus spanning Bottom pane => push Y up
                    target = new Vector2(intersection.ScreenPoint.x, b.yMin + b.height * low);
                    break;
                case HandleAnchorType.RightEdge: // Focus spanning Left pane => push X right
                    target = new Vector2(b.xMin + b.width * high, intersection.ScreenPoint.y);
                    break;
                case HandleAnchorType.LeftEdge: // Focus spanning Right pane => push X left
                    target = new Vector2(b.xMin + b.width * low, intersection.ScreenPoint.y);
                    break;
            }

            AnimateToPoint(intersection, target, animDuration, onComplete);
        }

        public static void CenterIntersection(LayoutIntersection intersection, float animDuration, Action onComplete = null)
        {
            if (intersection == null) return;
            s_FocusRestorePoints.Remove(intersection.StableId);
            AnimateToPoint(intersection, intersection.BoundingRect.center, animDuration, onComplete);
        }

        public static void ClearSavedFocus(LayoutIntersection intersection)
        {
            if (intersection != null)
            {
                s_FocusRestorePoints.Remove(intersection.StableId);
            }
        }

        /// <summary>
        /// Rotates the tab groups across all DockAreas meeting at this intersection
        /// (works for both 4-way crosses and 3-way T-junctions).
        /// </summary>
        public static bool RotateClockwise(LayoutIntersection intersection, bool clockwise)
        {
            if (intersection == null || !intersection.CanRotateAny || !UnityLayoutBridge.CanRotatePanes)
            {
                return false;
            }

            int n = intersection.ClockwiseDocks.Count;
            var docks = new object[n];
            var mapping = new int[n];
            for (int i = 0; i < n; i++)
            {
                docks[i] = intersection.ClockwiseDocks[i];
                if (!UnityLayoutBridge.IsAlive(docks[i])) return false;
                // Clockwise: target[i] receives tabs from previous slot (i - 1)
                // Counter-clockwise: target[i] receives tabs from next slot (i + 1)
                mapping[i] = clockwise ? (i - 1 + n) % n : (i + 1) % n;
            }

            return PermuteDockTabs(docks, mapping, intersection.ContainerWindow);
        }

        public static bool SwapPair(object dockA, object dockB, object containerWindow)
        {
            if (!UnityLayoutBridge.IsAlive(dockA) || !UnityLayoutBridge.IsAlive(dockB) || !UnityLayoutBridge.CanRotatePanes)
            {
                return false;
            }

            return PermuteDockTabs(new[] { dockA, dockB }, new[] { 1, 0 }, containerWindow);
        }

        public static bool SwapHorizontal(LayoutIntersection intersection)
        {
            if (intersection == null || !UnityLayoutBridge.CanRotatePanes) return false;

            if (intersection.CanRotateFourWay)
            {
                object[] docks =
                {
                    intersection.TopLeftDock,
                    intersection.TopRightDock,
                    intersection.BottomLeftDock,
                    intersection.BottomRightDock
                };
                return PermuteDockTabs(docks, new[] { 1, 0, 3, 2 }, intersection.ContainerWindow);
            }

            // 3-way T-junction with Left & Right sibling pair
            if (UnityLayoutBridge.IsAlive(intersection.TopLeftDock) && UnityLayoutBridge.IsAlive(intersection.TopRightDock))
            {
                return SwapPair(intersection.TopLeftDock, intersection.TopRightDock, intersection.ContainerWindow);
            }

            if (UnityLayoutBridge.IsAlive(intersection.BottomLeftDock) && UnityLayoutBridge.IsAlive(intersection.BottomRightDock))
            {
                return SwapPair(intersection.BottomLeftDock, intersection.BottomRightDock, intersection.ContainerWindow);
            }

            return false;
        }

        public static bool SwapVertical(LayoutIntersection intersection)
        {
            if (intersection == null || !UnityLayoutBridge.CanRotatePanes) return false;

            if (intersection.CanRotateFourWay)
            {
                object[] docks =
                {
                    intersection.TopLeftDock,
                    intersection.BottomLeftDock,
                    intersection.TopRightDock,
                    intersection.BottomRightDock
                };
                return PermuteDockTabs(docks, new[] { 1, 0, 3, 2 }, intersection.ContainerWindow);
            }

            // 3-way T-junction with Top & Bottom sibling pair
            if (UnityLayoutBridge.IsAlive(intersection.TopLeftDock) && UnityLayoutBridge.IsAlive(intersection.BottomLeftDock))
            {
                return SwapPair(intersection.TopLeftDock, intersection.BottomLeftDock, intersection.ContainerWindow);
            }

            if (UnityLayoutBridge.IsAlive(intersection.TopRightDock) && UnityLayoutBridge.IsAlive(intersection.BottomRightDock))
            {
                return SwapPair(intersection.TopRightDock, intersection.BottomRightDock, intersection.ContainerWindow);
            }

            return false;
        }

        public static bool HasHorizontalSwapPair(LayoutIntersection inter)
        {
            if (inter == null) return false;
            return inter.CanRotateFourWay ||
                   (UnityLayoutBridge.IsAlive(inter.TopLeftDock) && UnityLayoutBridge.IsAlive(inter.TopRightDock)) ||
                   (UnityLayoutBridge.IsAlive(inter.BottomLeftDock) && UnityLayoutBridge.IsAlive(inter.BottomRightDock));
        }

        public static bool HasVerticalSwapPair(LayoutIntersection inter)
        {
            if (inter == null) return false;
            return inter.CanRotateFourWay ||
                   (UnityLayoutBridge.IsAlive(inter.TopLeftDock) && UnityLayoutBridge.IsAlive(inter.BottomLeftDock)) ||
                   (UnityLayoutBridge.IsAlive(inter.TopRightDock) && UnityLayoutBridge.IsAlive(inter.BottomRightDock));
        }

        public static string GetDockTitle(object dockArea)
        {
            EditorWindow w = UnityLayoutBridge.GetActualView(dockArea);
            if (w != null && w.titleContent != null && !string.IsNullOrEmpty(w.titleContent.text))
            {
                return w.titleContent.text;
            }
            return w != null ? w.GetType().Name : "Pane";
        }

        private static bool PermuteDockTabs(object[] docks, int[] sourceForTarget, object containerWindow)
        {
            int n = docks.Length;
            var savedTabs = new List<EditorWindow>[n];
            var savedSelected = new int[n];

            for (int i = 0; i < n; i++)
            {
                List<EditorWindow> panes = UnityLayoutBridge.GetDockPanes(docks[i]);
                if (panes == null || panes.Count == 0) return false;
                savedTabs[i] = new List<EditorWindow>(panes);
                savedSelected[i] = Mathf.Clamp(UnityLayoutBridge.GetDockSelected(docks[i]), 0, panes.Count - 1);
            }

            // Step 1: Detach all tabs without killing empty DockAreas
            for (int i = 0; i < n; i++)
            {
                for (int t = savedTabs[i].Count - 1; t >= 0; t--)
                {
                    EditorWindow pane = savedTabs[i][t];
                    if (pane != null)
                    {
                        UnityLayoutBridge.RemoveTabFromDock(docks[i], pane, killIfEmpty: false, sendEvents: false);
                    }
                }
            }

            // Step 2: Re-attach to permuted targets
            for (int targetIdx = 0; targetIdx < n; targetIdx++)
            {
                int srcIdx = sourceForTarget[targetIdx];
                List<EditorWindow> group = savedTabs[srcIdx];
                for (int t = 0; t < group.Count; t++)
                {
                    if (group[t] != null)
                    {
                        UnityLayoutBridge.AddTabToDock(docks[targetIdx], group[t], sendEvents: true);
                    }
                }

                UnityLayoutBridge.SetDockSelected(docks[targetIdx], savedSelected[srcIdx]);
                UnityLayoutBridge.RepaintGUIView(docks[targetIdx]);
            }

            if (UnityLayoutBridge.IsAlive(containerWindow))
            {
                UnityLayoutBridge.DisplayAllViews(containerWindow);
            }

            return true;
        }

        private static void TickAnimation()
        {
            ActiveAnimation anim = s_ActiveAnimation;
            if (anim == null)
            {
                EditorApplication.update -= TickAnimation;
                return;
            }

            double elapsed = EditorApplication.timeSinceStartup - anim.StartTime;
            float t = Mathf.Clamp01((float)(elapsed / Math.Max(0.01, anim.Duration)));

            // Cubic ease-out for silky OriginOS-like feel
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            Vector2 current = Vector2.LerpUnclamped(anim.StartPoint, anim.TargetPoint, eased);
            anim.Session.ApplyPoint(current);

            if (t >= 1f)
            {
                Action cb = anim.OnComplete;
                s_ActiveAnimation = null;
                EditorApplication.update -= TickAnimation;
                cb?.Invoke();
            }
        }
    }
}
