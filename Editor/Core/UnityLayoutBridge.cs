using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace AtomicWorkbench.Core
{
    /// <summary>
    /// Isolates all reflection access to UnityEditor internal layout types
    /// (ContainerWindow, View, SplitView, DockArea, HostView, GUIView, SplitterState).
    /// </summary>
    internal static class UnityLayoutBridge
    {
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private const BindingFlags AnyStatic = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        private static bool s_Initialized;
        private static bool s_IsValid;
        private static string s_InitError;

        // Types
        public static Type ContainerWindowType { get; private set; }
        public static Type ViewType { get; private set; }
        public static Type SplitViewType { get; private set; }
        public static Type DockAreaType { get; private set; }
        public static Type HostViewType { get; private set; }
        public static Type GUIViewType { get; private set; }
        public static Type SplitterStateType { get; private set; }
        public static Type EditorWindowModelType { get; private set; }

        // ContainerWindow members
        private static PropertyInfo s_CWWindowsProp;
        private static PropertyInfo s_CWMainWindowProp;
        private static PropertyInfo s_CWRootViewProp;
        private static PropertyInfo s_CWPositionProp;
        private static PropertyInfo s_CWShowModeProp;
        private static MethodInfo s_CWDisplayAllViewsMethod;

        // View members
        private static PropertyInfo s_ViewChildrenProp;
        private static PropertyInfo s_ViewParentProp;
        private static PropertyInfo s_ViewWindowProp;
        private static PropertyInfo s_ViewPositionProp;
        private static PropertyInfo s_ViewScreenPositionProp;
        private static PropertyInfo s_ViewMinSizeProp;
        private static MethodInfo s_ViewReflowMethod;

        // SplitView members
        private static FieldInfo s_SplitVerticalField;
        private static FieldInfo s_SplitStateField;
        private static MethodInfo s_SplitSetupSplitterMethod;
        private static MethodInfo s_SplitSetupRectsFromSplitterMethod;
        private static MethodInfo s_SplitReflowMethod;

        // SplitterState members
        private static FieldInfo s_SSRealSizesField;
        private static FieldInfo s_SSRelativeSizesField;
        private static FieldInfo s_SSMinSizesField;
        private static FieldInfo s_SSSplitSizeField;
        private static MethodInfo s_SSRealToRelativeMethod;

        // GUIView / HostView / DockArea members
        private static PropertyInfo s_GUIViewVisualTreeProp;
        private static MethodInfo s_GUIViewRepaintMethod;
        private static MethodInfo s_GUIViewStealMouseCaptureMethod;
        private static MethodInfo s_GUIViewGetBackingScaleFactorMethod;
        private static PropertyInfo s_HostViewActualViewProp;
        private static PropertyInfo s_ModelOnSplitterGUIHandlerProp;
        private static FieldInfo s_DockPanesField;
        private static PropertyInfo s_DockSelectedProp;
        private static MethodInfo s_DockAddTabMethod;
        private static MethodInfo s_DockRemoveTabMethod;
        private static MethodInfo s_GenericMenuDropDownScreenSpaceMethod;

        public static bool IsValid
        {
            get
            {
                EnsureInitialized();
                return s_IsValid;
            }
        }

        public static string InitError
        {
            get
            {
                EnsureInitialized();
                return s_InitError;
            }
        }

        public static void EnsureInitialized()
        {
            if (s_Initialized) return;
            s_Initialized = true;

            try
            {
                Assembly editorAsm = typeof(EditorWindow).Assembly;
                ContainerWindowType = editorAsm.GetType("UnityEditor.ContainerWindow");
                ViewType = editorAsm.GetType("UnityEditor.View");
                SplitViewType = editorAsm.GetType("UnityEditor.SplitView");
                DockAreaType = editorAsm.GetType("UnityEditor.DockArea");
                HostViewType = editorAsm.GetType("UnityEditor.HostView");
                GUIViewType = editorAsm.GetType("UnityEditor.GUIView");
                SplitterStateType = editorAsm.GetType("UnityEditor.SplitterState");
                EditorWindowModelType = editorAsm.GetType("UnityEditor.IEditorWindowModel");

                if (ContainerWindowType == null || ViewType == null || SplitViewType == null ||
                    DockAreaType == null || GUIViewType == null || SplitterStateType == null)
                {
                    s_InitError = "One or more core UnityEditor layout types were not found.";
                    s_IsValid = false;
                    return;
                }

                // ContainerWindow
                s_CWWindowsProp = ContainerWindowType.GetProperty("windows", AnyStatic);
                s_CWMainWindowProp = ContainerWindowType.GetProperty("mainWindow", AnyStatic);
                s_CWRootViewProp = ContainerWindowType.GetProperty("rootView", AnyInstance);
                s_CWPositionProp = ContainerWindowType.GetProperty("position", AnyInstance);
                s_CWShowModeProp = ContainerWindowType.GetProperty("showMode", AnyInstance);
                s_CWDisplayAllViewsMethod = ContainerWindowType.GetMethod("DisplayAllViews", AnyInstance);

                // View
                s_ViewChildrenProp = ViewType.GetProperty("children", AnyInstance);
                s_ViewParentProp = ViewType.GetProperty("parent", AnyInstance);
                s_ViewWindowProp = ViewType.GetProperty("window", AnyInstance);
                s_ViewPositionProp = ViewType.GetProperty("position", AnyInstance);
                s_ViewScreenPositionProp = ViewType.GetProperty("screenPosition", AnyInstance);
                s_ViewMinSizeProp = ViewType.GetProperty("minSize", AnyInstance);
                s_ViewReflowMethod = ViewType.GetMethod("Reflow", AnyInstance);

                // SplitView
                s_SplitVerticalField = SplitViewType.GetField("vertical", AnyInstance);
                s_SplitStateField = SplitViewType.GetField("splitState", AnyInstance);
                s_SplitSetupSplitterMethod = SplitViewType.GetMethod("SetupSplitter", AnyInstance);
                s_SplitSetupRectsFromSplitterMethod = SplitViewType.GetMethod("SetupRectsFromSplitter", AnyInstance);
                s_SplitReflowMethod = SplitViewType.GetMethod("Reflow", AnyInstance);

                // SplitterState
                s_SSRealSizesField = SplitterStateType.GetField("realSizes", AnyInstance);
                s_SSRelativeSizesField = SplitterStateType.GetField("relativeSizes", AnyInstance);
                s_SSMinSizesField = SplitterStateType.GetField("minSizes", AnyInstance);
                s_SSSplitSizeField = SplitterStateType.GetField("splitSize", AnyInstance);
                s_SSRealToRelativeMethod = SplitterStateType.GetMethod("RealToRelativeSizes", AnyInstance);

                // GUIView / HostView / DockArea
                s_GUIViewVisualTreeProp = GUIViewType.GetProperty("visualTree", AnyInstance);
                s_GUIViewRepaintMethod = GUIViewType.GetMethod("Repaint", AnyInstance);
                s_GUIViewStealMouseCaptureMethod = GUIViewType.GetMethod("StealMouseCapture", AnyInstance);
                s_GUIViewGetBackingScaleFactorMethod = GUIViewType.GetMethod("GetBackingScaleFactor", AnyInstance);

                if (HostViewType != null)
                {
                    s_HostViewActualViewProp = HostViewType.GetProperty("actualView", AnyInstance);
                }

                if (EditorWindowModelType != null)
                {
                    s_ModelOnSplitterGUIHandlerProp = EditorWindowModelType.GetProperty("onSplitterGUIHandler", AnyInstance);
                }

                s_DockPanesField = DockAreaType.GetField("m_Panes", AnyInstance);
                s_DockSelectedProp = DockAreaType.GetProperty("selected", AnyInstance);
                s_DockAddTabMethod = DockAreaType.GetMethod("AddTab", AnyInstance, null,
                    new[] { typeof(EditorWindow), typeof(bool) }, null);
                s_DockRemoveTabMethod = DockAreaType.GetMethod("RemoveTab", AnyInstance, null,
                    new[] { typeof(EditorWindow), typeof(bool), typeof(bool) }, null);

                s_GenericMenuDropDownScreenSpaceMethod = typeof(GenericMenu).GetMethod(
                    "DropDownScreenSpace",
                    AnyInstance,
                    null,
                    new[] { typeof(Rect), typeof(bool) },
                    null);

                s_IsValid = s_CWWindowsProp != null &&
                            s_CWRootViewProp != null &&
                            s_ViewChildrenProp != null &&
                            s_ViewScreenPositionProp != null &&
                            s_SplitVerticalField != null &&
                            s_SplitStateField != null &&
                            s_SplitSetupSplitterMethod != null &&
                            s_SplitSetupRectsFromSplitterMethod != null &&
                            s_SSRealSizesField != null &&
                            s_SSRealToRelativeMethod != null &&
                            s_GUIViewVisualTreeProp != null;

                if (!s_IsValid)
                {
                    s_InitError = "Required UnityEditor internal reflection members were missing in this Unity version.";
                }
            }
            catch (Exception ex)
            {
                s_InitError = ex.Message;
                s_IsValid = false;
            }
        }

        public static bool IsAlive(object unityObj)
        {
            if (unityObj == null) return false;
            if (unityObj is UnityEngine.Object uo) return uo != null;
            return true;
        }

        public static bool IsSplitView(object obj) => obj != null && SplitViewType.IsInstanceOfType(obj);
        public static bool IsDockArea(object obj) => obj != null && DockAreaType.IsInstanceOfType(obj);

        public static Array GetContainerWindows()
        {
            if (!IsValid) return Array.Empty<object>();
            return s_CWWindowsProp.GetValue(null) as Array ?? Array.Empty<object>();
        }

        public static object GetMainContainerWindow()
        {
            if (!IsValid || s_CWMainWindowProp == null) return null;
            return s_CWMainWindowProp.GetValue(null);
        }

        public static bool IsResizableContainerWindow(object containerWindow)
        {
            if (!IsAlive(containerWindow) || s_CWShowModeProp == null) return false;
            object modeObj = s_CWShowModeProp.GetValue(containerWindow);
            if (modeObj == null) return false;
            int mode = Convert.ToInt32(modeObj);
            // ShowMode: 0 = NormalWindow, 4 = MainWindow
            return mode == 0 || mode == 4;
        }

        public static object GetRootView(object containerWindow)
        {
            if (!IsAlive(containerWindow)) return null;
            return s_CWRootViewProp.GetValue(containerWindow);
        }

        public static Rect GetContainerPosition(object containerWindow)
        {
            if (!IsAlive(containerWindow) || s_CWPositionProp == null) return Rect.zero;
            return (Rect)s_CWPositionProp.GetValue(containerWindow);
        }

        public static void DisplayAllViews(object containerWindow)
        {
            if (!IsAlive(containerWindow) || s_CWDisplayAllViewsMethod == null) return;
            s_CWDisplayAllViewsMethod.Invoke(containerWindow, null);
        }

        public static Array GetViewChildren(object view)
        {
            if (!IsAlive(view)) return Array.Empty<object>();
            return s_ViewChildrenProp.GetValue(view) as Array ?? Array.Empty<object>();
        }

        public static object GetViewParent(object view)
        {
            if (!IsAlive(view) || s_ViewParentProp == null) return null;
            return s_ViewParentProp.GetValue(view);
        }

        public static object GetViewWindow(object view)
        {
            if (!IsAlive(view) || s_ViewWindowProp == null) return null;
            return s_ViewWindowProp.GetValue(view);
        }

        public static Rect GetViewPosition(object view)
        {
            if (!IsAlive(view)) return Rect.zero;
            return (Rect)s_ViewPositionProp.GetValue(view);
        }

        public static Rect GetViewScreenPosition(object view)
        {
            if (!IsAlive(view)) return Rect.zero;
            return (Rect)s_ViewScreenPositionProp.GetValue(view);
        }

        public static Vector2 GetViewMinSize(object view)
        {
            if (!IsAlive(view) || s_ViewMinSizeProp == null) return new Vector2(80f, 80f);
            return (Vector2)s_ViewMinSizeProp.GetValue(view);
        }

        public static bool GetSplitVertical(object splitView)
        {
            if (!IsAlive(splitView)) return false;
            return (bool)s_SplitVerticalField.GetValue(splitView);
        }

        public static object EnsureSplitState(object splitView)
        {
            if (!IsAlive(splitView)) return null;
            s_SplitSetupSplitterMethod.Invoke(splitView, null);
            return s_SplitStateField.GetValue(splitView);
        }

        public static float[] GetSplitRealSizes(object splitState)
        {
            if (splitState == null) return null;
            return s_SSRealSizesField.GetValue(splitState) as float[];
        }

        public static float[] GetSplitMinSizes(object splitState)
        {
            if (splitState == null || s_SSMinSizesField == null) return null;
            return s_SSMinSizesField.GetValue(splitState) as float[];
        }

        public static void ApplySplitRealSizes(object splitView, float[] newRealSizes)
        {
            if (!IsAlive(splitView) || newRealSizes == null) return;
            object splitState = EnsureSplitState(splitView);
            if (splitState == null) return;

            float[] currentRealSizes = s_SSRealSizesField.GetValue(splitState) as float[];
            if (currentRealSizes == null || currentRealSizes.Length != newRealSizes.Length) return;

            for (int i = 0; i < newRealSizes.Length; i++)
            {
                currentRealSizes[i] = newRealSizes[i];
            }

            s_SSRealToRelativeMethod.Invoke(splitState, null);
            s_SplitSetupRectsFromSplitterMethod.Invoke(splitView, null);
        }

        public static void ReflowSplitView(object splitView)
        {
            if (!IsAlive(splitView) || s_SplitReflowMethod == null) return;
            s_SplitReflowMethod.Invoke(splitView, null);
        }

        public static VisualElement GetVisualTree(object guiView)
        {
            if (!IsAlive(guiView) || s_GUIViewVisualTreeProp == null) return null;
            return s_GUIViewVisualTreeProp.GetValue(guiView) as VisualElement;
        }

        public static void RepaintGUIView(object guiView)
        {
            if (!IsAlive(guiView) || s_GUIViewRepaintMethod == null) return;
            s_GUIViewRepaintMethod.Invoke(guiView, null);
        }

        public static void StealMouseCapture(object guiView)
        {
            if (!IsAlive(guiView) || s_GUIViewStealMouseCaptureMethod == null) return;
            s_GUIViewStealMouseCaptureMethod.Invoke(guiView, null);
        }

        public static float GetBackingScaleFactor(object guiView)
        {
            if (IsAlive(guiView) && s_GUIViewGetBackingScaleFactorMethod != null)
            {
                try
                {
                    float scale = (float)s_GUIViewGetBackingScaleFactorMethod.Invoke(guiView, null);
                    if (scale > 0.1f) return scale;
                }
                catch
                {
                    // Fallback below
                }
            }

            float fallback = EditorGUIUtility.pixelsPerPoint;
            return fallback > 0.1f ? fallback : 1f;
        }

        public static EditorWindow GetActualView(object hostView)
        {
            if (!IsAlive(hostView) || s_HostViewActualViewProp == null) return null;
            return s_HostViewActualViewProp.GetValue(hostView) as EditorWindow;
        }

        public static Action GetOnSplitterGUIHandler(object hostView)
        {
            if (!IsAlive(hostView) || s_ModelOnSplitterGUIHandlerProp == null) return null;
            return s_ModelOnSplitterGUIHandlerProp.GetValue(hostView) as Action;
        }

        public static void SetOnSplitterGUIHandler(object hostView, Action handler)
        {
            if (!IsAlive(hostView) || s_ModelOnSplitterGUIHandlerProp == null) return;
            s_ModelOnSplitterGUIHandlerProp.SetValue(hostView, handler);
        }

        public static List<EditorWindow> GetDockPanes(object dockArea)
        {
            if (!IsAlive(dockArea) || s_DockPanesField == null) return null;
            return s_DockPanesField.GetValue(dockArea) as List<EditorWindow>;
        }

        public static int GetDockSelected(object dockArea)
        {
            if (!IsAlive(dockArea) || s_DockSelectedProp == null) return 0;
            return (int)s_DockSelectedProp.GetValue(dockArea);
        }

        public static void SetDockSelected(object dockArea, int index)
        {
            if (!IsAlive(dockArea) || s_DockSelectedProp == null) return;
            s_DockSelectedProp.SetValue(dockArea, index);
        }

        public static bool CanRotatePanes =>
            s_DockPanesField != null && s_DockAddTabMethod != null && s_DockRemoveTabMethod != null;

        public static void AddTabToDock(object dockArea, EditorWindow pane, bool sendEvents = true)
        {
            if (!IsAlive(dockArea) || pane == null || s_DockAddTabMethod == null) return;
            s_DockAddTabMethod.Invoke(dockArea, new object[] { pane, sendEvents });
        }

        public static void RemoveTabFromDock(object dockArea, EditorWindow pane, bool killIfEmpty = false, bool sendEvents = true)
        {
            if (!IsAlive(dockArea) || pane == null || s_DockRemoveTabMethod == null) return;
            s_DockRemoveTabMethod.Invoke(dockArea, new object[] { pane, killIfEmpty, sendEvents });
        }

        public static void ShowGenericMenuAtScreenPoint(GenericMenu menu, Vector2 screenPoint)
        {
            if (menu == null) return;

            var screenRect = new Rect(screenPoint.x, screenPoint.y, 0f, 0f);
            if (s_GenericMenuDropDownScreenSpaceMethod != null)
            {
                try
                {
                    s_GenericMenuDropDownScreenSpaceMethod.Invoke(menu, new object[] { screenRect, false });
                    return;
                }
                catch
                {
                    // Fall through to standard DropDown
                }
            }

            menu.DropDown(screenRect);
        }

        public static int GetViewDepth(object view)
        {
            int depth = 0;
            object curr = view;
            while (IsAlive(curr) && depth < 64)
            {
                curr = GetViewParent(curr);
                depth++;
            }
            return depth;
        }

#if UNITY_EDITOR_WIN
        [StructLayout(LayoutKind.Sequential)]
        private struct Win32Point
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out Win32Point lpPoint);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        public static bool TryGetOSCursorPixels(out Vector2 cursorPixels)
        {
            if (GetCursorPos(out Win32Point pt))
            {
                cursorPixels = new Vector2(pt.X, pt.Y);
                return true;
            }
            cursorPixels = Vector2.zero;
            return false;
        }

        public static bool IsAltKeyDown()
        {
            // VK_MENU = 0x12
            return (GetAsyncKeyState(0x12) & 0x8000) != 0;
        }
#else
        public static bool TryGetOSCursorPixels(out Vector2 cursorPixels)
        {
            cursorPixels = Vector2.zero;
            return false;
        }

        public static bool IsAltKeyDown()
        {
            return Event.current != null && Event.current.alt;
        }
#endif
    }
}
