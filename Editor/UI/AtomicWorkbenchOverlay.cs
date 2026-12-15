using System;
using System.Collections.Generic;
using AtomicWorkbench.Core;
using AtomicWorkbench.Settings;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace AtomicWorkbench.UI
{
    /// <summary>
    /// Orchestrates intersection discovery, handle injection across DockAreas,
    /// native single-axis splitter suppression near corners, synchronized 4-way/3-way
    /// drag sessions, Focus Mode double-click, and right-click quick actions.
    /// </summary>
    [InitializeOnLoad]
    internal static class AtomicWorkbenchOverlay
    {
        private const double IdleRescanInterval = 0.30;

        private sealed class IntersectionGroup
        {
            public LayoutIntersection Intersection;
            public readonly List<AtomicHandleElement> Handles = new List<AtomicHandleElement>();
            public bool IsHovered;
        }

        private sealed class ActiveDrag
        {
            public IntersectionGroup Group;
            public AtomicHandleElement SourceHandle;
            public object SourceDockArea;
            public LayoutResizer.DragSession Session;
            public int PointerId;
            public bool UseOSCursor;
            public Vector2 StartOSCursorPixels;
            public float BackingScale;
            public Vector2 StartScreenMouse;
            public Vector2 StartIntersectionPoint;
            public SnapResult LastSnap;
            public bool LastWireframeMode;
            public readonly List<AtomicGuideElement> Guides = new List<AtomicGuideElement>();
        }

        private static readonly List<IntersectionGroup> s_Groups = new List<IntersectionGroup>();
        private static readonly Dictionary<object, List<AtomicHandleElement>> s_DockToHandles = new Dictionary<object, List<AtomicHandleElement>>();
        private static readonly Dictionary<object, Action> s_OriginalSplitterHandlers = new Dictionary<object, Action>();

        private static ActiveDrag s_ActiveDrag;
        private static AtomicHandleElement s_RightClickHandle;
        private static int s_RightClickPointerId = -1;
        private static double s_LastScanTime;
        private static int s_LastLayoutHash;
        private static bool s_LastAltState;
        private static bool s_PendingRebuild;

        public static int DetectedIntersectionCount => s_Groups.Count;
        public static IReadOnlyList<LayoutIntersection> GetCurrentIntersections()
        {
            var list = new List<LayoutIntersection>(s_Groups.Count);
            for (int i = 0; i < s_Groups.Count; i++) list.Add(s_Groups[i].Intersection);
            return list;
        }

        static AtomicWorkbenchOverlay()
        {
            AtomicWorkbenchSettings.SettingsChanged += RequestRebuild;
            AssemblyReloadEvents.beforeAssemblyReload += CleanupAll;
            EditorApplication.quitting += CleanupAll;
            EditorApplication.update += OnEditorUpdate;
            EditorApplication.delayCall += () =>
            {
                if (AtomicWorkbenchSettings.Enabled)
                {
                    RebuildAll();
                }
            };
        }

        public static void RequestRebuild()
        {
            s_PendingRebuild = true;
        }

        public static void ForceRebuild()
        {
            s_PendingRebuild = false;
            s_LastLayoutHash = 0;
            RebuildAll();
        }

        private static void OnEditorUpdate()
        {
            if (!UnityLayoutBridge.IsValid) return;

            if (!AtomicWorkbenchSettings.Enabled)
            {
                if (s_Groups.Count > 0 || s_OriginalSplitterHandlers.Count > 0)
                {
                    CleanupAll();
                }
                return;
            }

            // Track Alt modifier changes for AltKeyOnly / HoverOnly reveal
            if (s_ActiveDrag == null && AtomicWorkbenchSettings.VisibilityMode != HandleVisibilityMode.AlwaysSubtle)
            {
                bool altNow = UnityLayoutBridge.IsAltKeyDown();
                if (altNow != s_LastAltState)
                {
                    s_LastAltState = altNow;
                    RefreshAllHandleVisuals();
                }
            }

            // Do not rebuild handles mid-drag or mid-animation
            if (s_ActiveDrag != null || LayoutResizer.IsAnimating)
            {
                return;
            }

            // Ensure handles remain above newly switched tab root elements
            EnsureHandlesOnTop();

            if (s_PendingRebuild)
            {
                s_PendingRebuild = false;
                RebuildAll();
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            if (now - s_LastScanTime < IdleRescanInterval) return;
            s_LastScanTime = now;

            int hash = ComputeLayoutSignature();
            if (hash != s_LastLayoutHash)
            {
                s_LastLayoutHash = hash;
                RebuildAll();
            }
        }

        private static int ComputeLayoutSignature()
        {
            unchecked
            {
                int hash = 17;
                Array windows = UnityLayoutBridge.GetContainerWindows();
                hash = hash * 31 + windows.Length;

                foreach (object cw in windows)
                {
                    if (!UnityLayoutBridge.IsResizableContainerWindow(cw)) continue;
                    object root = UnityLayoutBridge.GetRootView(cw);
                    HashViewTree(root, ref hash);
                }

                return hash;
            }
        }

        private static void HashViewTree(object view, ref int hash)
        {
            if (!UnityLayoutBridge.IsAlive(view)) return;
            unchecked
            {
                Rect r = UnityLayoutBridge.GetViewScreenPosition(view);
                hash = hash * 31 + Mathf.RoundToInt(r.x);
                hash = hash * 31 + Mathf.RoundToInt(r.y);
                hash = hash * 31 + Mathf.RoundToInt(r.width);
                hash = hash * 31 + Mathf.RoundToInt(r.height);

                if (UnityLayoutBridge.IsDockArea(view))
                {
                    // Also check if our handle was detached externally (e.g., panel rebuild)
                    VisualElement vt = UnityLayoutBridge.GetVisualTree(view);
                    hash = hash * 31 + (vt != null ? vt.GetHashCode() : 0);
                    return;
                }

                Array children = UnityLayoutBridge.GetViewChildren(view);
                hash = hash * 31 + children.Length;
                foreach (object child in children)
                {
                    HashViewTree(child, ref hash);
                }
            }
        }

        private static void RebuildAll()
        {
            CleanupAll();

            if (!AtomicWorkbenchSettings.Enabled || !UnityLayoutBridge.IsValid) return;

            List<LayoutIntersection> intersections = IntersectionDetector.DetectAll(AtomicWorkbenchSettings.IncludeTJunctions);
            float radius = AtomicWorkbenchSettings.HandleRadius;

            for (int i = 0; i < intersections.Count; i++)
            {
                LayoutIntersection intersection = intersections[i];
                var group = new IntersectionGroup { Intersection = intersection };

                for (int a = 0; a < intersection.Attachments.Count; a++)
                {
                    DockAttachment att = intersection.Attachments[a];
                    VisualElement vt = UnityLayoutBridge.GetVisualTree(att.DockArea);
                    if (vt == null) continue;

                    var handle = new AtomicHandleElement(intersection, att, radius);
                    RegisterHandleCallbacks(group, handle);
                    vt.Add(handle);

                    group.Handles.Add(handle);

                    if (!s_DockToHandles.TryGetValue(att.DockArea, out List<AtomicHandleElement> list))
                    {
                        list = new List<AtomicHandleElement>();
                        s_DockToHandles[att.DockArea] = list;
                        WrapDockSplitterHandler(att.DockArea);
                    }

                    list.Add(handle);
                }

                if (group.Handles.Count > 0)
                {
                    s_Groups.Add(group);
                    HandleVisualState initialState = LayoutResizer.IsFocused(intersection)
                        ? HandleVisualState.Focused
                        : HandleVisualState.Idle;
                    SetGroupVisualState(group, initialState);
                }
            }

            s_LastLayoutHash = ComputeLayoutSignature();
        }

        public static void CleanupAll()
        {
            CancelActiveDrag();
            s_RightClickHandle = null;
            s_RightClickPointerId = -1;
            LayoutResizer.CancelAnimation();

            // Remove injected handle elements
            for (int i = 0; i < s_Groups.Count; i++)
            {
                IntersectionGroup group = s_Groups[i];
                for (int h = 0; h < group.Handles.Count; h++)
                {
                    group.Handles[h]?.RemoveFromHierarchy();
                }
            }
            s_Groups.Clear();
            s_DockToHandles.Clear();

            // Restore wrapped onSplitterGUIHandler delegates
            foreach (KeyValuePair<object, Action> kv in s_OriginalSplitterHandlers)
            {
                if (UnityLayoutBridge.IsAlive(kv.Key))
                {
                    UnityLayoutBridge.SetOnSplitterGUIHandler(kv.Key, kv.Value);
                }
            }
            s_OriginalSplitterHandlers.Clear();
        }

        private static void WrapDockSplitterHandler(object dockArea)
        {
            if (s_OriginalSplitterHandlers.ContainsKey(dockArea)) return;

            Action original = UnityLayoutBridge.GetOnSplitterGUIHandler(dockArea);
            s_OriginalSplitterHandlers[dockArea] = original;

            Action wrapped = () =>
            {
                if (ShouldSuppressNativeSplitter(dockArea, Event.current))
                {
                    return;
                }
                original?.Invoke();
            };

            UnityLayoutBridge.SetOnSplitterGUIHandler(dockArea, wrapped);
        }

        private static bool ShouldSuppressNativeSplitter(object dockArea, Event evt)
        {
            if (s_ActiveDrag != null) return true;
            if (evt == null) return false;

            if (!s_DockToHandles.TryGetValue(dockArea, out List<AtomicHandleElement> handles)) return false;

            if (AtomicWorkbenchSettings.VisibilityMode == HandleVisibilityMode.AltKeyOnly && !evt.alt)
            {
                return false;
            }

            Vector2 localMouse = evt.mousePosition;
            for (int i = 0; i < handles.Count; i++)
            {
                if (handles[i].ContainsDockLocalPoint(localMouse))
                {
                    return true;
                }
            }

            return false;
        }

        private static void RegisterHandleCallbacks(IntersectionGroup group, AtomicHandleElement handle)
        {
            handle.RegisterCallback<PointerEnterEvent>(evt =>
            {
                if (s_ActiveDrag != null) return;
                group.IsHovered = true;
                SetGroupVisualState(group, HandleVisualState.Hover);
            });

            handle.RegisterCallback<PointerLeaveEvent>(evt =>
            {
                if (s_ActiveDrag != null) return;
                group.IsHovered = false;
                HandleVisualState rest = LayoutResizer.IsFocused(group.Intersection)
                    ? HandleVisualState.Focused
                    : HandleVisualState.Idle;
                SetGroupVisualState(group, rest);
            });

            // Block legacy IMGUI & UI Toolkit context/mouse events so underlying panes never react
            handle.RegisterCallback<MouseDownEvent>(evt =>
            {
                if (evt.button == 0 || evt.button == 1)
                {
                    evt.StopImmediatePropagation();
                    evt.PreventDefault();
                }
            });

            handle.RegisterCallback<MouseUpEvent>(evt =>
            {
                if (evt.button == 0 || evt.button == 1)
                {
                    evt.StopImmediatePropagation();
                    evt.PreventDefault();
                }
            });

            handle.RegisterCallback<ContextClickEvent>(evt =>
            {
                evt.StopImmediatePropagation();
                evt.PreventDefault();
            });

            handle.RegisterCallback<PointerDownEvent>(evt =>
            {
                // Right click press => capture pointer and show menu cleanly on release
                if (evt.button == 1)
                {
                    evt.StopImmediatePropagation();
                    evt.PreventDefault();
                    s_RightClickHandle = handle;
                    s_RightClickPointerId = evt.pointerId;
                    handle.CapturePointer(evt.pointerId);
                    return;
                }

                if (evt.button != 0) return;

                evt.StopImmediatePropagation();
                evt.PreventDefault();

                // Double click => Focus Mode toggle (vivo Atomic Workbench signature move!)
                if (evt.clickCount >= 2 && AtomicWorkbenchSettings.DoubleClickFocusMode)
                {
                    CancelActiveDrag();
                    LayoutResizer.ToggleFocus(
                        group.Intersection,
                        handle.Attachment.AnchorType,
                        AtomicWorkbenchSettings.FocusRatio,
                        AtomicWorkbenchSettings.AnimationDuration,
                        RequestRebuild);
                    return;
                }

                BeginDrag(group, handle, evt);
            });

            handle.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (s_RightClickHandle == handle)
                {
                    evt.StopImmediatePropagation();
                    return;
                }

                if (s_ActiveDrag == null || s_ActiveDrag.SourceHandle != handle) return;
                evt.StopImmediatePropagation();
                UpdateDrag(evt);
            });

            handle.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (evt.button == 1 && s_RightClickHandle == handle)
                {
                    evt.StopImmediatePropagation();
                    evt.PreventDefault();

                    int capturedId = s_RightClickPointerId;
                    s_RightClickHandle = null;
                    s_RightClickPointerId = -1;
                    if (capturedId >= 0 && handle.HasPointerCapture(capturedId))
                    {
                        handle.ReleasePointer(capturedId);
                    }

                    Rect dockScreen = UnityLayoutBridge.GetViewScreenPosition(handle.Attachment.DockArea);
                    Vector2 screenPos = dockScreen.position + (Vector2)evt.position;
                    ShowContextMenu(group, handle.Attachment.AnchorType, screenPos);
                    return;
                }

                if (s_ActiveDrag == null || s_ActiveDrag.SourceHandle != handle) return;
                evt.StopImmediatePropagation();
                EndDrag(applyFinal: true);
            });

            handle.RegisterCallback<PointerCaptureOutEvent>(evt =>
            {
                if (s_RightClickHandle == handle)
                {
                    s_RightClickHandle = null;
                    s_RightClickPointerId = -1;
                }

                if (s_ActiveDrag != null && s_ActiveDrag.SourceHandle == handle)
                {
                    EndDrag(applyFinal: true);
                }
            });
        }

        private static void BeginDrag(IntersectionGroup group, AtomicHandleElement handle, PointerDownEvent evt)
        {
            CancelActiveDrag();
            LayoutResizer.CancelAnimation();
            LayoutResizer.ClearSavedFocus(group.Intersection);

            object dock = handle.Attachment.DockArea;
            Rect dockScreen = UnityLayoutBridge.GetViewScreenPosition(dock);
            Vector2 startScreenMouse = dockScreen.position + (Vector2)evt.position;

            bool hasOS = UnityLayoutBridge.TryGetOSCursorPixels(out Vector2 osCursor);
            float scale = UnityLayoutBridge.GetBackingScaleFactor(dock);

            var session = new LayoutResizer.DragSession(group.Intersection);
            var drag = new ActiveDrag
            {
                Group = group,
                SourceHandle = handle,
                SourceDockArea = dock,
                Session = session,
                PointerId = evt.pointerId,
                UseOSCursor = hasOS,
                StartOSCursorPixels = osCursor,
                BackingScale = scale,
                StartScreenMouse = startScreenMouse,
                StartIntersectionPoint = session.StartPoint,
                LastSnap = session.ResolveTarget(session.StartPoint, false, 0f)
            };

            s_ActiveDrag = drag;

            handle.CapturePointer(evt.pointerId);
            UnityLayoutBridge.StealMouseCapture(dock);

            SetGroupVisualState(group, HandleVisualState.Dragging);

            if (AtomicWorkbenchSettings.ShowGuidesWhileDragging || AtomicWorkbenchSettings.WireframePreviewByDefault || evt.shiftKey)
            {
                AttachGuides(drag);
                UpdateGuides(drag, drag.LastSnap);
            }
        }

        private static void UpdateDrag(PointerMoveEvent evt)
        {
            ActiveDrag drag = s_ActiveDrag;
            if (drag == null) return;

            Vector2 delta;
            if (drag.UseOSCursor && UnityLayoutBridge.TryGetOSCursorPixels(out Vector2 curOS))
            {
                delta = (curOS - drag.StartOSCursorPixels) / drag.BackingScale;
            }
            else
            {
                Rect dockScreen = UnityLayoutBridge.GetViewScreenPosition(drag.SourceDockArea);
                Vector2 curScreen = dockScreen.position + (Vector2)evt.position;
                delta = curScreen - drag.StartScreenMouse;
            }

            Vector2 desired = drag.StartIntersectionPoint + delta;

            // Holding Ctrl/Cmd temporarily disables magnetic snap for ultra-fine precision
            bool snapEnabled = AtomicWorkbenchSettings.MagneticSnap && !evt.ctrlKey && !evt.commandKey;
            SnapResult snap = drag.Session.ResolveTarget(desired, snapEnabled, AtomicWorkbenchSettings.SnapThresholdPx);

            // Holding Shift toggles between Live Resize and Wireframe Preview mode
            bool wireframe = AtomicWorkbenchSettings.WireframePreviewByDefault ^ evt.shiftKey;
            drag.LastSnap = snap;
            drag.LastWireframeMode = wireframe;

            if (!wireframe)
            {
                drag.Session.ApplyPoint(snap.Point);
                // Keep all slice handles locked to the moving intersection in real time
                for (int i = 0; i < drag.Group.Handles.Count; i++)
                {
                    drag.Group.Handles[i].PositionForScreenPoint(snap.Point);
                }
            }
            else if (drag.Guides.Count == 0)
            {
                AttachGuides(drag);
            }

            SetGroupVisualState(drag.Group, HandleVisualState.Dragging);
            UpdateGuides(drag, snap);
        }

        private static void EndDrag(bool applyFinal)
        {
            ActiveDrag drag = s_ActiveDrag;
            if (drag == null) return;
            s_ActiveDrag = null;

            if (drag.SourceHandle != null && drag.SourceHandle.HasPointerCapture(drag.PointerId))
            {
                drag.SourceHandle.ReleasePointer(drag.PointerId);
            }

            if (applyFinal && drag.LastWireframeMode)
            {
                drag.Session.ApplyPoint(drag.LastSnap.Point);
            }

            RemoveGuides(drag);
            RequestRebuild();
        }

        private static void CancelActiveDrag()
        {
            if (s_ActiveDrag != null)
            {
                EndDrag(applyFinal: false);
            }
        }

        private static void AttachGuides(ActiveDrag drag)
        {
            RemoveGuides(drag);

            List<DockAttachment> attachments = drag.Group.Intersection.Attachments;
            for (int i = 0; i < attachments.Count; i++)
            {
                VisualElement vt = UnityLayoutBridge.GetVisualTree(attachments[i].DockArea);
                if (vt == null) continue;

                var guide = new AtomicGuideElement(attachments[i].DockArea);
                vt.Add(guide);
                drag.Guides.Add(guide);
            }
        }

        private static void UpdateGuides(ActiveDrag drag, SnapResult snap)
        {
            for (int i = 0; i < drag.Guides.Count; i++)
            {
                drag.Guides[i].UpdateGuide(snap);
            }
        }

        private static void RemoveGuides(ActiveDrag drag)
        {
            for (int i = 0; i < drag.Guides.Count; i++)
            {
                drag.Guides[i]?.RemoveFromHierarchy();
            }
            drag.Guides.Clear();
        }

        private static void ShowContextMenu(IntersectionGroup group, HandleAnchorType clickedAnchor, Vector2 screenPoint)
        {
            LayoutIntersection inter = group.Intersection;
            var menu = new GenericMenu();

            string focusLabel = LayoutResizer.IsFocused(inter)
                ? "Restore From Focus Mode"
                : "Focus This Pane (Double-Click)";
            menu.AddItem(new GUIContent(focusLabel), LayoutResizer.IsFocused(inter), () =>
            {
                LayoutResizer.ToggleFocus(
                    inter,
                    clickedAnchor,
                    AtomicWorkbenchSettings.FocusRatio,
                    AtomicWorkbenchSettings.AnimationDuration,
                    RequestRebuild);
            });

            menu.AddItem(new GUIContent("Center Split (50% × 50%)"), false, () =>
            {
                LayoutResizer.CenterIntersection(inter, AtomicWorkbenchSettings.AnimationDuration, RequestRebuild);
            });

            if (inter.CanRotateAny && UnityLayoutBridge.CanRotatePanes)
            {
                int count = inter.ClockwiseDocks.Count;
                menu.AddSeparator("");
                menu.AddItem(new GUIContent($"顺时针轮转 {count} 个窗口 ↻  (Rotate Clockwise)"), false, () =>
                {
                    LayoutResizer.RotateClockwise(inter, clockwise: true);
                    RequestRebuild();
                });
                menu.AddItem(new GUIContent($"逆时针轮转 {count} 个窗口 ↺  (Rotate Counter-Clockwise)"), false, () =>
                {
                    LayoutResizer.RotateClockwise(inter, clockwise: false);
                    RequestRebuild();
                });

                if (LayoutResizer.HasHorizontalSwapPair(inter))
                {
                    string pairHint = GetHorizontalSwapHint(inter);
                    menu.AddItem(new GUIContent($"左右调换 {pairHint}  (Swap Left ↔ Right)"), false, () =>
                    {
                        LayoutResizer.SwapHorizontal(inter);
                        RequestRebuild();
                    });
                }

                if (LayoutResizer.HasVerticalSwapPair(inter))
                {
                    string pairHint = GetVerticalSwapHint(inter);
                    menu.AddItem(new GUIContent($"上下调换 {pairHint}  (Swap Top ↕ Bottom)"), false, () =>
                    {
                        LayoutResizer.SwapVertical(inter);
                        RequestRebuild();
                    });
                }
            }

            menu.AddSeparator("");
            menu.AddItem(new GUIContent("显示十字圆球  (Show Crosshair Orb)"), AtomicWorkbenchSettings.ShowOrb, () =>
            {
                AtomicWorkbenchSettings.ShowOrb = !AtomicWorkbenchSettings.ShowOrb;
            });
            menu.AddItem(new GUIContent("Magnetic Ratio Snap"), AtomicWorkbenchSettings.MagneticSnap, () =>
            {
                AtomicWorkbenchSettings.MagneticSnap = !AtomicWorkbenchSettings.MagneticSnap;
            });
            menu.AddItem(new GUIContent("Wireframe Preview Mode (Hold Shift)"), AtomicWorkbenchSettings.WireframePreviewByDefault, () =>
            {
                AtomicWorkbenchSettings.WireframePreviewByDefault = !AtomicWorkbenchSettings.WireframePreviewByDefault;
            });
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Preferences..."), false, () =>
            {
                SettingsService.OpenUserPreferences("Preferences/Atomic Workbench");
            });

            UnityLayoutBridge.ShowGenericMenuAtScreenPoint(menu, screenPoint);
        }

        private static string GetHorizontalSwapHint(LayoutIntersection inter)
        {
            if (inter.CanRotateFourWay) return "";
            if (UnityLayoutBridge.IsAlive(inter.TopLeftDock) && UnityLayoutBridge.IsAlive(inter.TopRightDock))
            {
                return $"({LayoutResizer.GetDockTitle(inter.TopLeftDock)} ↔ {LayoutResizer.GetDockTitle(inter.TopRightDock)})";
            }
            if (UnityLayoutBridge.IsAlive(inter.BottomLeftDock) && UnityLayoutBridge.IsAlive(inter.BottomRightDock))
            {
                return $"({LayoutResizer.GetDockTitle(inter.BottomLeftDock)} ↔ {LayoutResizer.GetDockTitle(inter.BottomRightDock)})";
            }
            return "";
        }

        private static string GetVerticalSwapHint(LayoutIntersection inter)
        {
            if (inter.CanRotateFourWay) return "";
            if (UnityLayoutBridge.IsAlive(inter.TopLeftDock) && UnityLayoutBridge.IsAlive(inter.BottomLeftDock))
            {
                return $"({LayoutResizer.GetDockTitle(inter.TopLeftDock)} ↕ {LayoutResizer.GetDockTitle(inter.BottomLeftDock)})";
            }
            if (UnityLayoutBridge.IsAlive(inter.TopRightDock) && UnityLayoutBridge.IsAlive(inter.BottomRightDock))
            {
                return $"({LayoutResizer.GetDockTitle(inter.TopRightDock)} ↕ {LayoutResizer.GetDockTitle(inter.BottomRightDock)})";
            }
            return "";
        }

        private static void SetGroupVisualState(IntersectionGroup group, HandleVisualState state)
        {
            for (int i = 0; i < group.Handles.Count; i++)
            {
                group.Handles[i].ApplyVisualState(state, s_LastAltState);
            }
        }

        private static void EnsureHandlesOnTop()
        {
            for (int i = 0; i < s_Groups.Count; i++)
            {
                List<AtomicHandleElement> handles = s_Groups[i].Handles;
                for (int h = 0; h < handles.Count; h++)
                {
                    AtomicHandleElement handle = handles[h];
                    VisualElement parent = handle?.parent;
                    if (parent != null && parent.childCount > 0 && parent[parent.childCount - 1] != handle)
                    {
                        handle.BringToFront();
                    }
                }
            }
        }

        private static void RefreshAllHandleVisuals()
        {
            for (int i = 0; i < s_Groups.Count; i++)
            {
                IntersectionGroup g = s_Groups[i];
                HandleVisualState state = g.IsHovered
                    ? HandleVisualState.Hover
                    : (LayoutResizer.IsFocused(g.Intersection) ? HandleVisualState.Focused : HandleVisualState.Idle);
                SetGroupVisualState(g, state);
            }
        }
    }
}
